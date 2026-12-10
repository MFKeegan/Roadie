using System.Globalization;
using Roadie.Library;
using Roadie.Settings;
using Roadie.Songs;

namespace Roadie;

/// <summary>A song folder as of the last scan.</summary>
public sealed record FolderScan(string? Path, int Songs, string? Error);

/// <summary>A problem found while scanning, with the folder as the player would see it.</summary>
public sealed record ScanProblem(string Folder, string Reason, int Source);

/// <summary>Roadie's running state: the player's settings and the songs found in every
/// song folder. The mod makes one; the game hooks and the in-game menus use it.
/// <para>Song folders: id 0 is Roadie's own Songs folder (UserData\Roadie\Songs), always
/// scanned; ids 1 and up are the player's folders from settings.ini. Songs from the
/// player's folders get ids like "2:Pack/Song", so two folders can both hold a "Song"
/// without clashing. ':' can't appear in a Windows folder name.</para></summary>
public sealed class RoadieApp
{
    public const int BuiltinId = 0;

    private readonly IFileSystem _fs;
    private readonly ILog _log;
    private readonly object _scanLock = new();

    /// <param name="dataDir">Roadie's folder: UserData\Roadie in the game folder. Holds
    /// Songs\ and settings.ini.</param>
    public RoadieApp(IFileSystem fs, ILog log, string dataDir)
    {
        _fs = fs;
        _log = log;
        DataDir = dataDir;
        SongsDir = fs.Combine(dataDir, "Songs");
        SettingsPath = fs.Combine(dataDir, UserSettings.FileName);
    }

    public string DataDir { get; }

    /// <summary>Roadie's own Songs folder.</summary>
    public string SongsDir { get; }

    public string SettingsPath { get; }

    // Replaced as a whole by Rescan, so readers on another thread always see a
    // complete list.
    public UserSettings Settings { get; set; } = new();

    public IReadOnlyList<Song> Songs { get; private set; } = Array.Empty<Song>();

    /// <summary>The songs the game can play, from the last scan.</summary>
    public SongLibrary Library { get; private set; } = SongLibrary.Empty;

    public IReadOnlyList<ScanProblem> Problems { get; private set; } = Array.Empty<ScanProblem>();

    /// <summary>The last scan, by folder id.</summary>
    public IReadOnlyDictionary<int, FolderScan> Folders { get; private set; } = new Dictionary<int, FolderScan>();

    /// <summary>Rereads settings.ini. Returns the problems found in it.</summary>
    public List<string> LoadSettings()
    {
        var (settings, problems) = UserSettings.Load(_fs, SettingsPath);
        Settings = settings;
        return problems;
    }

    /// <summary>Saves <paramref name="settings"/> (default: the current ones). Returns
    /// null, or why it couldn't.</summary>
    public string? SaveSettings(UserSettings? settings = null)
    {
        try
        {
            _fs.CreateDirectory(DataDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "could not save " + SettingsPath + ": " + e.Message;
        }

        return (settings ?? Settings).Save(_fs, SettingsPath);
    }

    /// <summary>Creates Roadie's own Songs folder if it's missing.</summary>
    public void EnsureSongsDir()
    {
        try
        {
            _fs.CreateDirectory(SongsDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Couldn't create the Songs folder " + SongsDir + ": " + e.Message);
        }
    }

    /// <summary>Writes the default settings.ini on first run, so players have a file to
    /// edit that lists every setting.</summary>
    public void EnsureSettingsFile()
    {
        if (_fs.FileExists(SettingsPath) || _fs.FileExists(SettingsPath + ".tmp"))
        {
            return;
        }

        if (SaveSettings(new UserSettings()) is { } error)
        {
            _log.Warn("Couldn't create settings.ini: " + error);
        }
    }

    /// <summary>Rereads settings.ini and scans every song folder. Safe to call from a
    /// background thread; two scans never run at once.</summary>
    public void Rescan()
    {
        lock (_scanLock)
        {
            foreach (var p in LoadSettings())
            {
                _log.Warn("settings.ini: " + p);
            }

            var found = new List<Song>();
            var problems = new List<ScanProblem>();
            var folders = new Dictionary<int, FolderScan>();
            var scanner = new SongScanner(_fs);

            void Scan(int id, string path)
            {
                List<Song> list;
                List<SongProblem> probs;
                try
                {
                    (list, probs) = scanner.Scan(path);
                }
                catch (Exception e)
                {
                    folders[id] = new FolderScan(path, 0, e.Message);
                    _log.Warn("Can't scan song folder " + path + ": " + e.Message);
                    return;
                }

                foreach (var p in probs)
                {
                    var shown = id == BuiltinId ? p.Folder : _fs.Combine(path, p.Folder.Replace('/', '\\'));
                    problems.Add(new ScanProblem(shown, p.Reason, id));
                    _log.Warn("Skipping " + shown + ": " + p.Reason);
                }

                foreach (var s in list)
                {
                    found.Add(s with { Id = id == BuiltinId ? s.Id : Prefixed(id, s.Id), Source = id });
                }

                folders[id] = new FolderScan(path, list.Count, null);
                _log.Info(string.Format(CultureInfo.InvariantCulture, "Found {0} custom song(s) in {1}", list.Count, path));
            }

            if (_fs.DirectoryExists(SongsDir))
            {
                Scan(BuiltinId, SongsDir);
            }
            else
            {
                folders[BuiltinId] = new FolderScan(SongsDir, 0, "folder not found");
                _log.Warn("Songs folder not found (" + SongsDir + "). Create it and press " + RescanKeyName() + " to rescan.");
            }

            foreach (var f in Settings.Folders)
            {
                if (_fs.DirectoryExists(f.Path))
                {
                    Scan(f.Id, f.Path);
                }
                else
                {
                    folders[f.Id] = new FolderScan(f.Path, 0, "folder not found");
                    _log.Warn("Can't scan song folder " + f.Path + ": folder not found");
                }
            }

            Songs = SongScanner.Sort(found);
            Problems = problems;
            Folders = folders;
            Library = BuildLibrary(Songs);
            if (Settings.Folders.Count > 0)
            {
                _log.Info(string.Format(CultureInfo.InvariantCulture, "{0} custom song(s) in total", found.Count));
            }

            if (Settings.Debug)
            {
                foreach (var s in found)
                {
                    _log.Debug("  " + s.Artist + " - " + s.Name + " [" + s.Id + "]");
                }
            }
        }
    }

    private SongLibrary BuildLibrary(IReadOnlyList<Song> songs)
    {
        if (songs.Count == 0)
        {
            return SongLibrary.Empty;
        }

        var library = SongLibrary.Build(_fs, songs, _fs.Combine(DataDir, "songs.cache"), _log);
        foreach (var (song, reason) in library.Unplayable)
        {
            _log.Warn("Not in the game's song list: " + song.Folder + ": " + reason);
        }

        _log.Info(string.Format(CultureInfo.InvariantCulture, "{0} custom song(s) ready for the game's song list", library.Songs.Count));
        return library;
    }

    private static string Prefixed(int id, string songId) => id.ToString(CultureInfo.InvariantCulture) + ":" + songId;

    private string RescanKeyName() => Settings.Keybinds.Get(Input.Keybinds.Rescan)?.ToString() ?? "the rescan key";
}
