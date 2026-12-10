using System.Globalization;
using System.Text.RegularExpressions;

namespace Roadie.Charts;

/// <summary>Reads Moonscraper's .chart format (notes.chart).</summary>
public static class ChartReader
{
    public const int DefaultResolution = 192;

    private const int Forced = 5;
    private const int TapNote = 6;

    private static readonly Dictionary<string, Instrument> Instruments = new(StringComparer.Ordinal)
    {
        ["Single"] = Instrument.Guitar,
        ["DoubleGuitar"] = Instrument.GuitarCoop,
        ["DoubleBass"] = Instrument.Bass,
        ["DoubleRhythm"] = Instrument.Rhythm,
        ["Keyboard"] = Instrument.Keys,
        ["Drums"] = Instrument.Drums,
        ["GHLGuitar"] = Instrument.GhlGuitar,
        ["GHLBass"] = Instrument.GhlBass,
        ["GHLRhythm"] = Instrument.GhlRhythm,
        ["GHLCoop"] = Instrument.GhlCoop,
    };

    private static readonly Dictionary<string, Difficulty> Difficulties = new(StringComparer.Ordinal)
    {
        ["Easy"] = Difficulty.Easy,
        ["Medium"] = Difficulty.Medium,
        ["Hard"] = Difficulty.Hard,
        ["Expert"] = Difficulty.Expert,
    };

    private static readonly Dictionary<int, Lane> FiveFret = new()
    {
        [0] = Lane.Green, [1] = Lane.Red, [2] = Lane.Yellow, [3] = Lane.Blue, [4] = Lane.Orange, [7] = Lane.Open,
    };

    private static readonly Dictionary<int, Lane> SixFret = new()
    {
        [0] = Lane.W1, [1] = Lane.W2, [2] = Lane.W3, [3] = Lane.B1, [4] = Lane.B2, [7] = Lane.Open, [8] = Lane.B3,
    };

    private static readonly DrumLane[] FourLaneDrums = { DrumLane.Kick, DrumLane.Red, DrumLane.Yellow, DrumLane.Blue, DrumLane.Green };
    private static readonly DrumLane[] FiveLaneDrums = { DrumLane.Kick, DrumLane.Red, DrumLane.Yellow, DrumLane.Blue, DrumLane.Orange, DrumLane.Green };

    private static readonly Regex Header = new(@"^\s*\[(.*?)\]\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex KeyValue = new(@"^([^=]*?)\s*=\s*(.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex Entry = new(@"^(\d+)\s*=\s*([A-Za-z]+)\s*(.*?)$", RegexOptions.CultureInvariant);
    private static readonly Regex TwoNumbers = new(@"^(\d+)\s+(\d+)", RegexOptions.CultureInvariant);
    private static readonly Regex LeadingNumber = new(@"^(\d+)", RegexOptions.CultureInvariant);
    private static readonly Regex TimeSig = new(@"^(\d+)\s*(\d*)", RegexOptions.CultureInvariant);
    private static readonly Regex Digits = new(@"\d+", RegexOptions.CultureInvariant);
    private static readonly Regex TrackName = new(@"^(\p{Lu}\p{Ll}+)(.+)$", RegexOptions.CultureInvariant);
    private static readonly char[] LineBreaks = { '\r', '\n' };

    /// <summary>Song details from the [Song] section, without reading the notes.</summary>
    public static ChartMetadata ReadMetadata(byte[] data) => ReadMetadata(TextDecoding.Decode(data));

    public static ChartMetadata ReadMetadata(string text)
    {
        var song = Split(text, only: "Song").FirstOrDefault(s => s.Name == "Song");
        return SongInfo(song, out _);
    }

    public static Result<ParsedChart> Parse(byte[] data, ChartOptions? options = null) =>
        Parse(TextDecoding.Decode(data), options);

    public static Result<ParsedChart> Parse(string text, ChartOptions? options = null)
    {
        options ??= new ChartOptions();
        var sections = Split(text, only: null);
        var info = SongInfo(Find(sections, "Song"), out var rawResolution);

        var resolution = DefaultResolution;
        if (rawResolution != null)
        {
            if (!int.TryParse(rawResolution, NumberStyles.None, CultureInfo.InvariantCulture, out resolution) || resolution <= 0)
            {
                return Result<ParsedChart>.Fail("invalid Resolution: " + rawResolution);
            }
        }

        var (tempos, signatures) = SyncTrack(Find(sections, "SyncTrack"));
        var timing = new TempoMap(resolution, tempos);
        var hopoThreshold = options.HopoFrequency
            ?? (options.EighthNoteHopo == true ? resolution / 2.0 : resolution * 65 / 192.0);

        var tracks = new Dictionary<Instrument, Dictionary<Difficulty, Track>>();
        foreach (var s in sections)
        {
            var m = TrackName.Match(s.Name);
            if (!m.Success
                || !Difficulties.TryGetValue(m.Groups[1].Value, out var diff)
                || !Instruments.TryGetValue(m.Groups[2].Value, out var inst))
            {
                continue;
            }

            var raw = RawTrack(s);
            Track track;
            if (inst == Instrument.Drums)
            {
                var (notes, fiveLane, pro) = DrumNotes(raw, timing, options);
                var rolls = Specials(raw, 65).Concat(Specials(raw, 66).Select(r => r with { Double = true }));
                track = new Track
                {
                    DrumNotes = notes,
                    FiveLane = fiveLane,
                    Pro = pro,
                    StarPower = NoteBuilder.Phrases(Specials(raw, 2), timing),
                    Solos = NoteBuilder.Phrases(Solos(raw), timing),
                    Fills = NoteBuilder.Phrases(Specials(raw, 64), timing),
                    Rolls = NoteBuilder.Phrases(rolls, timing),
                };
            }
            else
            {
                track = new Track
                {
                    Chords = FretNotes(raw, inst.IsSixFret(), timing, hopoThreshold, options.SustainCutoffThreshold),
                    StarPower = NoteBuilder.Phrases(Specials(raw, 2), timing),
                    Solos = NoteBuilder.Phrases(Solos(raw), timing),
                };
            }

            if (track.NoteCount > 0)
            {
                if (!tracks.TryGetValue(inst, out var diffs))
                {
                    diffs = new Dictionary<Difficulty, Track>();
                    tracks[inst] = diffs;
                }

                diffs[diff] = track;
            }
        }

        var (sectionList, lyrics, markers, other) = GlobalEvents(Find(sections, "Events"));
        Vocals? vocals = null;
        if (lyrics.Count > 0)
        {
            vocals = new Vocals
            {
                Lyrics = Timed(lyrics, timing),
                Phrases = NoteBuilder.Phrases(NoteBuilder.PhrasesFromMarkers(markers, LastTick(sections)), timing),
            };
        }

        return Result<ParsedChart>.Success(new ParsedChart
        {
            Format = "chart",
            Resolution = resolution,
            Metadata = info,
            OffsetMs = info.OffsetMs ?? 0,
            Tempos = timing.Tempos,
            TimeSignatures = timing.TimeSignatures(signatures),
            Sections = sectionList.OrderBy(e => e.Tick).Select(e => new Section(e.Tick, timing.Time(e.Tick), e.Text)).ToList(),
            Events = Timed(other, timing),
            Tracks = tracks.ToDictionary(kv => kv.Key, kv => (IReadOnlyDictionary<Difficulty, Track>)kv.Value),
            Vocals = vocals,
        });
    }

    internal static IReadOnlyList<TextEvent> Timed(IEnumerable<(long Tick, string Text)> list, TempoMap timing) =>
        list.OrderBy(e => e.Tick).Select(e => new TextEvent(e.Tick, timing.Time(e.Tick), e.Text)).ToList();

    private sealed record ChartSection(string Name, List<string> Lines);

    private readonly record struct ChartEntry(long Tick, string Kind, string Rest);

    private readonly record struct RawNote(long Tick, int N, long Length);

    private sealed class RawTrackData
    {
        public List<RawNote> Notes { get; } = new();

        public List<RawNote> Specials { get; } = new();

        public List<(long Tick, string Text)> Events { get; } = new();
    }

    private static string Unquote(string s) =>
        s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;

    /// <summary>Splits the file into sections. Lines are trimmed; blank lines and braces
    /// are dropped. With <paramref name="only"/>, stops after that section.</summary>
    private static List<ChartSection> Split(string text, string? only)
    {
        var result = new List<ChartSection>();
        ChartSection? current = null;
        foreach (var line in text.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries))
        {
            var header = Header.Match(line);
            if (header.Success)
            {
                if (only != null && current?.Name == only)
                {
                    break;
                }

                current = new ChartSection(header.Groups[1].Value, new List<string>());
                result.Add(current);
            }
            else if (current != null)
            {
                var s = line.Trim();
                if (s.Length > 0 && s != "{" && s != "}")
                {
                    current.Lines.Add(s);
                }
            }
        }

        return result;
    }

    private static ChartSection? Find(List<ChartSection> sections, string name) => sections.Find(s => s.Name == name);

    private static string? NonEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;

    private static double? Number(string? s) =>
        s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && !double.IsNaN(n) && !double.IsInfinity(n) ? n : null;

    private static ChartMetadata SongInfo(ChartSection? section, out string? resolution)
    {
        var raw = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in section?.Lines ?? new List<string>())
        {
            var m = KeyValue.Match(line);
            if (m.Success)
            {
                raw[m.Groups[1].Value.ToLowerInvariant()] = Unquote(m.Groups[2].Value);
            }
        }

        string? Get(string key) => raw.TryGetValue(key, out var v) ? v : null;
        double? Ms(string key) => Number(Get(key)) * 1000;

        resolution = Get("resolution");

        // Moonscraper writes Year as ", 2026"
        int? year = null;
        var yearDigits = Digits.Match(Get("year") ?? string.Empty);
        if (yearDigits.Success && int.TryParse(yearDigits.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var y))
        {
            year = y;
        }

        return new ChartMetadata
        {
            Name = NonEmpty(Get("name")),
            Artist = NonEmpty(Get("artist")),
            Album = NonEmpty(Get("album")),
            Genre = NonEmpty(Get("genre")),
            Year = year,
            Charter = NonEmpty(Get("charter")),
            Difficulty = Number(Get("difficulty")),
            PreviewStartMs = Ms("previewstart"),
            PreviewEndMs = Ms("previewend"),
            OffsetMs = Ms("offset"),
        };
    }

    private static IEnumerable<ChartEntry> Entries(ChartSection? section)
    {
        if (section == null)
        {
            yield break;
        }

        foreach (var line in section.Lines)
        {
            var m = Entry.Match(line);
            if (m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var tick))
            {
                yield return new ChartEntry(tick, m.Groups[2].Value, m.Groups[3].Value);
            }
        }
    }

    private static (List<(long, double)> Tempos, List<(long, int, int)> Signatures) SyncTrack(ChartSection? section)
    {
        var tempos = new List<(long, double)>();
        var signatures = new List<(long, int, int)>();
        foreach (var e in Entries(section))
        {
            if (e.Kind == "B")
            {
                var m = LeadingNumber.Match(e.Rest);
                if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0)
                {
                    tempos.Add((e.Tick, value / 1000));
                }
            }
            else if (e.Kind == "TS")
            {
                var m = TimeSig.Match(e.Rest);
                if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var num) && num > 0)
                {
                    var exp = m.Groups[2].Value.Length == 0 ? 2
                        : int.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var x) ? x : int.MaxValue;
                    if (exp <= 6)
                    {
                        signatures.Add((e.Tick, num, 1 << exp));
                    }
                }
            }
        }

        return (tempos, signatures);
    }

    private static (List<(long Tick, string Text)> Sections, List<(long Tick, string Text)> Lyrics, List<(long Tick, bool Start)> Markers, List<(long Tick, string Text)> Other)
        GlobalEvents(ChartSection? section)
    {
        var sections = new List<(long, string)>();
        var lyrics = new List<(long, string)>();
        var markers = new List<(long, bool)>();
        var other = new List<(long, string)>();
        foreach (var e in Entries(section))
        {
            if (e.Kind != "E")
            {
                continue;
            }

            var text = Unquote(e.Rest);
            if (StartsWithWord(text, "section", out var name) && name.Length > 0)
            {
                sections.Add((e.Tick, name));
            }
            else if (StartsWithWord(text, "lyric", out var lyric))
            {
                lyrics.Add((e.Tick, lyric));
            }
            else if (text == "phrase_start")
            {
                markers.Add((e.Tick, true));
            }
            else if (text == "phrase_end")
            {
                markers.Add((e.Tick, false));
            }
            else
            {
                other.Add((e.Tick, text));
            }
        }

        return (sections, lyrics, markers, other);
    }

    /// <summary>"word rest": the word, then at least one space; rest is what follows the spaces.</summary>
    private static bool StartsWithWord(string text, string word, out string rest)
    {
        rest = string.Empty;
        if (!text.StartsWith(word, StringComparison.Ordinal) || text.Length == word.Length || !char.IsWhiteSpace(text[word.Length]))
        {
            return false;
        }

        rest = text[word.Length..].TrimStart();
        return true;
    }

    private static RawTrackData RawTrack(ChartSection section)
    {
        var raw = new RawTrackData();
        foreach (var e in Entries(section))
        {
            if (e.Kind is "N" or "S")
            {
                var m = TwoNumbers.Match(e.Rest);
                if (m.Success
                    && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                    && long.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
                {
                    (e.Kind == "N" ? raw.Notes : raw.Specials).Add(new RawNote(e.Tick, n, length));
                }
            }
            else if (e.Kind == "E")
            {
                raw.Events.Add((e.Tick, Unquote(e.Rest)));
            }
        }

        return raw;
    }

    private static List<TickRange> Specials(RawTrackData raw, int n) =>
        raw.Specials.Where(s => s.N == n).Select(s => new TickRange(s.Tick, s.Length)).ToList();

    private static List<TickRange> Solos(RawTrackData raw)
    {
        var result = new List<TickRange>();
        long? start = null;
        foreach (var (tick, text) in raw.Events)
        {
            if (text == "solo")
            {
                start = tick;
            }
            else if (text == "soloend" && start is { } s)
            {
                result.Add(new TickRange(s, tick - s));
                start = null;
            }
        }

        return result;
    }

    private static IReadOnlyList<Chord> FretNotes(RawTrackData raw, bool sixFret, TempoMap timing, double hopoThreshold, double? sustainCutoff)
    {
        var lanes = sixFret ? SixFret : FiveFret;
        var laneNotes = new List<LaneNote>();
        var flip = new HashSet<long>();
        var tap = new HashSet<long>();
        foreach (var n in raw.Notes)
        {
            if (lanes.TryGetValue(n.N, out var lane))
            {
                laneNotes.Add(new LaneNote(n.Tick, lane, n.Length));
            }
            else if (n.N == Forced)
            {
                flip.Add(n.Tick);
            }
            else if (n.N == TapNote)
            {
                tap.Add(n.Tick);
            }
        }

        return NoteBuilder.BuildFret(laneNotes, new FretOptions(timing)
        {
            HopoThreshold = hopoThreshold,
            SustainCutoff = sustainCutoff,
            Flip = flip,
            Tap = tap,
        });
    }

    // Drum note numbers: 0-5 lanes, 32 double kick, 34-38 accents and 40-44 ghosts
    // (lanes 1-5), 66-68 cymbal markers (yellow, blue, 4-lane green).
    private static (IReadOnlyList<DrumNote> Notes, bool FiveLane, bool Pro) DrumNotes(RawTrackData raw, TempoMap timing, ChartOptions options)
    {
        var fiveLane = options.FiveLaneDrums ?? (raw.Notes.Any(n => n.N == 5) ? true : null);
        var pro = options.ProDrums ?? (raw.Notes.Any(n => n.N is >= 66 and <= 68) ? true : null);
        var isFiveLane = fiveLane == true;
        var isPro = pro == true && !isFiveLane;

        var flags = new Dictionary<(long, int), (bool Accent, bool Ghost, bool Cymbal)>();
        void Flag(long tick, int lane, int which)
        {
            flags.TryGetValue((tick, lane), out var f);
            flags[(tick, lane)] = which switch
            {
                0 => f with { Accent = true },
                1 => f with { Ghost = true },
                _ => f with { Cymbal = true },
            };
        }

        foreach (var n in raw.Notes)
        {
            if (n.N is >= 34 and <= 38)
            {
                Flag(n.Tick, n.N - 33, 0);
            }
            else if (n.N is >= 40 and <= 44)
            {
                Flag(n.Tick, n.N - 39, 1);
            }
            else if (n.N is >= 66 and <= 68)
            {
                Flag(n.Tick, n.N - 64, 2);
            }
        }

        var names = isFiveLane ? FiveLaneDrums : FourLaneDrums;
        var laneNotes = new List<RawDrumNote>();
        foreach (var n in raw.Notes)
        {
            var index = n.N == 32 ? 0 : n.N;
            if (index < 0 || index >= names.Length)
            {
                continue;
            }

            var lane = names[index];
            flags.TryGetValue((n.Tick, index), out var f);
            var cymbal = isFiveLane ? lane is DrumLane.Yellow or DrumLane.Orange : isPro && f.Cymbal;
            laneNotes.Add(new RawDrumNote(n.Tick, lane, cymbal, f.Accent, f.Ghost, n.N == 32));
        }

        return (NoteBuilder.BuildDrums(laneNotes, timing), isFiveLane, isPro);
    }

    private static long LastTick(List<ChartSection> sections)
    {
        long last = 0;
        foreach (var s in sections)
        {
            foreach (var e in Entries(s))
            {
                last = Math.Max(last, e.Tick);
            }
        }

        return last;
    }
}
