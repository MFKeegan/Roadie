using System.Globalization;
using Roadie.Input;
using Roadie.Updates;

namespace Roadie.Menus;

/// <summary>The buttons the Roadie screen reacts to. <see cref="ScreenInput"/> says which
/// keys and guitar or gamepad buttons they are.</summary>
public enum ScreenButton
{
    Up,
    Down,
    Left,
    Right,

    /// <summary>Choose the selected row (Enter).</summary>
    Select,

    /// <summary>Cancel, or close the screen (Esc).</summary>
    Back,

    /// <summary>Remove a folder, or clear a keybind (Delete).</summary>
    Remove,

    /// <summary>Put a keybind back to its usual key (Backspace).</summary>
    Reset,
}

public enum ScreenTab
{
    SongFolders,
    Keybinds,
    Display,
    Updates,
}

public enum RowKind
{
    Folder,
    AddFolder,
    Rescan,
    Keybind,

    /// <summary>One of the game's own controls.</summary>
    GameKeybind,
    ResetKeybinds,

    /// <summary>Turns the FPS counter on or off.</summary>
    FpsCounter,
    CheckForUpdates,

    /// <summary>Turns the check when the game starts on or off.</summary>
    AutomaticUpdateCheck,
    GetUpdate,

    /// <summary>A group's name. It can't be selected.</summary>
    Header,
}

/// <summary>A row as the screen draws it.</summary>
/// <param name="Value">Shown on the right: a keybind's key.</param>
/// <param name="Detail">A second, dimmer line: song count or problem; for a changed keybind,
/// its usual key.</param>
/// <param name="Problem">The detail is a problem, so it's drawn as one.</param>
/// <param name="Id">Which keybind it is.</param>
/// <param name="AlternativeId">Which keybind its alternative key is, or null if it can't have one.</param>
/// <param name="Alternative">A keybind's alternative key.</param>
public sealed record ScreenRow(
    RowKind Kind,
    string Text,
    string? Value,
    string? Detail,
    bool Problem,
    string? Id = null,
    string? AlternativeId = null,
    string? Alternative = null);

/// <summary>A footer hint: which button does what right now.</summary>
public sealed record ScreenHint(ScreenButton Button, string Label);

/// <summary>Something the screen needs the mod to do. Until the mod reports back (with
/// <see cref="RoadieScreen.FolderPicked"/>, <see cref="RoadieScreen.KeyCaptured"/>,
/// <see cref="RoadieScreen.Rescanned"/>, <see cref="RoadieScreen.UpdatesChecked"/> or
/// <see cref="RoadieScreen.PageOpened"/>), the screen ignores input.</summary>
public abstract record ScreenRequest;

/// <summary>Show a folder picker. <paramref name="EditId"/> is the folder being changed,
/// or null to add a new one.</summary>
public sealed record PickFolderRequest(int? EditId, string? StartPath) : ScreenRequest;

/// <summary>Wait for the player to press a new key for an action.</summary>
/// <param name="Game">It's one of the game's controls: report back with
/// <see cref="RoadieScreen.GameKeyCaptured"/>.</param>
public sealed record CaptureKeyRequest(string Action, string Label, bool Game = false) : ScreenRequest;

/// <summary>Rescan every song folder (slow with a big library, so off the main thread).</summary>
public sealed record RescanRequest : ScreenRequest;

/// <summary>Look for a newer Roadie (off the main thread: it waits for the internet).</summary>
public sealed record CheckForUpdatesRequest : ScreenRequest;

/// <summary>Open a page in the player's browser.</summary>
public sealed record OpenPageRequest(string Url) : ScreenRequest;

/// <summary>Roadie's own screen, opened from "Roadie Settings" in the game's main menu:
/// song folders, keybinds, display and updates. This is everything apart from drawing it and talking to the
/// game, so it can be tested without the game.</summary>
public sealed class RoadieScreen
{
    public const string PickingMessage = "Choose a folder in the window that opened";

    private readonly SettingsMenu _settings;
    private readonly KeybindsMenu _keybinds;
    private readonly GameKeybindsMenu _gameKeybinds;
    private readonly UpdateChecker _updates;
    private int? _confirmRemove;
    private bool _alternativeColumn;

    public RoadieScreen(SettingsMenu settings, KeybindsMenu keybinds, GameKeybindsMenu gameKeybinds, UpdateChecker updates)
    {
        _settings = settings;
        _keybinds = keybinds;
        _gameKeybinds = gameKeybinds;
        _updates = updates;
    }

    public bool IsOpen { get; private set; }

    public ScreenTab Tab { get; private set; }

    /// <summary>Index into <see cref="Rows"/>.</summary>
    public int Selected { get; private set; }

    /// <summary>Whether the selected keybind's alternative key is selected, not its main one.</summary>
    public bool OnAlternative => _alternativeColumn && SelectedRow.AlternativeId != null;

    /// <summary>The last action's result, shown under the rows; null when there's none.</summary>
    public string? Message { get; private set; }

    public bool MessageIsError { get; private set; }

    /// <summary>What the mod has to do before the screen goes on, or null.</summary>
    public ScreenRequest? Request { get; private set; }

    public static IReadOnlyList<ScreenTab> Tabs { get; } = new[] { ScreenTab.SongFolders, ScreenTab.Keybinds, ScreenTab.Display, ScreenTab.Updates };

    public static string TabName(ScreenTab tab) => tab switch
    {
        ScreenTab.SongFolders => "Song Folders",
        ScreenTab.Keybinds => "Keybinds",
        ScreenTab.Display => "Display",
        _ => "Updates",
    };

    /// <summary>Says there's a newer Roadie, for the main menu; null if there isn't one.</summary>
    public string? UpdateNotice => _updates.Newer is { } newer ? "Roadie " + newer + " is out." : null;

    public void Open()
    {
        IsOpen = true;
        Tab = ScreenTab.SongFolders;
        Selected = 0;
        _alternativeColumn = false;
        Request = null;
        _confirmRemove = null;
        ClearMessage();
        if (UpdateNotice is { } notice)
        {
            Show(true, notice + " See the Updates tab.");
        }
    }

    public void Close()
    {
        IsOpen = false;
        _confirmRemove = null;
    }

    /// <summary>The rows of the current tab, built fresh so they always match the settings
    /// and the last rescan.</summary>
    public IReadOnlyList<ScreenRow> Rows => Tab switch
    {
        ScreenTab.SongFolders => FolderRows(),
        ScreenTab.Keybinds => KeybindRows(),
        ScreenTab.Display => DisplayRows(),
        _ => UpdateRows(),
    };

    public ScreenRow SelectedRow => Rows[Selected];

    /// <summary>What each button does right now, for the footer.</summary>
    public IReadOnlyList<ScreenHint> Hints
    {
        get
        {
            if (Request is CaptureKeyRequest)
            {
                return new[] { new ScreenHint(ScreenButton.Back, "Cancel") };
            }

            if (Request != null)
            {
                return Array.Empty<ScreenHint>();
            }

            if (_confirmRemove != null)
            {
                return new[] { new ScreenHint(ScreenButton.Remove, "Remove"), new ScreenHint(ScreenButton.Back, "Keep it") };
            }

            var hints = new List<ScreenHint>();
            var row = SelectedRow;
            switch (row.Kind)
            {
                case RowKind.Folder when !IsBuiltin(Selected):
                    hints.Add(new ScreenHint(ScreenButton.Select, "Change"));
                    hints.Add(new ScreenHint(ScreenButton.Remove, "Remove"));
                    break;
                case RowKind.AddFolder:
                    hints.Add(new ScreenHint(ScreenButton.Select, "Add"));
                    break;
                case RowKind.Rescan:
                    hints.Add(new ScreenHint(ScreenButton.Select, "Rescan"));
                    break;
                case RowKind.Keybind or RowKind.GameKeybind:
                    hints.Add(new ScreenHint(ScreenButton.Select, "Change"));
                    hints.Add(new ScreenHint(ScreenButton.Remove, "Clear"));
                    hints.Add(new ScreenHint(ScreenButton.Reset, "Default"));
                    break;
                case RowKind.ResetKeybinds:
                    hints.Add(new ScreenHint(ScreenButton.Select, "Reset all"));
                    break;
                case RowKind.FpsCounter:
                    hints.Add(new ScreenHint(ScreenButton.Select, _settings.ShowsFps ? "Turn off" : "Turn on"));
                    break;
                case RowKind.CheckForUpdates:
                    hints.Add(new ScreenHint(ScreenButton.Select, "Check"));
                    break;
                case RowKind.AutomaticUpdateCheck:
                    hints.Add(new ScreenHint(ScreenButton.Select, _settings.ChecksForUpdates ? "Turn off" : "Turn on"));
                    break;
                case RowKind.GetUpdate:
                    hints.Add(new ScreenHint(ScreenButton.Select, "Open in browser"));
                    break;
            }

            hints.Add(new ScreenHint(ScreenButton.Left, row.AlternativeId != null ? "Alternative, tab" : "Switch tab"));
            hints.Add(new ScreenHint(ScreenButton.Back, "Back"));
            return hints;
        }
    }

    /// <summary>Reacts to a button press. Returns false when the screen ignored it.</summary>
    public bool Handle(ScreenButton button)
    {
        if (!IsOpen || Request != null)
        {
            return false;
        }

        if (_confirmRemove is { } id)
        {
            return HandleConfirm(button, id);
        }

        switch (button)
        {
            case ScreenButton.Up:
                Move(-1);
                return true;
            case ScreenButton.Down:
                Move(1);
                return true;
            case ScreenButton.Left when OnAlternative:
            case ScreenButton.Right when !OnAlternative && SelectedRow.AlternativeId != null:
                _alternativeColumn = !OnAlternative;
                return true;
            case ScreenButton.Left:
            case ScreenButton.Right:
                ShowTab(Tabs[((int)Tab + (button == ScreenButton.Left ? Tabs.Count - 1 : 1)) % Tabs.Count]);
                return true;
            case ScreenButton.Back:
                Close();
                return true;
            case ScreenButton.Select:
                return Choose();
            case ScreenButton.Remove:
                return Remove();
            case ScreenButton.Reset:
                return Reset();
            default:
                return false;
        }
    }

    /// <summary>Reacts to a mouse click. Clicking a folder or keybind selects it, so the footer
    /// can be used on it; clicking it again, or clicking a key, changes it.</summary>
    /// <returns>False when the screen ignored it.</returns>
    public bool Click(ScreenTarget target)
    {
        if (!IsOpen)
        {
            return false;
        }

        if (target is ButtonTarget button)
        {
            return button.Button == ScreenButton.Back && Request is CaptureKeyRequest ? CancelCapture() : Handle(button.Button);
        }

        if (Request != null || _confirmRemove != null)
        {
            return false;
        }

        switch (target)
        {
            case TabTarget tab when tab.Tab != Tab:
                ShowTab(tab.Tab);
                return true;
            case RowTarget row when row.Row >= 0 && row.Row < Rows.Count && Rows[row.Row].Kind != RowKind.Header:
                var again = row.Row == Selected;
                Selected = row.Row;
                _alternativeColumn = row.Alternative ?? (again && _alternativeColumn);
                if (!again)
                {
                    ClearMessage();
                }

                var selectFirst = SelectedRow.Kind is RowKind.Folder or RowKind.Keybind or RowKind.GameKeybind;
                return (selectFirst && !again && row.Alternative == null) || Choose();
            default:
                return false;
        }
    }

    /// <summary>Stops waiting for a new key. Returns false if the screen wasn't.</summary>
    public bool CancelCapture()
    {
        if (Request is not CaptureKeyRequest)
        {
            return false;
        }

        Request = null;
        ClearMessage();
        return true;
    }

    /// <summary>The folder picker closed: <paramref name="path"/> is the chosen folder, or
    /// null if the player cancelled it.</summary>
    public void FolderPicked(string? path)
    {
        if (Request is not PickFolderRequest pick)
        {
            return;
        }

        Request = null;
        if (path == null)
        {
            ClearMessage();
            return;
        }

        var result = pick.EditId is { } id ? _settings.EditFolder(id, path) : _settings.AddFolder(path);
        Show(result.Ok, result.Message);
        if (result.Ok && pick.EditId == null)
        {
            Selected = Rows.Count - 3; // the new folder, just above "Add a song folder"
        }
    }

    /// <summary>The key capture ended: <paramref name="key"/> is the new key, or null if the
    /// player cancelled.</summary>
    public void KeyCaptured(KeyCombo? key)
    {
        if (Request is not CaptureKeyRequest { Game: false } capture)
        {
            return;
        }

        Request = null;
        if (key is not { } k)
        {
            ClearMessage();
        }
        else if (!k.HasModifier && _gameKeybinds.UsedFor(k.Key) is { } use)
        {
            Show(false, k + " is already used for " + use);
        }
        else
        {
            var result = _keybinds.Set(capture.Action, k.ToString());
            Show(result.Ok, result.Message);
        }
    }

    /// <summary>The capture for one of the game's controls ended: <paramref name="key"/> is
    /// the new key's name, or null if the player cancelled.</summary>
    public void GameKeyCaptured(string? key)
    {
        if (Request is not CaptureKeyRequest { Game: true } capture)
        {
            return;
        }

        Request = null;
        if (key == null)
        {
            ClearMessage();
            return;
        }

        var result = _gameKeybinds.Set(capture.Action, key);
        Show(result.Ok, result.Message);
    }

    /// <summary>The rescan finished (or failed: <paramref name="result"/> says which).</summary>
    public void Rescanned(MenuResult result)
    {
        if (Request is not RescanRequest)
        {
            return;
        }

        Request = null;
        Show(result.Ok, result.Message);
    }

    /// <summary>The update check finished, or failed.</summary>
    public void UpdatesChecked(MenuResult result)
    {
        if (Request is not CheckForUpdatesRequest)
        {
            return;
        }

        Request = null;
        Show(result.Ok, result.Message);
    }

    /// <summary>The browser was asked to open a page: <paramref name="error"/> is why it
    /// couldn't, or null.</summary>
    public void PageOpened(string? error)
    {
        if (Request is not OpenPageRequest page)
        {
            return;
        }

        Request = null;
        Show(error == null, error == null
            ? "The download page is open in your browser. Close the game before installing."
            : "Couldn't open your browser. Go to " + page.Url);
    }

    private string SelectedKeybind => OnAlternative ? SelectedRow.AlternativeId! : SelectedRow.Id!;

    private bool Choose()
    {
        var row = SelectedRow;
        switch (row.Kind)
        {
            case RowKind.Folder:
                var folder = _settings.Folders()[Selected];
                if (folder.Builtin)
                {
                    Show(false, "Roadie's own Songs folder can't be changed. Add your other folders below it.");
                    return true;
                }

                Show(true, PickingMessage);
                Request = new PickFolderRequest(folder.Id, folder.Path);
                return true;
            case RowKind.AddFolder:
                Show(true, PickingMessage);
                Request = new PickFolderRequest(null, null);
                return true;
            case RowKind.Rescan:
                Show(true, "Rescanning...");
                Request = new RescanRequest();
                return true;
            case RowKind.Keybind:
            case RowKind.GameKeybind:
                var label = OnAlternative ? row.Text + " (alternative)" : row.Text;
                Show(true, "Press the new key for " + label + " (Esc to cancel)");
                Request = new CaptureKeyRequest(SelectedKeybind, label, row.Kind == RowKind.GameKeybind);
                return true;
            case RowKind.ResetKeybinds:
                var result = _keybinds.ResetAll();
                Show(result.Ok, result.Message);
                return true;
            case RowKind.FpsCounter:
                var fps = _settings.SetShowsFps(!_settings.ShowsFps);
                Show(fps.Ok, fps.Message);
                return true;
            case RowKind.CheckForUpdates:
                Show(true, "Checking for updates...");
                Request = new CheckForUpdatesRequest();
                return true;
            case RowKind.AutomaticUpdateCheck:
                var change = _settings.SetChecksForUpdates(!_settings.ChecksForUpdates);
                Show(change.Ok, change.Message);
                return true;
            case RowKind.GetUpdate:
                Request = new OpenPageRequest(UpdateChecker.DownloadPage);
                return true;
            default:
                return false;
        }
    }

    private bool Remove()
    {
        var row = SelectedRow;
        if (row.Kind == RowKind.Folder)
        {
            var folder = _settings.Folders()[Selected];
            if (folder.Builtin)
            {
                Show(false, "Roadie's own Songs folder can't be removed");
                return true;
            }

            _confirmRemove = folder.Id;
            Show(true, "Remove " + folder.Path + " from Roadie? Your songs stay where they are.");
            return true;
        }

        if (row.Kind is RowKind.Keybind or RowKind.GameKeybind)
        {
            var result = row.Kind == RowKind.Keybind ? _keybinds.Clear(SelectedKeybind) : _gameKeybinds.Clear(SelectedKeybind);
            Show(result.Ok, result.Message);
            return true;
        }

        return false;
    }

    private bool Reset()
    {
        var row = SelectedRow;
        if (row.Kind is not (RowKind.Keybind or RowKind.GameKeybind))
        {
            return false;
        }

        var result = row.Kind == RowKind.Keybind ? _keybinds.Reset(SelectedKeybind) : _gameKeybinds.Reset(SelectedKeybind);
        Show(result.Ok, result.Message);
        return true;
    }

    private bool HandleConfirm(ScreenButton button, int id)
    {
        if (button is ScreenButton.Remove or ScreenButton.Select)
        {
            _confirmRemove = null;
            var result = _settings.RemoveFolder(id);
            Show(result.Ok, result.Message);
            Selected = Math.Min(Selected, Rows.Count - 1);
            return true;
        }

        if (button == ScreenButton.Back)
        {
            _confirmRemove = null;
            ClearMessage();
            return true;
        }

        return false;
    }

    private void ShowTab(ScreenTab tab)
    {
        Tab = tab;
        Selected = 0;
        _alternativeColumn = false;
        if (SelectedRow.Kind == RowKind.Header)
        {
            Move(1);
        }

        ClearMessage();
    }

    /// <summary>Moves to the next row that can be selected, wrapping around.</summary>
    private void Move(int step)
    {
        var rows = Rows;
        do
        {
            Selected = (Selected + step + rows.Count) % rows.Count;
        }
        while (rows[Selected].Kind == RowKind.Header);
    }

    private bool IsBuiltin(int index) => Tab == ScreenTab.SongFolders && index == 0;

    private List<ScreenRow> FolderRows()
    {
        var rows = _settings.Folders().Select(FolderRowFor).ToList();
        rows.Add(new ScreenRow(RowKind.AddFolder, "Add a song folder", null, null, false));
        rows.Add(new ScreenRow(RowKind.Rescan, "Rescan songs", null, null, false));
        return rows;
    }

    private static ScreenRow FolderRowFor(FolderRow f)
    {
        var text = f.Path ?? "(no folder)";
        if (f.Builtin)
        {
            text += "  (Roadie's Songs folder)";
        }

        if (!f.Scanned)
        {
            return new ScreenRow(RowKind.Folder, text, null, "Not scanned yet", false);
        }

        if (f.Error != null)
        {
            return new ScreenRow(RowKind.Folder, text, null, "Can't scan: " + f.Error, true);
        }

        var songs = f.Songs == 1 ? "1 song" : string.Format(CultureInfo.InvariantCulture, "{0} songs", f.Songs ?? 0);
        return new ScreenRow(RowKind.Folder, text, null, songs, false);
    }

    private List<ScreenRow> KeybindRows()
    {
        var own = _keybinds.Keybinds();
        var rows = new List<ScreenRow>();
        foreach (var k in own.Where(k => k.AlternativeTo == null))
        {
            var alternative = own.Find(a => a.AlternativeTo == k.Action);
            rows.Add(new ScreenRow(
                RowKind.Keybind,
                k.Label,
                k.KeyText,
                k.IsDefault ? null : "Default: " + (k.Default?.ToString() ?? "None"),
                false,
                k.Action,
                alternative?.Action,
                alternative?.KeyText));
        }

        var game = _gameKeybinds.Keybinds();
        if (game.Count > 0)
        {
            rows.Insert(0, new ScreenRow(RowKind.Header, "Roadie", null, null, false));
        }

        string? section = null;
        foreach (var k in game)
        {
            if (k.Section != section)
            {
                section = k.Section;
                rows.Add(new ScreenRow(RowKind.Header, section, null, null, false));
            }

            rows.Add(new ScreenRow(
                RowKind.GameKeybind,
                k.Label,
                k.Key.Length == 0 ? "None" : k.Key,
                k.Key == k.Default ? null : "Default: " + k.Default,
                false,
                k.Id,
                k.AlternativeId,
                k.AlternativeId == null ? null : k.Alternative.Length == 0 ? "None" : k.Alternative));
        }

        rows.Add(new ScreenRow(RowKind.ResetKeybinds, "Reset all keybinds", null, null, false));
        return rows;
    }

    private List<ScreenRow> DisplayRows() => new()
    {
        new(RowKind.FpsCounter, "FPS counter", null, _settings.ShowsFps ? "On" : "Off", false),
    };

    /// <summary>The download is last, because it appears when a check finds one.</summary>
    private List<ScreenRow> UpdateRows()
    {
        var rows = new List<ScreenRow>
        {
            new(RowKind.CheckForUpdates, "Check for updates", null, "You have Roadie " + _updates.Version + ". " + _updates.Status, false),
            new(RowKind.AutomaticUpdateCheck, "Check when the game starts", null, _settings.ChecksForUpdates ? "On" : "Off", false),
        };
        if (_updates.Newer is { } newer)
        {
            rows.Add(new ScreenRow(RowKind.GetUpdate, "Get Roadie " + newer, null, "Opens the download page in your browser", false));
        }

        return rows;
    }

    private void Show(bool ok, string message)
    {
        Message = message;
        MessageIsError = !ok;
    }

    private void ClearMessage()
    {
        Message = null;
        MessageIsError = false;
    }
}
