using System.Security.Cryptography;
using Roadie.Charts;
using Roadie.Songs;

namespace Roadie.Library;

/// <summary>One of the game's instruments in a song: the notes on each difficulty that has
/// any, easy to expert (0 = none).</summary>
public sealed record PartDetails(int Easy, int Medium, int Hard, int Expert)
{
    public static readonly PartDetails None = new(0, 0, 0, 0);

    public bool Any => Easy + Medium + Hard + Expert > 0;
}

/// <summary>What the game's song list needs to know that only the chart can tell.</summary>
public sealed record SongDetails
{
    /// <summary>Made from the chart file's contents, so it stays the same when the folder is
    /// renamed or moved, and is the same for everyone who has the song.</summary>
    public string ChartId { get; init; } = "";

    public PartDetails Lead { get; init; } = PartDetails.None;

    public PartDetails Rhythm { get; init; } = PartDetails.None;

    public PartDetails Drums { get; init; } = PartDetails.None;

    public long LengthMs { get; init; }

    public double MinBpm { get; init; }

    public double MaxBpm { get; init; }

    /// <summary>Why the song can't be played in the game, or null.</summary>
    public string? Problem { get; init; }

    public static SongDetails Read(IFileSystem fs, Song song)
    {
        byte[] data;
        try
        {
            data = fs.ReadAllBytes(song.Chart);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new SongDetails { Problem = "could not read the chart: " + e.Message };
        }

        var id = Convert.ToHexString(SHA256.HashData(data), 0, 12).ToLowerInvariant();
        var parsed = SongReader.ParseChart(song, data);
        if (!parsed.Ok)
        {
            return new SongDetails { ChartId = id, Problem = parsed.Error };
        }

        var chart = parsed.Unwrap();
        var bpms = chart.Tempos.Select(t => t.Bpm).DefaultIfEmpty(TempoMap.DefaultBpm).ToList();
        var details = new SongDetails
        {
            ChartId = id,
            Lead = Part(chart, GameParts.Lead(chart)),
            Rhythm = Part(chart, GameParts.Rhythm(chart)),
            Drums = Part(chart, GameParts.Drums(chart)),
            LengthMs = (long)(GameParts.LastNoteEnd(chart) * 1000 + Math.Max(0, chart.OffsetMs)),
            MinBpm = bpms.Min(),
            MaxBpm = bpms.Max(),
        };
        return details.Lead.Any || details.Rhythm.Any || details.Drums.Any
            ? details
            : details with { Problem = "no guitar, bass, rhythm or drums part" };
    }

    private static PartDetails Part(ParsedChart chart, Instrument? instrument)
    {
        if (instrument is not { } i)
        {
            return PartDetails.None;
        }

        int Count(Difficulty d) => chart.Tracks[i].TryGetValue(d, out var t) ? t.NoteCount : 0;
        return new PartDetails(Count(Difficulty.Easy), Count(Difficulty.Medium), Count(Difficulty.Hard), Count(Difficulty.Expert));
    }
}
