using System.Text.Json;
using Roadie.Songs;

namespace Roadie.Library;

/// <summary>The custom songs the game can play. Building it reads every chart, which takes a
/// while for a big collection, so what was found is kept in a cache file and only new and
/// changed charts are read again.</summary>
public sealed class SongLibrary
{
    /// <summary>Raise when the same chart would give different details.</summary>
    private const int CacheVersion = 1;

    public static readonly SongLibrary Empty = new(Array.Empty<LibrarySong>(), Array.Empty<(Song, string)>());

    private readonly Dictionary<string, LibrarySong> _byId;

    private SongLibrary(IReadOnlyList<LibrarySong> songs, IReadOnlyList<(Song Song, string Reason)> unplayable)
    {
        Songs = songs;
        Unplayable = unplayable;
        _byId = songs.ToDictionary(s => s.GameId, StringComparer.Ordinal);
    }

    public IReadOnlyList<LibrarySong> Songs { get; }

    /// <summary>Songs left out, with the reason.</summary>
    public IReadOnlyList<(Song Song, string Reason)> Unplayable { get; }

    /// <summary>The reason given for a song whose chart is already in the library.</summary>
    public const string DuplicateChart = "duplicate chart";

    public LibrarySong? Find(string? gameId) => gameId != null && _byId.TryGetValue(gameId, out var s) ? s : null;

    public static SongLibrary Build(IFileSystem fs, IReadOnlyList<Song> songs, string cachePath, ILog log)
    {
        var cache = LoadCache(fs, cachePath);
        var read = new (string Key, SongDetails Details)[songs.Count];
        var added = 0;

        // Half the processors: this runs while the game is starting up.
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        Parallel.For(0, songs.Count, options, i =>
        {
            var key = Key(fs, songs[i]);
            if (key != null && cache.TryGetValue(key, out var known))
            {
                read[i] = (key, known);
                return;
            }

            Interlocked.Increment(ref added);
            SongDetails details;
            try
            {
                details = SongDetails.Read(fs, songs[i]);
            }
            catch (Exception e)
            {
                details = new SongDetails { Problem = "could not read the chart: " + e.Message };
            }

            read[i] = (key ?? "", details);
        });

        var playable = new List<LibrarySong>();
        var unplayable = new List<(Song, string)>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < songs.Count; i++)
        {
            var problem = read[i].Details.Problem
                ?? (SongStems.For(songs[i].Audio).Count == 0 ? "no .ogg, .mp3 or .wav audio (.opus isn't supported yet)" : null);
            var id = LibrarySong.IdPrefix + read[i].Details.ChartId;
            if (problem != null)
            {
                unplayable.Add((songs[i], problem));
            }
            else if (ids.Add(id))
            {
                playable.Add(new LibrarySong(id, songs[i], read[i].Details));
            }
            else
            {
                unplayable.Add((songs[i], DuplicateChart));
            }
        }

        if (added > 0 || cache.Count != read.Length)
        {
            SaveCache(fs, cachePath, read, log);
        }

        return new SongLibrary(playable, unplayable);
    }

    /// <summary>Null when the file can't be looked at.</summary>
    private static string? Key(IFileSystem fs, Song song)
    {
        try
        {
            return song.Chart + "|" + fs.Stamp(song.Chart) + "|" + song.DelayMs?.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static Dictionary<string, SongDetails> LoadCache(IFileSystem fs, string path)
    {
        try
        {
            if (fs.FileExists(path) && JsonSerializer.Deserialize<CacheFile>(fs.ReadAllBytes(path)) is { Version: CacheVersion, Songs: { } songs })
            {
                return songs;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Rebuilt below.
        }

        return new Dictionary<string, SongDetails>();
    }

    private static void SaveCache(IFileSystem fs, string path, (string Key, SongDetails Details)[] read, ILog log)
    {
        var songs = new Dictionary<string, SongDetails>(StringComparer.Ordinal);
        foreach (var (key, details) in read)
        {
            if (key.Length > 0 && details.ChartId.Length > 0)
            {
                songs[key] = details;
            }
        }

        try
        {
            fs.WriteAllBytesAtomic(path, JsonSerializer.SerializeToUtf8Bytes(new CacheFile { Version = CacheVersion, Songs = songs }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warn("Couldn't save " + path + ": " + e.Message);
        }
    }

    private sealed class CacheFile
    {
        public int Version { get; set; }

        public Dictionary<string, SongDetails>? Songs { get; set; }
    }
}
