using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Roadie.Library;
using Roadie.Songs;

namespace Roadie.Quickplay;

/// <summary>Gives the game a custom song's chart and audio where it would read its own files.
/// The game loads songs on background threads, and a null result is its own "couldn't load".</summary>
internal static class SongLoader
{
    private static ILog? _log;

    public static void Install(HarmonyLib.Harmony harmony, GameContext ctx, IReadOnlyDictionary<string, MethodBase> methods)
    {
        _log = ctx.Log;
        void Patch(string type, string method, string prefix) =>
            harmony.Patch(methods[type + "." + method], prefix: new HarmonyMethod(typeof(SongLoader), prefix));

        Patch(GameNames.ChartLoad, "_LoadChart_b__0", nameof(BeforeLoadChart));
        Patch(GameNames.AudioLoad, "_LoadAudio_b__0", nameof(BeforeLoadAudio));
        Patch(GameNames.LipSyncLoad, "_LoadLipSync_b__0", nameof(BeforeLoadLipSync));
    }

    private static bool BeforeLoadChart(object __instance, ref object? __result) =>
        Replace(__instance, ref __result, "chart", song => LoadChart(song.Song));

    private static bool BeforeLoadAudio(object __instance, ref object? __result) =>
        Replace(__instance, ref __result, "audio", song =>
        {
            var excluded = (Game.Get(__instance, "excludedStems") as IEnumerable)?.Cast<object>().Select(s => (GameStem)Convert.ToInt32(s, CultureInfo.InvariantCulture)).ToHashSet();
            var stems = SongStems.For(song.Song.Audio).Where(s => excluded?.Contains(s.Key) != true).ToDictionary(s => s.Key, s => s.Value);
            return SongPlayer.Start(song.Song.Name, stems, (float)Game.Get(__instance, "speed")!, _log!);
        });

    /// <summary>Without lip sync data the singer keeps their mouth shut.</summary>
    private static bool BeforeLoadLipSync(object __instance, ref object? __result) => Replace(__instance, ref __result, "lip sync", _ => null);

    private static bool Replace(object load, ref object? result, string what, Func<LibrarySong, object?> with)
    {
        string? id = null;
        try
        {
            id = Game.SongId(Game.Get(load, "song"));
            if (!LibrarySong.IsCustom(id))
            {
                return true;
            }

            result = with(SongList.Current.Find(id) ?? throw new InvalidOperationException("it's no longer in your song folders"));
            return false;
        }
        catch (Exception e)
        {
            _log?.Error("Couldn't load a song's " + what + ": " + e.Message);
            _log?.Debug(e.ToString());
            result = null;
            return !LibrarySong.IsCustom(id);
        }
    }

    private static unsafe object LoadChart(Song song)
    {
        var parsed = new SongReader(RealFileSystem.Instance).LoadChart(song);
        if (!parsed.Ok)
        {
            throw new InvalidOperationException(parsed.Error);
        }

        var data = GameChartWriter.Write(parsed.Unwrap(), SongStems.ForRhythm(song.Audio));
        var type = Game.Class(GameNames.SongAssembly, GameNames.Chart);
        var native = (IntPtr)typeof(Il2CppClassPointerStore<>).MakeGenericType(type).GetField("NativeClassPtr", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var method = IL2CPP.il2cpp_class_get_method_from_name(native, "LoadCompiled", 3);
        if (method == IntPtr.Zero)
        {
            throw new InvalidOperationException("the game has no chart loader");
        }

        fixed (byte* start = data)
        {
            // The data, then which instruments to load and a logger (null: all, and the game's).
            var span = new ChartData { Start = (IntPtr)start, Length = data.Length };
            var arguments = stackalloc void*[3] { &span, null, null };
            var error = IntPtr.Zero;
            var chart = IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, arguments, ref error);
            Il2CppException.RaiseExceptionIfNecessary(error);
            return chart != IntPtr.Zero ? Activator.CreateInstance(type, chart)! : throw new InvalidOperationException("the game couldn't read " + song.Chart);
        }
    }

    /// <summary>The game's NativeSpan of bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ChartData
    {
        public IntPtr Start;
        public int Length;
    }
}
