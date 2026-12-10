using System.Globalization;
using System.Text;
using Roadie.Input;

namespace Roadie.Settings;

/// <summary>One of the player's own song folders. Editing the path keeps the id, so its
/// songs keep their ids too.</summary>
public sealed record SongFolder(int Id, string Path);

/// <summary>The player's settings, changed from the in-game Roadie Settings and Keybinds
/// menus and saved as settings.ini next to Roadie's Songs folder. Releases don't ship
/// that file, so upgrades never overwrite it.
/// <code>
/// [folders]
/// 1 = D:\Clone Hero\Songs
/// [keybinds]
/// rescan = F7
/// [game keybinds]
/// FiveFretGuitar/Green/1 = A
/// [general]
/// debug = false
/// check_for_updates = true
/// show_fps = false
/// </code></summary>
public sealed class UserSettings
{
    public const string FileName = "settings.ini";

    private const string Header =
        "; Roadie settings. The Roadie Settings and Keybinds menus in the game change this file.\n" +
        "; You can also edit it by hand, then rescan in the game (F7) to apply.\n" +
        "; [folders]: <id> = <full path to a songs folder>\n" +
        "; [keybinds]: <action> = <key>, like F7 or Ctrl+Shift+R; leave it empty for no key\n" +
        "; [game keybinds]: the game's own controls you changed, easiest to set in the game\n" +
        "; [general]: debug = true logs more detail; check_for_updates = false\n" +
        ";   stops Roadie asking GitHub for a newer version when the game starts;\n" +
        ";   show_fps = true shows an FPS counter\n";

    public List<SongFolder> Folders { get; } = new();

    public Keybinds Keybinds { get; private set; } = new();

    /// <summary>The game controls the player gave another key: the binding's id (see
    /// <see cref="GameBinding.Id"/>) and the key's name, or empty for no key. Alternative keys
    /// are here too (<see cref="GameBinding.AlternativeId"/>).</summary>
    public SortedDictionary<string, string> GameKeys { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Extra logging.</summary>
    public bool Debug { get; set; }

    /// <summary>Look for a newer Roadie when the game starts.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Show the frame rate in the corner of the game.</summary>
    public bool ShowFps { get; set; }

    public UserSettings Copy()
    {
        var copy = new UserSettings { Keybinds = Keybinds.Copy(), Debug = Debug, CheckForUpdates = CheckForUpdates, ShowFps = ShowFps };
        copy.Folders.AddRange(Folders);
        foreach (var (id, key) in GameKeys)
        {
            copy.GameKeys[id] = key;
        }

        return copy;
    }

    public SongFolder? FindFolder(int id) => Folders.Find(f => f.Id == id);

    /// <summary>Adds a folder. <paramref name="reserved"/> is Roadie's own Songs folder,
    /// which is always scanned. Returns the new folder, or why it can't be added.</summary>
    public Result<SongFolder> AddFolder(string? path, string? reserved)
    {
        var normalized = PathRules.Normalize(path);
        if (!normalized.Ok)
        {
            return Result<SongFolder>.Fail(normalized.Error!);
        }

        var p = normalized.Unwrap();
        if (Conflict(p, null, reserved) is { } why)
        {
            return Result<SongFolder>.Fail(why);
        }

        var folder = new SongFolder(Folders.Count == 0 ? 1 : Folders.Max(f => f.Id) + 1, p);
        Folders.Add(folder);
        return Result<SongFolder>.Success(folder);
    }

    public Result<SongFolder> EditFolder(int id, string? path, string? reserved)
    {
        var index = Folders.FindIndex(f => f.Id == id);
        if (index < 0)
        {
            return Result<SongFolder>.Fail(NoFolder(id));
        }

        var normalized = PathRules.Normalize(path);
        if (!normalized.Ok)
        {
            return Result<SongFolder>.Fail(normalized.Error!);
        }

        var p = normalized.Unwrap();
        if (Conflict(p, id, reserved) is { } why)
        {
            return Result<SongFolder>.Fail(why);
        }

        Folders[index] = new SongFolder(id, p);
        return Result<SongFolder>.Success(Folders[index]);
    }

    public Result<SongFolder> RemoveFolder(int id)
    {
        var index = Folders.FindIndex(f => f.Id == id);
        if (index < 0)
        {
            return Result<SongFolder>.Fail(NoFolder(id));
        }

        var folder = Folders[index];
        Folders.RemoveAt(index);
        return Result<SongFolder>.Success(folder);
    }

    /// <summary>Reads settings.ini text. Bad lines are skipped and described in the
    /// problems, so one typo never loses the rest.</summary>
    public static (UserSettings Settings, List<string> Problems) Parse(string text)
    {
        var settings = new UserSettings();
        var problems = new List<string>();
        var ini = IniFile.Parse(text);

        var entries = new List<(int Id, string Path)>();
        foreach (var (key, value) in ini.Section("folders") ?? new Dictionary<string, string>())
        {
            if (int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id >= 1)
            {
                entries.Add((id, value));
            }
            else
            {
                problems.Add($"[folders] '{key}' is not a folder id (use 1, 2, 3, ...)");
            }
        }

        foreach (var (id, path) in entries.OrderBy(e => e.Id))
        {
            var normalized = PathRules.Normalize(path);
            var error = normalized.Ok ? settings.Conflict(normalized.Unwrap(), null, null) : normalized.Error;
            if (error != null)
            {
                problems.Add(string.Format(CultureInfo.InvariantCulture, "[folders] {0} = {1}: {2}", id, path, error));
            }
            else
            {
                settings.Folders.Add(new SongFolder(id, normalized.Unwrap()));
            }
        }

        var keys = ini.Section("keybinds") ?? new Dictionary<string, string>();
        foreach (var key in keys.Keys.Where(k => Keybinds.FindAction(k) == null))
        {
            problems.Add($"[keybinds] '{key}' is not something Roadie has a key for");
        }

        // Start with no keys so an earlier action's default can't block a later action's
        // chosen key; actions not in the file get their default afterwards.
        foreach (var action in Keybinds.Actions)
        {
            settings.Keybinds.Set(action.Id, null);
        }

        foreach (var action in Keybinds.Actions.Where(a => keys.ContainsKey(a.Id)))
        {
            var value = keys[action.Id];
            if (value.Length == 0)
            {
                continue;
            }

            var combo = KeyCombo.Parse(value);
            var error = combo.Ok ? settings.Keybinds.Set(action.Id, combo.Unwrap()) : combo.Error;
            if (error != null)
            {
                problems.Add($"[keybinds] {action.Id} = {value}: {error}; using no key");
            }
        }

        foreach (var action in Keybinds.Actions.Where(a => !keys.ContainsKey(a.Id) && a.Default != null))
        {
            if (settings.Keybinds.Set(action.Id, action.Default) is { } error)
            {
                problems.Add($"[keybinds] {action.Id} has no key: its usual key {action.Default}: {error}");
            }
        }

        foreach (var (id, value) in ini.Section("game keybinds") ?? new Dictionary<string, string>())
        {
            if (!GameBinding.IsId(id))
            {
                problems.Add($"[game keybinds] '{id}' is not a game control");
            }
            else if (value.Length > 0 && Input.GameKeys.Find(value) == null)
            {
                problems.Add($"[game keybinds] {id} = {value}: '{value}' isn't a key Roadie knows; using the game's key");
            }
            else
            {
                settings.GameKeys[id] = value.Length == 0 ? value : Input.GameKeys.Find(value)!.Name;
            }
        }

        var general = ini.Section("general");
        if (general != null && general.TryGetValue("debug", out var debug))
        {
            settings.Debug = IsOn(debug);
        }

        if (general != null && general.TryGetValue("check_for_updates", out var updates))
        {
            settings.CheckForUpdates = IsOn(updates);
        }

        if (general != null && general.TryGetValue("show_fps", out var fps))
        {
            settings.ShowFps = IsOn(fps);
        }

        problems.Sort(StringComparer.Ordinal);
        return (settings, problems);
    }

    public string Serialize()
    {
        var sb = new StringBuilder(Header);
        sb.Append("\n[folders]\n");
        foreach (var f in Folders)
        {
            sb.Append(f.Id.ToString(CultureInfo.InvariantCulture)).Append(" = ").Append(f.Path).Append('\n');
        }

        sb.Append("\n[keybinds]\n");
        foreach (var action in Keybinds.Actions)
        {
            sb.Append(action.Id).Append(" = ").Append(Keybinds.Get(action.Id)?.ToString() ?? string.Empty).Append('\n');
        }

        sb.Append("\n[game keybinds]\n");
        foreach (var (id, key) in GameKeys)
        {
            sb.Append(id).Append(" = ").Append(key).Append('\n');
        }

        sb.Append("\n[general]\n").Append("debug = ").Append(Debug ? "true" : "false").Append('\n');
        sb.Append("check_for_updates = ").Append(CheckForUpdates ? "true" : "false").Append('\n');
        sb.Append("show_fps = ").Append(ShowFps ? "true" : "false").Append('\n');
        return sb.ToString();
    }

    /// <summary>Loads settings.ini. A missing file is not a problem: it just means the
    /// player hasn't changed anything yet.</summary>
    public static (UserSettings Settings, List<string> Problems) Load(IFileSystem fs, string path)
    {
        foreach (var candidate in new[] { path, path + ".tmp" })
        {
            try
            {
                return Parse(TextDecoding.Decode(fs.ReadAllBytes(candidate)));
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                // a save that stopped between writing the .tmp file and renaming it
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return (new UserSettings(), new List<string> { "could not read " + candidate + ": " + e.Message });
            }
        }

        return (new UserSettings(), new List<string>());
    }

    /// <summary>Saves settings.ini. Returns null, or why it couldn't.</summary>
    public string? Save(IFileSystem fs, string path)
    {
        try
        {
            fs.WriteAllBytesAtomic(path, new UTF8Encoding(false).GetBytes(Serialize()));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "could not save " + path + ": " + e.Message;
        }
    }

    private static bool IsOn(string value) => value.ToLowerInvariant() is "true" or "1" or "yes" or "on";

    private static string NoFolder(int id) => "no song folder with id " + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Why <paramref name="path"/> can't be added next to the existing folders, or null.</summary>
    private string? Conflict(string path, int? exceptId, string? reserved)
    {
        if (reserved != null && (PathRules.Contains(reserved, path) || PathRules.Contains(path, reserved)))
        {
            return "that overlaps Roadie's own Songs folder, which is always scanned";
        }

        foreach (var f in Folders.Where(f => f.Id != exceptId))
        {
            if (string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                return "that folder is already added";
            }

            if (PathRules.Contains(f.Path, path))
            {
                return "that folder is inside " + f.Path + ", which is already added";
            }

            if (PathRules.Contains(path, f.Path))
            {
                return "that folder contains " + f.Path + ", which is already added";
            }
        }

        return null;
    }
}
