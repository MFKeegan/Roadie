using System.Globalization;
using Roadie.Charts;

namespace Roadie.Songs;

/// <summary>Reads one song folder. See docs/song-format.md.</summary>
public sealed class SongReader
{
    public static readonly string[] ChartFiles = { "notes.mid", "notes.chart" };

    public static readonly IReadOnlyCollection<string> AudioExtensions = new HashSet<string>(StringComparer.Ordinal) { "ogg", "opus", "wav", "mp3" };

    public static readonly IReadOnlyCollection<string> Stems = new HashSet<string>(StringComparer.Ordinal)
    {
        "song", "guitar", "bass", "rhythm", "keys",
        "vocals", "vocals_1", "vocals_2",
        "drums", "drums_1", "drums_2", "drums_3", "drums_4",
        "crowd",
    };

    private readonly IFileSystem _fs;

    public SongReader(IFileSystem fs) => _fs = fs;

    /// <summary>The stem name if <paramref name="fileName"/> (lowercase) is a recognized
    /// audio file, like "guitar" for "guitar.ogg"; otherwise null.</summary>
    public static string? AudioStem(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        if (dot <= 0 || dot == fileName.Length - 1)
        {
            return null;
        }

        var stem = fileName[..dot];
        return AudioExtensions.Contains(fileName[(dot + 1)..]) && Stems.Contains(stem) ? stem : null;
    }

    /// <summary>Files in a folder by lowercase name.</summary>
    public Dictionary<string, string> FilesByName(string folder)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in _fs.GetFiles(folder))
        {
            map[_fs.GetFileName(path).ToLowerInvariant()] = path;
        }

        return map;
    }

    /// <summary>Reads a song folder. <paramref name="id"/> is its path inside the song folder.</summary>
    public Result<Song> Read(string id, string folder) => Read(id, folder, FilesByName(folder));

    internal Result<Song> Read(string id, string folder, Dictionary<string, string> files)
    {
        Dictionary<string, string>? meta = null;
        files.TryGetValue("song.ini", out var iniPath);
        if (iniPath != null)
        {
            IniFile ini;
            try
            {
                ini = IniFile.Parse(_fs.ReadAllBytes(iniPath));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Result<Song>.Fail("could not read song.ini: " + e.Message);
            }

            meta = ini.Section("song");
            if (meta == null)
            {
                return Result<Song>.Fail("song.ini has no [song] section");
            }

            meta = new Dictionary<string, string>(meta, StringComparer.Ordinal);
        }

        // A folder saved from Moonscraper may keep its details only in notes.chart.
        if (files.TryGetValue("notes.chart", out var chartPath) && (meta == null || Empty(meta, "name") || Empty(meta, "artist")))
        {
            ChartMetadata? fromChart = null;
            try
            {
                fromChart = ChartReader.ReadMetadata(_fs.ReadAllBytes(chartPath));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (meta == null)
                {
                    return Result<Song>.Fail("missing song.ini, and could not read notes.chart: " + e.Message);
                }
            }

            meta ??= new Dictionary<string, string>(StringComparer.Ordinal);
            if (fromChart != null)
            {
                Fill(meta, "name", fromChart.Name);
                Fill(meta, "artist", fromChart.Artist);
                Fill(meta, "album", fromChart.Album);
                Fill(meta, "genre", fromChart.Genre);
                Fill(meta, "year", fromChart.Year?.ToString(CultureInfo.InvariantCulture));
                Fill(meta, "charter", fromChart.Charter);
                Fill(meta, "preview_start_time", fromChart.PreviewStartMs?.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (meta == null)
        {
            return Result<Song>.Fail("missing song.ini");
        }

        var source = iniPath != null ? "song.ini" : "notes.chart";
        if (Empty(meta, "name"))
        {
            return Result<Song>.Fail(source + " is missing name");
        }

        if (Empty(meta, "artist"))
        {
            return Result<Song>.Fail(source + " is missing artist");
        }

        var chart = ChartFiles.Select(name => files.TryGetValue(name, out var p) ? p : null).FirstOrDefault(p => p != null);
        if (chart == null)
        {
            return Result<Song>.Fail("missing chart (notes.mid or notes.chart)");
        }

        var audio = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, path) in files)
        {
            if (AudioStem(name) is { } stem)
            {
                audio[stem] = path;
            }
        }

        if (audio.Count == 0)
        {
            return Result<Song>.Fail("no audio files (e.g. song.ogg, guitar.ogg)");
        }

        var difficulty = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var inst in new[] { "guitar", "bass", "drums", "vocals" })
        {
            if (Number(meta, "diff_" + inst) is { } d)
            {
                difficulty[inst] = d;
            }
        }

        var year = Number(meta, "year");
        return Result<Song>.Success(new Song
        {
            Id = id,
            Folder = folder,
            Name = meta["name"],
            Artist = meta["artist"],
            Album = Get(meta, "album"),
            Genre = Get(meta, "genre"),
            Year = year is { } y && y == Math.Floor(y) && Math.Abs(y) < int.MaxValue ? (int)y : null,
            Charter = Get(meta, "charter") ?? Get(meta, "frets"),
            LengthMs = Number(meta, "song_length"),
            PreviewStartMs = Number(meta, "preview_start_time"),
            Difficulty = difficulty,
            Chart = chart,
            Audio = audio,
            DelayMs = Number(meta, "delay"),
            ChartOptions = new ChartOptions
            {
                HopoFrequency = Ticks(meta, "hopo_frequency"),
                EighthNoteHopo = Bool(meta, "eighthnote_hopo"),
                SustainCutoffThreshold = Ticks(meta, "sustain_cutoff_threshold"),
                ProDrums = Bool(meta, "pro_drums"),
                FiveLaneDrums = Bool(meta, "five_lane_drums"),
            },
        });
    }

    /// <summary>Reads and parses a song's chart. Fails if it can't be read or parsed, or
    /// has no notes.</summary>
    public Result<ParsedChart> LoadChart(Song song)
    {
        byte[] data;
        try
        {
            data = _fs.ReadAllBytes(song.Chart);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Result<ParsedChart>.Fail("could not read " + song.Chart + ": " + e.Message);
        }

        return ParseChart(song, data);
    }

    /// <summary>Like <see cref="LoadChart"/>, for a chart file that's already been read.</summary>
    internal static Result<ParsedChart> ParseChart(Song song, byte[] data)
    {
        var parsed = song.Chart.EndsWith(".chart", StringComparison.OrdinalIgnoreCase)
            ? ChartReader.Parse(data, song.ChartOptions)
            : MidChartReader.Parse(data, song.ChartOptions);
        if (!parsed.Ok)
        {
            return Result<ParsedChart>.Fail("could not parse " + song.Chart + ": " + parsed.Error);
        }

        var chart = parsed.Unwrap();
        if (!chart.HasNotes)
        {
            return Result<ParsedChart>.Fail("chart has no notes: " + song.Chart);
        }

        if (song.DelayMs is { } delay)
        {
            chart.OffsetMs = delay;
        }

        return Result<ParsedChart>.Success(chart);
    }

    private static string? Get(Dictionary<string, string> meta, string key) =>
        meta.TryGetValue(key, out var v) && v.Length > 0 ? v : null;

    private static bool Empty(Dictionary<string, string> meta, string key) => Get(meta, key) == null;

    private static void Fill(Dictionary<string, string> meta, string key, string? value)
    {
        if (Empty(meta, key) && !string.IsNullOrEmpty(value))
        {
            meta[key] = value!;
        }
    }

    private static double? Number(Dictionary<string, string> meta, string key) =>
        Get(meta, key) is { } s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && !double.IsNaN(n) && !double.IsInfinity(n)
            ? n
            : null;

    /// <summary>Ticks; song.ini uses -1 and 0 for "default".</summary>
    private static double? Ticks(Dictionary<string, string> meta, string key) => Number(meta, key) is > 0 and var n ? n : null;

    /// <summary>Null when unset, otherwise true for True/1/yes/on.</summary>
    private static bool? Bool(Dictionary<string, string> meta, string key) =>
        Get(meta, key) is { } s ? s.ToLowerInvariant() is "true" or "1" or "yes" or "on" : null;
}
