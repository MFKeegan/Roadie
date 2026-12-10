namespace Roadie.Songs;

/// <summary>Finds songs in a song folder, including song packs with songs in subfolders.</summary>
public sealed class SongScanner
{
    /// <summary>Deeper than this is almost certainly a wrong folder choice, like a whole drive.</summary>
    public const int MaxDepth = 8;

    private static readonly HashSet<string> SongFiles = new(StringComparer.Ordinal) { "song.ini", "notes.chart", "notes.mid" };

    private readonly IFileSystem _fs;
    private readonly SongReader _reader;

    public SongScanner(IFileSystem fs)
    {
        _fs = fs;
        _reader = new SongReader(fs);
    }

    public static List<Song> Sort(List<Song> songs)
    {
        songs.Sort((a, b) =>
        {
            var c = string.Compare(a.Artist, b.Artist, StringComparison.OrdinalIgnoreCase);
            if (c == 0)
            {
                c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            }

            return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
        });
        return songs;
    }

    /// <summary>Scans <paramref name="root"/>. A folder with a song.ini or chart is a song;
    /// other folders with subfolders are packs, searched in turn. A folder with only audio is
    /// reported as a song missing its files; folders with nothing song-like (artwork, videos)
    /// are skipped. Both lists are sorted. One bad folder never stops the scan.</summary>
    public (List<Song> Songs, List<SongProblem> Problems) Scan(string root)
    {
        var songs = new List<Song>();
        var problems = new List<SongProblem>();
        Visit(root, string.Empty, 1, songs, problems);
        Sort(songs);
        problems.Sort((a, b) => string.CompareOrdinal(a.Folder, b.Folder));
        return (songs, problems);
    }

    private void Visit(string folder, string prefix, int depth, List<Song> songs, List<SongProblem> problems)
    {
        // The song folder itself failing to list is the caller's problem to report;
        // a pack folder inside it failing is just skipped.
        var subfolders = depth == 1 ? _fs.GetDirectories(folder).ToList() : SafeList(() => _fs.GetDirectories(folder));
        foreach (var sub in subfolders.OrderBy(p => p, StringComparer.Ordinal))
        {
            var id = prefix + _fs.GetFileName(sub);
            try
            {
                var files = _reader.FilesByName(sub);
                var kind = Kind(files);
                if (kind != FolderKind.Song && _fs.GetDirectories(sub).Any())
                {
                    if (depth < MaxDepth)
                    {
                        Visit(sub, id + "/", depth + 1, songs, problems);
                    }
                    else
                    {
                        problems.Add(new SongProblem(id, $"folders nested too deeply (more than {MaxDepth})"));
                    }
                }
                else if (kind != FolderKind.Nothing)
                {
                    var song = _reader.Read(id, sub, files);
                    if (song.Ok)
                    {
                        songs.Add(song.Unwrap());
                    }
                    else
                    {
                        problems.Add(new SongProblem(id, song.Error!));
                    }
                }
            }
            catch (Exception e)
            {
                // one bad folder must never break the whole scan
                problems.Add(new SongProblem(id, "unexpected error: " + e.Message));
            }
        }
    }

    private static IEnumerable<string> SafeList(Func<IEnumerable<string>> list)
    {
        try
        {
            return list().ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    private enum FolderKind
    {
        Nothing,
        AudioOnly,
        Song,
    }

    private static FolderKind Kind(Dictionary<string, string> files)
    {
        var kind = FolderKind.Nothing;
        foreach (var name in files.Keys)
        {
            if (SongFiles.Contains(name))
            {
                return FolderKind.Song;
            }

            if (SongReader.AudioStem(name) != null)
            {
                kind = FolderKind.AudioOnly;
            }
        }

        return kind;
    }
}
