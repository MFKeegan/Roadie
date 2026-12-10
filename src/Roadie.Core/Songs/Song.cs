using Roadie.Charts;

namespace Roadie.Songs;

/// <summary>A song found in a song folder. The chart is parsed later, when the song is
/// played (<see cref="SongReader.LoadChart"/>), so scanning stays fast.</summary>
public sealed record Song
{
    /// <summary>The folder's path inside its song folder, joined with "/". Songs from the
    /// player's own folders are prefixed with the folder's id, like "2:Pack/Song".</summary>
    public string Id { get; init; } = "";

    /// <summary>The song folder id it came from (0 = Roadie's own Songs folder).</summary>
    public int Source { get; init; }

    /// <summary>Full path of the song's folder.</summary>
    public string Folder { get; init; } = "";

    public string Name { get; init; } = "";

    public string Artist { get; init; } = "";

    public string? Album { get; init; }

    public string? Genre { get; init; }

    public int? Year { get; init; }

    public string? Charter { get; init; }

    public double? LengthMs { get; init; }

    public double? PreviewStartMs { get; init; }

    /// <summary>song.ini's diff_guitar, diff_bass, diff_drums and diff_vocals, keyed
    /// guitar, bass, drums, vocals.</summary>
    public IReadOnlyDictionary<string, double> Difficulty { get; init; } = new Dictionary<string, double>();

    /// <summary>Full path of notes.mid or notes.chart.</summary>
    public string Chart { get; init; } = "";

    /// <summary>Audio stems by name (song, guitar, bass, ...), as full paths.</summary>
    public IReadOnlyDictionary<string, string> Audio { get; init; } = new Dictionary<string, string>();

    /// <summary>song.ini's delay: replaces the chart's offset.</summary>
    public double? DelayMs { get; init; }

    public ChartOptions ChartOptions { get; init; } = new();
}

/// <summary>A folder that looked like a song but couldn't be loaded.</summary>
public sealed record SongProblem(string Folder, string Reason);
