namespace Roadie.Charts;

// The parsed chart both readers (notes.chart and notes.mid) return.
// See docs/development.md, "Chart parsing". Ticks are chart ticks; times are
// seconds from the start of the chart, before any audio offset.

public enum Instrument
{
    Guitar,
    GuitarCoop,
    Bass,
    Rhythm,
    Keys,
    Drums,
    GhlGuitar,
    GhlBass,
    GhlRhythm,
    GhlCoop,
}

public enum Difficulty
{
    Easy,
    Medium,
    Hard,
    Expert,
}

/// <summary>Fret lanes. Declared in display order: 5-fret is Open, Green..Orange;
/// 6-fret is Open, W1..W3, B1..B3.</summary>
public enum Lane
{
    Open,
    Green,
    Red,
    Yellow,
    Blue,
    Orange,
    W1,
    W2,
    W3,
    B1,
    B2,
    B3,
}

/// <summary>Drum lanes in display order. 4-lane drums don't use Orange.</summary>
public enum DrumLane
{
    Kick,
    Red,
    Yellow,
    Blue,
    Orange,
    Green,
}

public enum NoteType
{
    Strum,
    Hopo,
    Tap,
}

public static class InstrumentInfo
{
    public static bool IsSixFret(this Instrument instrument) =>
        instrument is Instrument.GhlGuitar or Instrument.GhlBass or Instrument.GhlRhythm or Instrument.GhlCoop;
}

public sealed record Tempo(long Tick, double Bpm, double Time);

public sealed record TimeSignature(long Tick, int Numerator, int Denominator, double Time);

public sealed record Section(long Tick, double Time, string Name);

public sealed record TextEvent(long Tick, double Time, string Text);

/// <summary>Star power, solos, fills, rolls and vocal phrases.</summary>
public sealed record Phrase(long Tick, long Length, double Time, double EndTime, bool Double = false);

/// <summary>A fret note or chord.</summary>
public sealed record Chord(
    long Tick,
    double Time,
    IReadOnlyList<Lane> Lanes,
    IReadOnlyDictionary<Lane, long> Lengths,
    long Length,
    double EndTime,
    NoteType Type);

public sealed record DrumNote(
    long Tick,
    double Time,
    DrumLane Lane,
    bool Cymbal,
    bool Accent,
    bool Ghost,
    bool DoubleKick);

public sealed record VocalNote(long Tick, long Length, double Time, double EndTime, int Pitch, string? Lyric);

public sealed class Track
{
    /// <summary>Fret notes (every instrument but drums).</summary>
    public IReadOnlyList<Chord> Chords { get; init; } = Array.Empty<Chord>();

    /// <summary>Drum notes.</summary>
    public IReadOnlyList<DrumNote> DrumNotes { get; init; } = Array.Empty<DrumNote>();

    public IReadOnlyList<Phrase> StarPower { get; init; } = Array.Empty<Phrase>();

    public IReadOnlyList<Phrase> Solos { get; init; } = Array.Empty<Phrase>();

    public IReadOnlyList<Phrase> Fills { get; init; } = Array.Empty<Phrase>();

    public IReadOnlyList<Phrase> Rolls { get; init; } = Array.Empty<Phrase>();

    public bool FiveLane { get; init; }

    public bool Pro { get; init; }

    public int NoteCount => Chords.Count + DrumNotes.Count;
}

public sealed class Vocals
{
    /// <summary>Sung notes with pitches (notes.mid only).</summary>
    public IReadOnlyList<VocalNote> Notes { get; init; } = Array.Empty<VocalNote>();

    public IReadOnlyList<TextEvent> Lyrics { get; init; } = Array.Empty<TextEvent>();

    public IReadOnlyList<Phrase> Phrases { get; init; } = Array.Empty<Phrase>();
}

/// <summary>Song details from notes.chart's [Song] section.</summary>
public sealed record ChartMetadata
{
    public string? Name { get; init; }

    public string? Artist { get; init; }

    public string? Album { get; init; }

    public string? Genre { get; init; }

    public int? Year { get; init; }

    public string? Charter { get; init; }

    public double? Difficulty { get; init; }

    public double? PreviewStartMs { get; init; }

    public double? PreviewEndMs { get; init; }

    public double? OffsetMs { get; init; }
}

/// <summary>Chart settings from song.ini. Unset values use the format's defaults.</summary>
public sealed record ChartOptions
{
    /// <summary>Natural HOPO distance in ticks.</summary>
    public double? HopoFrequency { get; init; }

    /// <summary>Natural HOPOs up to an eighth note apart.</summary>
    public bool? EighthNoteHopo { get; init; }

    /// <summary>Sustains this many ticks or shorter become plain notes.</summary>
    public double? SustainCutoffThreshold { get; init; }

    public bool? ProDrums { get; init; }

    public bool? FiveLaneDrums { get; init; }
}

public sealed class ParsedChart
{
    /// <summary>"chart" or "mid".</summary>
    public string Format { get; init; } = "";

    /// <summary>Ticks per beat.</summary>
    public int Resolution { get; init; }

    public ChartMetadata Metadata { get; init; } = new();

    /// <summary>song.ini's delay, else notes.chart's Offset. Not applied to the times.</summary>
    public double OffsetMs { get; set; }

    public IReadOnlyList<Tempo> Tempos { get; init; } = Array.Empty<Tempo>();

    public IReadOnlyList<TimeSignature> TimeSignatures { get; init; } = Array.Empty<TimeSignature>();

    public IReadOnlyList<Section> Sections { get; init; } = Array.Empty<Section>();

    /// <summary>Other global events.</summary>
    public IReadOnlyList<TextEvent> Events { get; init; } = Array.Empty<TextEvent>();

    /// <summary>Instrument, then difficulty. Only difficulties with notes are listed.</summary>
    public IReadOnlyDictionary<Instrument, IReadOnlyDictionary<Difficulty, Track>> Tracks { get; init; } =
        new Dictionary<Instrument, IReadOnlyDictionary<Difficulty, Track>>();

    /// <summary>Null without lyrics or sung notes.</summary>
    public Vocals? Vocals { get; init; }

    public bool HasNotes => Tracks.Values.Any(diffs => diffs.Values.Any(t => t.NoteCount > 0));
}
