using Roadie.Ui;

namespace Roadie;

/// <summary>What the game hooks get to work with.</summary>
internal sealed record GameContext(RoadieApp App, ScreenController Screen, ILog Log);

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
        var menu = MainMenuEntry.Install(harmony, ctx.Screen, ctx.Log);

        // TODO: add custom songs to the game's song list. Find the class that builds the
        // list (the game's music library: Il2CppRebirthClient.Menu.MusicLibrary), add its
        // name to GameNames, then patch it like MainMenuEntry does.

        // TODO: when a custom song is selected, give the game its chart
        // (SongReader.LoadChart) and audio (Song.Audio) instead of the packaged assets.
        // The game plays audio through FMOD, which can stream .ogg/.opus/.mp3/.wav files
        // from disk.

        // TODO: keep custom songs off the official leaderboards and out of online matches
        // until online play with custom songs is built. Find where scores are submitted
        // (the Rebirth API client) and skip it when the song is a custom one.

        ctx.Log.Info(menu
            ? "Game hooks installed: Roadie Settings is in the main menu (song list integration not implemented yet)"
            : "Game hooks installed (song list integration not implemented yet)");
    }
}
