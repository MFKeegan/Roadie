using System.Globalization;
using Roadie.Input;

namespace Roadie.Menus;

/// <summary>The buttons the Roadie screen reacts to. The mod maps the game's own menu
/// input (guitar frets, gamepad, keyboard) onto these, so the screen works with whatever
/// the player uses for the game's menus.</summary>
public enum ScreenButton
{
    Up,
    Down,
    Left,
    Right,

    /// <summary>Green: choose the selected row.</summary>
    Select,

    /// <summary>Red: cancel, or close the screen.</summary>
    Back,

    /// <summary>Yellow: remove a folder, or clear a keybind.</summary>
    Remove,

    /// <summary>Blue: put a keybind back to its usual key.</summary>
    Reset,
}

public enum ScreenTab
{
    SongFolders,
    Keybinds,
}

public enum RowKind
{
    Folder,
    AddFolder,
    Rescan,
    Keybind,
    ResetKeybinds,
}

/// <summary>A row as the screen draws it.</summary>
/// <param name="Value">Shown on the right: a keybind's key.</param>
/// <param name="Detail">A second, dimmer line: song count, problem, default key.</param>
/// <param name="Problem">The detail is a problem, so it's drawn as one.</param>
public sealed record ScreenRow(RowKind Kind, string Text, string? Value, string? Detail, bool Problem);

/// <summary>A footer hint: which button does what right now.</summary>
public sealed record ScreenHint(ScreenButton Button, string Label);

/// <summary>Something the screen needs the mod to do. Until the mod reports back (with
/// <see cref="RoadieScreen.FolderPicked"/>, <see cref="RoadieScreen.KeyCaptured"/> or
/// <see cref="RoadieScreen.Rescanned"/>), the screen ignores input.</summary>
public abstract record ScreenRequest;

/// <summary>Show a folder picker. <paramref name="EditId"/> is the folder being changed,
/// or null to add a new one.</summary>
public sealed record PickFolderRequest(int? EditId, string? StartPath) : ScreenRequest;

/// <summary>Wait for the player to press a new key for an action.</summary>
public sealed record CaptureKeyRequest(string Action, string Label) : ScreenRequest;

/// <summary>Rescan every song folder (slow with a big library, so off the main thread).</summary>
public sealed record RescanRequest : ScreenRequest;

/// <summary>Roadie's own screen, opened from the "Roadie" button in the game's main menu:
/// song folders and keybinds. This is everything apart from drawing it and talking to the
/// game, so it can be tested without the game.</summary>
public sealed class RoadieScreen
{
    public const string PickingMessage = "Choose a folder in the window that opened";

    private readonly SettingsMenu _settings;
    private readonly KeybindsMenu _keybinds;
    private int? _confirmRemove;

    public RoadieScreen(SettingsMenu settings, KeybindsMenu keybinds)
    {
        _settings = settings;
        _keybinds = keybinds;
    }

    public bool IsOpen { get; private set; }

    public ScreenTab Tab { get; private set; }

    /// <summary>Index into <see cref="Rows"/>.</summary>
    public int Selected { get; private set; }

    /// <summary>The last action's result, shown under the rows; null when there's none.</summary>
    public string? Message { get; private set; }

    public bool MessageIsError { get; private set; }

    /// <summary>What the mod has to do before the screen goes on, or null.</summary>
    public ScreenRequest? Request { get; private set; }

    public static IReadOnlyList<ScreenTab> Tabs { get; } = new[] { ScreenTab.SongFolders, ScreenTab.Keybinds };

    public static string TabName(ScreenTab tab) => tab == ScreenTab.SongFolders ? "Song Folders" : "Keybinds";

    public void Open()
    {
        IsOpen = true;
        Tab = ScreenTab.SongFolders;
        Selected = 0;
        Request = null;
        _confirmRemove = null;
        ClearMessage();
    }

    public void Close()
    {
        IsOpen = false;
        _confirmRemove = null;
    }

    /// <summary>The rows of the current tab, built fresh so they always match the settings
    /// and the last rescan.</summary>
    public IReadOnlyList<ScreenRow> Rows => Tab == ScreenTab.SongFolders ? FolderRows() : KeybindRows();

    public ScreenRow SelectedRow => Rows[Selected];

    /// <summary>What each button does right now, for the footer.</summary>
    public IReadOnlyList<ScreenHint> Hints
    {
        get
        {
            if (Request is CaptureKeyRequest)
            {
                return new[] { new ScreenHint(ScreenButton.Back, "Cancel (Esc)") };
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
                case RowKind.Keybind:
                    hints.Add(new ScreenHint(ScreenButton.Select, "Change"));
                    hints.Add(new ScreenHint(ScreenButton.Remove, "Clear"));
                    hints.Add(new ScreenHint(ScreenButton.Reset, "Default"));
                    break;
                case RowKind.ResetKeybinds:
                    hints.Add(new ScreenHint(ScreenButton.Select, "Reset all"));
                    break;
            }

            hints.Add(new ScreenHint(ScreenButton.Left, "Switch tab"));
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
                Selected = (Selected + Rows.Count - 1) % Rows.Count;
                return true;
            case ScreenButton.Down:
                Selected = (Selected + 1) % Rows.Count;
                return true;
            case ScreenButton.Left:
            case ScreenButton.Right:
                Tab = Tab == ScreenTab.SongFolders ? ScreenTab.Keybinds : ScreenTab.SongFolders;
                Selected = 0;
                ClearMessage();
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
        if (Request is not CaptureKeyRequest capture)
        {
            return;
        }

        Request = null;
        if (key is { } k)
        {
            var result = _keybinds.Set(capture.Action, k.ToString());
            Show(result.Ok, result.Message);
        }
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
                var bind = _keybinds.Keybinds()[Selected];
                Show(true, "Press the new key for " + bind.Label + " (Esc to cancel)");
                Request = new CaptureKeyRequest(bind.Action, bind.Label);
                return true;
            case RowKind.ResetKeybinds:
                var result = _keybinds.ResetAll();
                Show(result.Ok, result.Message);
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

        if (row.Kind == RowKind.Keybind)
        {
            var result = _keybinds.Clear(_keybinds.Keybinds()[Selected].Action);
            Show(result.Ok, result.Message);
            return true;
        }

        return false;
    }

    private bool Reset()
    {
        if (SelectedRow.Kind != RowKind.Keybind)
        {
            return false;
        }

        var result = _keybinds.Reset(_keybinds.Keybinds()[Selected].Action);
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

    private bool IsBuiltin(int index) => Tab == ScreenTab.SongFolders && index == 0;

    private List<ScreenRow> FolderRows()
    {
        var rows = _settings.Folders().Select(FolderRowFor).ToList();
        rows.Add(new ScreenRow(RowKind.AddFolder, "Add a song folder", null, "Like your Clone Hero Songs folder", false));
        rows.Add(new ScreenRow(RowKind.Rescan, "Rescan songs", null, "After adding, changing or removing songs", false));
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
            return new ScreenRow(RowKind.Folder, text, null, "Not scanned yet: rescan to load its songs", false);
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
        var rows = _keybinds.Keybinds()
            .Select(k => new ScreenRow(
                RowKind.Keybind,
                k.Label,
                k.KeyText,
                k.IsDefault ? "Default" : "Default: " + (k.Default?.ToString() ?? "None"),
                false))
            .ToList();
        rows.Add(new ScreenRow(RowKind.ResetKeybinds, "Reset all keybinds", null, null, false));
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
