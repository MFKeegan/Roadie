namespace Roadie;

/// <summary>The names of the game's classes, methods and objects the mod hooks into.
/// The mod finds them by name at runtime (it can't be compiled against the game), so
/// they're kept together here, where the end-to-end tests can check each one against the
/// installed game. When a game update renames one, the mod logs a warning and leaves the
/// main menu alone.</summary>
public static class GameNames
{
    public const string MainMenu = "Il2CppRebirthClient.Menu.MainMenu.MainMenu";
    public const string AsyncButton = "Il2CppRebirthClient.Common.Menu.AsyncButtonNavigatable";
    public const string NavManager = "Il2CppRebirthClient.Common.Menu.NavManager";
    public const string Page = "Il2CppRebirthClient.Common.Menu.Pages.Page";
    public const string LocalizeText = "LocalizeText";

    /// <summary>Methods patched, as (class, method, parameter count).</summary>
    public static IReadOnlyList<(string Type, string Method, int Parameters)> Methods { get; } = new[]
    {
        (MainMenu, "Start", 0),
        (MainMenu, "ShowPreview", 1),
        (AsyncButton, "OnSubmit", 1),
        (AsyncButton, "OnSelect", 2),
        (NavManager, "HandleMenuAction", 2),
        (Page, "HandleMenuAction", 2),
    };

    /// <summary>Properties of the game's MenuInput read through reflection.</summary>
    public const string MenuInput = "Il2CppRebirthClient.Common.Input.MenuInput";
    public static IReadOnlyList<string> MenuInputProperties { get; } = new[] { "Action", "State", "Time" };

    // Objects under the MainMenu object. The game's own Settings button is copied to make
    // Roadie's, and its preview panel shows Roadie's text while Roadie's button is selected.
    public const string MainButtons = "Screen/ScreenSafeZone/Container/Horizontal/Buttons Container/Main";
    public const string SettingsButton = "Settings";
    public const string QuitButton = "Quit";
    public const string SettingsPreview = "Screen/ScreenSafeZone/Container/Horizontal/Preview Container/Container/Settings Preview";
    public const string PreviewTitle = "Text BG/Top Title/Text";
    public const string PreviewDescription = "Text BG/Description";

    /// <summary>The name of Roadie's button object in the main menu.</summary>
    public const string RoadieButton = "Roadie Settings";
}
