using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using Roadie.Library;

namespace Roadie.Quickplay;

/// <summary>Keeps custom songs off the game's servers and out of the player's progress.
/// <para>The game streams every performance to its server, which is where leaderboard scores
/// come from. The stream opens as a song's players are set up, so just before that the game
/// is put in its own offline mode, where it refuses every request, until the song is over. If
/// that doesn't work, the song is stopped before it starts.</para></summary>
internal static class ScoreGuard
{
    private static ILog? _log;

    /// <summary>The performance Roadie went offline for, or zero.</summary>
    private static IntPtr _offlineFor;

    public static bool Install(HarmonyLib.Harmony harmony, ILog log)
    {
        _log = log;
        var methods = GameMethods.Find(GameNames.ScoreMethods, "custom songs won't be in the game, because their scores can't be kept off the leaderboards", log);
        if (methods == null)
        {
            return false;
        }

        void Patch(string type, string method, string prefix, string? postfix = null) => harmony.Patch(
            methods[type + "." + method],
            prefix: new HarmonyMethod(typeof(ScoreGuard), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(ScoreGuard), postfix));

        Patch(GameNames.Gameplay, "SpawnPlayers", nameof(BeforeSpawnPlayers), nameof(AfterSpawnPlayers));
        Patch(GameNames.Gameplay, "OnDestroy", nameof(BeforeGameplayEnds));
        Patch(GameNames.Leaderboard, "PopulateLeaderboard", nameof(BeforeLeaderboard));
        Patch(GameNames.TopTenLeaderboard, "PopulateTopTenLeaderboard", nameof(BeforeTopTen));
        Patch(GameNames.Progression, "UpdateSongStats", nameof(BeforeStats));
        Patch(GameNames.Progression, "UpdateSectionStats", nameof(BeforeStats));
        Patch(GameNames.Cosmetics, "ApplyResultStats", nameof(BeforeRewards));
        Patch(GameNames.Achievements, "ApplyResultStats", nameof(BeforeRewards));
        return true;
    }

    private static bool BeforeSpawnPlayers(object __instance, out bool __state)
    {
        // Assume the worst until it's known: a custom song is never let through by mistake.
        __state = SongList.HasCustomSongs;
        try
        {
            __state = LibrarySong.IsCustom(Game.SongId(Game.Get(__instance, "SongEntry")));
            var server = Game.Global("GameServer");
            if (!__state)
            {
                GoOnline(server); // in case the custom song before it never ended properly
                return true;
            }

            if (Game.InRoom())
            {
                throw new InvalidOperationException("custom songs can't be played online");
            }

            if (Game.Get(server, "IsOfflineMode") is not true)
            {
                _offlineFor = Pointer(__instance);
                Game.Call(server, "EnterOfflineMode");
                if (Game.Get(server, "IsOfflineMode") is not true)
                {
                    throw new InvalidOperationException("the game wouldn't go offline");
                }
            }
            else if (_offlineFor != IntPtr.Zero)
            {
                _offlineFor = Pointer(__instance); // the same song again
            }

            _log?.Info("Playing a custom song: the game is offline until it ends, and nothing is sent to the leaderboards");
            return true;
        }
        catch (Exception e) when (__state)
        {
            _log?.Error("Stopped a custom song, because its score couldn't be kept off the leaderboards: " + e.Message);
            try
            {
                Game.Call(__instance, "QuitSong", false);
            }
            catch (Exception quit)
            {
                _log?.Error("Couldn't leave the song: " + quit.Message);
            }

            return false;
        }
        catch (Exception e)
        {
            _log?.Warn("Couldn't check the song that's starting: " + e);
            return true;
        }
    }

    /// <summary>The stream can't have opened, but there's no reason to let the game try.</summary>
    private static void AfterSpawnPlayers(object __instance, bool __state)
    {
        if (!__state)
        {
            return;
        }

        try
        {
            Game.Call(__instance, "CancelPerformanceServer", "custom song");
            if (Game.Get(__instance, "_gameplayAnalytics") is { } analytics)
            {
                Game.Set(analytics, "_submitted", true);
            }
        }
        catch (Exception e)
        {
            _log?.Debug("Couldn't turn off the score stream (the game is offline anyway): " + e.Message);
        }
    }

    private static void BeforeGameplayEnds(object __instance)
    {
        try
        {
            if (_offlineFor != IntPtr.Zero && Pointer(__instance) == _offlineFor)
            {
                GoOnline(Game.Global("GameServer"));
            }
        }
        catch (Exception e)
        {
            _log?.Warn("Couldn't put the game back online. Restart it to play online: " + e.Message);
        }
    }

    private static void GoOnline(object server)
    {
        if (_offlineFor == IntPtr.Zero)
        {
            return;
        }

        _offlineFor = IntPtr.Zero;
        Game.Call(server, "ExitOfflineMode");
        _log?.Info("The custom song is over: the game is back online");
    }

    private static bool BeforeLeaderboard(object __instance) => !IsCustom(() => Game.Get(__instance, "_songEntry"));

    private static bool BeforeTopTen(object __instance)
    {
        if (!IsCustom(() => Game.Get(__instance, "_songEntry")))
        {
            return true;
        }

        try
        {
            Game.Call(__instance, "ResetLeaderboardToEmpty");
        }
        catch (Exception e)
        {
            _log?.Debug("Couldn't empty the leaderboard: " + e.Message);
        }

        return false;
    }

    private static bool BeforeStats(object __0, ref bool __result)
    {
        if (!IsCustom(() => __0))
        {
            return true;
        }

        __result = false;
        return false;
    }

    private static bool BeforeRewards(object __0) => !IsCustom(() => __0);

    private static bool IsCustom(Func<object?> song)
    {
        try
        {
            return LibrarySong.IsCustom(Game.SongId(song()));
        }
        catch (Exception e)
        {
            _log?.Warn("Couldn't tell whether a song is a custom one: " + e.Message);
            return false;
        }
    }

    private static IntPtr Pointer(object instance) => ((Il2CppObjectBase)instance).Pointer;
}
