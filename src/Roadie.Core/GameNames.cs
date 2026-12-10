namespace Roadie;

/// <summary>The names of the game's classes, methods and objects the mod hooks into.
/// The mod finds them by name at runtime (it can't be compiled against the game), so
/// they're kept together here, where the end-to-end tests can check each one against the
/// installed game. When a game update renames one, the mod logs a warning and leaves the
/// main menu alone.</summary>
public static class GameNames
{
    // The game's classes, each in its own assembly (looked up there directly rather than
    // searching every assembly MelonLoader generated).
    public const string ScenesAssembly = "Il2CppRebirthClient.Scenes";
    public const string CommonAssembly = "Il2CppRebirthClient.Common";
    public const string MainMenu = "Il2CppRebirthClient.Menu.MainMenu.MainMenu";
    public const string AsyncButton = "Il2CppRebirthClient.Common.Menu.AsyncButtonNavigatable";
    public const string LocalizeText = "LocalizeText";

    // The game's controls: each player, and the menu itself, gets a PlayerActions.
    public const string InputManager = "Il2CppRebirthClient.Common.Input.InputManager";
    public const string PlayerActions = "Il2CppRebirthClient.Common.Input.Actions.PlayerActions";
    public const string EventSystem = "UnityEngine.EventSystems.EventSystem";

    /// <summary>Properties and methods called on a PlayerActions.</summary>
    public const string PlayerActionsAsset = "Asset";
    public const string PlayerActionsDevice = "CurrentDevice";
    public const string PlayerActionsUpdateGlyphs = "UpdateControlGlyphs";

    /// <summary>Action maps the game's menus listen to.</summary>
    public static IReadOnlyList<string> MenuActionMaps { get; } = new[] { "Menu", "Settings" };

    /// <summary>Methods patched for the main menu button, as (assembly, class, method,
    /// parameter count). None of the patched methods take a struct by reference:
    /// Il2CppInterop can't patch those safely (patching the game's menu input handlers,
    /// which take a MenuInput by reference, crashes the game).</summary>
    public static IReadOnlyList<(string Assembly, string Type, string Method, int Parameters)> MenuMethods { get; } = new[]
    {
        (ScenesAssembly, MainMenu, "Start", 0),
        (ScenesAssembly, MainMenu, "ShowPreview", 1),
        (CommonAssembly, AsyncButton, "OnSubmit", 1),
        (CommonAssembly, AsyncButton, "OnSelect", 2),
    };

    /// <summary>Methods patched for the game's controls.</summary>
    public static IReadOnlyList<(string Assembly, string Type, string Method, int Parameters)> InputMethods { get; } = new[]
    {
        (CommonAssembly, InputManager, "CreatePlayerActions", 0),
        (CommonAssembly, PlayerActions, "SetDevice", 1),
        ("UnityEngine.UI", EventSystem, "Update", 0),
    };

    // Songs: the list, loading one, playing one and what's kept afterwards.
    public const string SongAssembly = "Il2CppRebirthCommon.Package";
    public const string FmodAssembly = "Il2CppFMODUnity";
    public const string JsonAssembly = "Il2CppSystem.Text.Json";
    public const string Globals = "Il2CppRebirthClient.Common.GlobalVariables";
    public const string SongManager = "Il2CppRebirthClient.Common.Song.SongManager";
    public const string SongNode = "Il2CppRebirthClient.Common.Song.SongNode";
    public const string SongContainer = "Il2CppRebirthCommon.Song.SongContainer";
    public const string SongEntry = "Il2CppRebirthCommon.Song.SongEntry";
    public const string SongSection = "Il2CppSong.Cache.SongSection";
    public const string Filter = "Il2CppRebirthCommon.Song.Cache.Filter";
    public const string FilterGroup = "Il2CppRebirthCommon.Song.Cache.FilterGroup";
    public const string Chart = "Il2CppRebirthCommon.Parsing.Chart";
    public const string JsonNode = "Il2CppSystem.Text.Json.Nodes.JsonNode";
    public const string SongAudio = "Il2CppRebirthClient.Common.Audio.SongAudio";
    public const string AudioRuntime = "Il2CppFMODUnity.RuntimeManager";
    public const string MusicLibrary = "Il2CppRebirthClient.Menu.MusicLibrary.MusicLibrary";
    public const string LibraryList = "Il2CppRebirthClient.Menu.MusicLibrary.SongList";
    public const string LibrarySearch = "Il2CppRebirthClient.Menu.MusicLibrary.SearchContext";
    public const string LibraryFilters = "Il2CppRebirthClient.Menu.MusicLibrary.SortingAndFilteringMenu";
    public const string FilterButton = "Il2CppRebirthClient.Menu.MusicLibrary.FilterButton";
    public const string Leaderboard = "Il2CppRebirthClient.Menu.MusicLibrary.Leaderboard";
    public const string TopTenLeaderboard = "Il2CppRebirthClient.TopTenLeaderboard";
    public const string Gameplay = "Il2CppRebirthClient.Gameplay.GameplayManager";
    public const string GameplayAnalytics = "Il2CppRebirthClient.Gameplay.GameplayAnalyticsReporter";
    public const string GameServer = "Il2CppRebirthApiClient.Unity.RebirthApiManager";
    public const string Social = "Il2CppRebirthClient.Common.Players.Network.SocialManager";
    public const string Progression = "Il2CppRebirthClient.Common.Progression.ProgressionTracker";
    public const string Cosmetics = "Il2CppRebirthClient.Common.Cosmetics.CosmeticsManager";
    public const string Achievements = "Il2CppRebirthClient.Common.Achievements.AchievementManager";

    /// <summary>The background work that loads a song's audio, chart and lip sync.</summary>
    public const string AudioLoad = "Il2CppRebirthClient.Common.Helpers.SongEntryExtensions+__c__DisplayClass0_0";
    public const string ChartLoad = "Il2CppRebirthClient.Common.Helpers.SongEntryExtensions+__c__DisplayClass1_0";
    public const string LipSyncLoad = "Il2CppRebirthClient.Common.Helpers.SongEntryExtensions+__c__DisplayClass3_0";

    public const string SongEvent = "event:/Music/SongInstance";
    public const string StagePowerSnapshot = "snapshot:/StagePower";

    /// <summary>Methods patched to keep custom songs off the game's servers and out of the
    /// player's progress. Custom songs aren't added unless all of these are there.</summary>
    public static IReadOnlyList<(string Assembly, string Type, string Method, int Parameters)> ScoreMethods { get; } = new[]
    {
        (ScenesAssembly, Gameplay, "SpawnPlayers", 0),
        (ScenesAssembly, Gameplay, "OnDestroy", 0),
        (ScenesAssembly, Leaderboard, "PopulateLeaderboard", 1),
        (ScenesAssembly, TopTenLeaderboard, "PopulateTopTenLeaderboard", 0),
        (CommonAssembly, Progression, "UpdateSongStats", 3),
        (CommonAssembly, Progression, "UpdateSectionStats", 2),
        (CommonAssembly, Cosmetics, "ApplyResultStats", 2),
        (CommonAssembly, Achievements, "ApplyResultStats", 3),
    };

    /// <summary>Methods patched to list and load custom songs.</summary>
    public static IReadOnlyList<(string Assembly, string Type, string Method, int Parameters)> SongMethods { get; } = new[]
    {
        (ScenesAssembly, MainMenu, "Start", 0),
        (ScenesAssembly, MusicLibrary, "OnEnable", 0),
        (ScenesAssembly, MusicLibrary, "SongEntrySelected", 2),
        (CommonAssembly, SongManager, "GetSongNode", 1),
        (CommonAssembly, AudioLoad, "_LoadAudio_b__0", 0),
        (CommonAssembly, ChartLoad, "_LoadChart_b__0", 0),
        (CommonAssembly, LipSyncLoad, "_LoadLipSync_b__0", 0),
    };

    /// <summary>Other methods and properties used by name, as (assembly, class, method,
    /// parameter count).</summary>
    public static IReadOnlyList<(string Assembly, string Type, string Method, int Parameters)> SongMembers { get; } = new[]
    {
        (CommonAssembly, Globals, "get_Songs", 0),
        (CommonAssembly, Globals, "get_GameServer", 0),
        (CommonAssembly, Globals, "get_Social", 0),
        (CommonAssembly, GameServer, "get_IsOfflineMode", 0),
        (CommonAssembly, GameServer, "EnterOfflineMode", 0),
        (CommonAssembly, GameServer, "ExitOfflineMode", 0),
        (CommonAssembly, Social, "get_IsInRoom", 0),
        (CommonAssembly, SongManager, "get_Cache", 0),
        (CommonAssembly, SongManager, "set_Cache", 1),
        (CommonAssembly, SongNode, "set_AlbumArt", 1),
        (CommonAssembly, SongAudio, "set__stagePowerSnapshotEvent", 1),
        (CommonAssembly, SongAudio, ".ctor", 4),
        (CommonAssembly, AudioLoad, "get_song", 0),
        (CommonAssembly, AudioLoad, "get_speed", 0),
        (CommonAssembly, AudioLoad, "get_excludedStems", 0),
        (CommonAssembly, ChartLoad, "get_song", 0),
        (CommonAssembly, LipSyncLoad, "get_song", 0),
        (FmodAssembly, AudioRuntime, "get_StudioSystem", 0),
        (FmodAssembly, AudioRuntime, "CreateInstance", 1),
        (FmodAssembly, AudioRuntime, "PathToEventReference", 1),
        (JsonAssembly, JsonNode, "Parse", 3),
        (SongAssembly, SongContainer, "LoadManifest", 5),
        (SongAssembly, SongContainer, "SortEntries", 3),
        (SongAssembly, SongContainer, "get__songList", 0),
        (SongAssembly, SongContainer, "get_SongsByID", 0),
        (SongAssembly, SongContainer, "get_GenreFilters", 0),
        (SongAssembly, SongContainer, "get__genreSections", 0),
        (SongAssembly, SongContainer, "GetNumFilteredSongs", 0),
        (SongAssembly, SongContainer, "GetFilterGroup", 1),
        (SongAssembly, SongSection, "get_Name", 0),
        (SongAssembly, SongSection, "set__RequiresLocalization_k__BackingField", 1),
        (SongAssembly, FilterGroup, "get__filters", 0),
        (SongAssembly, FilterGroup, "get_FilterType", 0),
        (SongAssembly, Filter, "get_Name", 0),
        (SongAssembly, SongEntry, "get_Id", 0),
        (SongAssembly, SongEntry, "get_GenreFilters", 0),
        (ScenesAssembly, MusicLibrary, "get__songList", 0),
        (ScenesAssembly, MusicLibrary, "get__sortingAndFilteringMenu", 0),
        (ScenesAssembly, LibraryList, "get__searching", 0),
        (ScenesAssembly, LibrarySearch, "get_Argument", 0),
        (ScenesAssembly, LibrarySearch, "set_Argument", 1),
        (ScenesAssembly, LibraryFilters, "get__genreFilterButton", 0),
        (ScenesAssembly, FilterButton, "get_Group", 0),
        (ScenesAssembly, FilterButton, "set_Group", 1),
        (SongAssembly, Chart, "LoadCompiled", 3),
        (ScenesAssembly, Gameplay, "get_SongEntry", 0),
        (ScenesAssembly, Gameplay, "get__gameplayAnalytics", 0),
        (ScenesAssembly, Gameplay, "CancelPerformanceServer", 1),
        (ScenesAssembly, Gameplay, "QuitSong", 1),
        (ScenesAssembly, GameplayAnalytics, "set__submitted", 1),
        (ScenesAssembly, Leaderboard, "get__songEntry", 0),
        (ScenesAssembly, TopTenLeaderboard, "get__songEntry", 0),
        (ScenesAssembly, TopTenLeaderboard, "ResetLeaderboardToEmpty", 0),
    };

    // Objects under the MainMenu object. The game's own Settings button is copied to make
    // Roadie's, and its preview panel shows Roadie's text while Roadie's button is selected.
    public const string MainButtons = "Screen/ScreenSafeZone/Container/Horizontal/Buttons Container/Main";
    public const string MenuPanel = "Screen/ScreenSafeZone/Container/Horizontal/Buttons Container";
    public const string MenuTitle = "Top Title";
    public const string IdleBackground = "Idle Background";
    public const string SelectedBackground = "Selected Background";
    public const string SettingsButton = "Settings";
    public const string QuitButton = "Quit";
    public const string SettingsPreview = "Screen/ScreenSafeZone/Container/Horizontal/Preview Container/Container/Settings Preview";
    public const string PreviewTitle = "Text BG/Top Title/Text";
    public const string PreviewDescription = "Text BG/Description";

    /// <summary>The name of Roadie's button object in the main menu.</summary>
    public const string RoadieButton = "Roadie Settings";
}
