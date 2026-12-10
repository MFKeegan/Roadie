using System.Globalization;
using Roadie.Settings;

namespace Roadie.Menus;

/// <summary>A row in the folder list.</summary>
/// <param name="Scanned">False for a folder added or edited since the last rescan.</param>
/// <param name="Songs">From the last rescan, when scanned.</param>
/// <param name="Error">From the last rescan, when scanned.</param>
public sealed record FolderRow(int Id, string? Path, bool Builtin, bool Scanned, int? Songs, string? Error);

/// <summary>What the in-game "Roadie Settings" menu does, apart from drawing it. The game
/// hooks connect the game's widgets to these (see GameHooks in the mod). Changes are
/// saved to settings.ini straight away; songs update on the next rescan.</summary>
public sealed class SettingsMenu
{
    private readonly RoadieApp _app;

    public SettingsMenu(RoadieApp app) => _app = app;

    /// <summary>Roadie's own Songs folder first (it can't be edited or removed), then the
    /// player's folders in the order added.</summary>
    public List<FolderRow> Folders()
    {
        FolderRow Row(int id, string? path, bool builtin)
        {
            var scanned = _app.Folders.TryGetValue(id, out var last) && last.Path == path;
            return new FolderRow(id, path, builtin, scanned, scanned ? last!.Songs : null, scanned ? last!.Error : null);
        }

        var rows = new List<FolderRow> { Row(RoadieApp.BuiltinId, _app.SongsDir, true) };
        rows.AddRange(_app.Settings.Folders.Select(f => Row(f.Id, f.Path, false)));
        return rows;
    }

    public FolderResult AddFolder(string? path) =>
        Change(s => s.AddFolder(path, _app.SongsDir), f => "Added " + f.Path + ". Rescan to load its songs.");

    public FolderResult EditFolder(int id, string? path) =>
        id == RoadieApp.BuiltinId
            ? FolderResult.Failed("Roadie's own Songs folder can't be changed")
            : Change(s => s.EditFolder(id, path, _app.SongsDir), f => "Changed to " + f.Path + ". Rescan to load its songs.");

    public FolderResult RemoveFolder(int id) =>
        id == RoadieApp.BuiltinId
            ? FolderResult.Failed("Roadie's own Songs folder can't be removed")
            : Change(s => s.RemoveFolder(id), f => "Removed " + f.Path + ". Rescan to update the song list.");

    /// <summary>Rereads settings.ini and scans every folder.</summary>
    public MenuResult Rescan()
    {
        _app.Rescan();
        var message = string.Format(CultureInfo.InvariantCulture, "Found {0} song(s)", _app.Songs.Count);
        if (_app.Problems.Count > 0)
        {
            message += string.Format(CultureInfo.InvariantCulture, ", skipped {0} folder(s) with problems", _app.Problems.Count);
        }

        return new MenuResult(true, message);
    }

    /// <summary>Whether Roadie looks for a newer version when the game starts.</summary>
    public bool ChecksForUpdates => _app.Settings.CheckForUpdates;

    public MenuResult SetChecksForUpdates(bool on) =>
        Change(s => s.CheckForUpdates = on, on ? "Roadie will check for updates when the game starts" : "Roadie won't check for updates on its own");

    /// <summary>Whether the FPS counter is on.</summary>
    public bool ShowsFps => _app.Settings.ShowFps;

    public MenuResult SetShowsFps(bool on) => Change(s => s.ShowFps = on, on ? "FPS counter on" : "FPS counter off");

    /// <summary>Changes a copy of the settings and keeps it only if it saves.</summary>
    private MenuResult Change(Action<UserSettings> edit, string message)
    {
        var copy = _app.Settings.Copy();
        edit(copy);
        if (_app.SaveSettings(copy) is { } error)
        {
            return MenuResult.Failed(error);
        }

        _app.Settings = copy;
        return new MenuResult(true, message);
    }

    /// <summary>Changes a copy of the settings and keeps it only if it saves.</summary>
    private FolderResult Change(Func<UserSettings, Result<SongFolder>> edit, Func<SongFolder, string> describe)
    {
        var copy = _app.Settings.Copy();
        var result = edit(copy);
        if (!result.Ok)
        {
            return FolderResult.Failed(result.Error!);
        }

        if (_app.SaveSettings(copy) is { } error)
        {
            return FolderResult.Failed(error);
        }

        _app.Settings = copy;
        var folder = result.Unwrap();
        return new FolderResult(true, describe(folder), folder);
    }
}

public sealed record FolderResult(bool Ok, string Message, SongFolder? Folder = null)
{
    public static FolderResult Failed(string message) => new(false, message);
}
