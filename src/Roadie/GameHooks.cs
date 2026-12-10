using Roadie.Menus;
using Roadie.Quickplay;
using Roadie.Ui;

namespace Roadie;

/// <summary>What the game hooks get to work with.</summary>
internal sealed record GameContext(RoadieApp App, ScreenController Screen, GameKeybindsMenu GameKeybinds, ILog Log);

/// <summary>Game integration: everything that depends on Stage Tour's own code. Stage Tour
/// is a Unity (IL2CPP) game; MelonLoader generates C# stand-ins for its classes in
/// MelonLoader\Il2CppAssemblies on first launch, and Harmony patches their methods.
/// Roadie finds the game's classes by name (see GameNames) and compiles against small
/// stand-ins for the Unity API (src/GameApi), so it builds without the game.
/// See docs/development.md, "The game's code".</summary>
internal static class GameHooks
{
    public static void Install(GameContext ctx, HarmonyLib.Harmony harmony)
    {
        GameControls.Install(harmony, ctx);
        var menu = MainMenuEntry.Install(harmony, ctx.Screen, ctx.Log);

        var songs = InstallSongs(ctx, harmony);
        ctx.Log.Info("Game hooks installed: "
            + (menu ? "Roadie Settings is in the main menu" : "no Roadie Settings in the main menu")
            + (songs ? ", custom songs are in Quickplay" : ", no custom songs in Quickplay"));
    }

    /// <summary>All or nothing, and the score guard first: without it, custom songs would be
    /// sent to the official leaderboards.</summary>
    private static bool InstallSongs(GameContext ctx, HarmonyLib.Harmony harmony)
    {
        const string without = "custom songs won't be in the game";
        var methods = GameMethods.Find(GameNames.SongMethods, without, ctx.Log);
        if (methods == null
            || GameMethods.Find(GameNames.SongMembers.Where(m => m.Method != ".ctor"), without, ctx.Log) == null
            || !ScoreGuard.Install(harmony, ctx.Log))
        {
            return false;
        }

        SongLoader.Install(harmony, ctx, methods);
        SongList.Install(harmony, ctx, methods);
        return true;
    }
}
