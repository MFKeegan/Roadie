using System.Text.RegularExpressions;

namespace Roadie.Charts;

/// <summary>Reads notes.mid (Rock Band / Clone Hero layout) into the same shape as
/// <see cref="ChartReader"/>.</summary>
public static class MidChartReader
{
    private const string EventsTrack = "events";
    private const string VocalsTrack = "vocals";

    private static readonly Dictionary<string, string> TrackKinds = new(StringComparer.Ordinal)
    {
        ["PART GUITAR"] = "guitar",
        ["T1 GEMS"] = "guitar",
        ["PART GUITAR COOP"] = "guitar_coop",
        ["PART BASS"] = "bass",
        ["PART RHYTHM"] = "rhythm",
        ["PART KEYS"] = "keys",
        ["PART DRUMS"] = "drums",
        ["PART DRUM"] = "drums",
        ["PART GUITAR GHL"] = "ghl_guitar",
        ["PART BASS GHL"] = "ghl_bass",
        ["PART RHYTHM GHL"] = "ghl_rhythm",
        ["PART GUITAR COOP GHL"] = "ghl_coop",
        ["PART VOCALS"] = VocalsTrack,
        ["EVENTS"] = EventsTrack,
    };

    private static readonly Dictionary<string, Instrument> Instruments = new(StringComparer.Ordinal)
    {
        ["guitar"] = Instrument.Guitar,
        ["guitar_coop"] = Instrument.GuitarCoop,
        ["bass"] = Instrument.Bass,
        ["rhythm"] = Instrument.Rhythm,
        ["keys"] = Instrument.Keys,
        ["drums"] = Instrument.Drums,
        ["ghl_guitar"] = Instrument.GhlGuitar,
        ["ghl_bass"] = Instrument.GhlBass,
        ["ghl_rhythm"] = Instrument.GhlRhythm,
        ["ghl_coop"] = Instrument.GhlCoop,
    };

    // Lowest note of each difficulty.
    private static readonly Dictionary<Difficulty, int> FiveFretBase = new()
    {
        [Difficulty.Easy] = 60, [Difficulty.Medium] = 72, [Difficulty.Hard] = 84, [Difficulty.Expert] = 96,
    };

    private static readonly Dictionary<Difficulty, int> SixFretBase = new()
    {
        [Difficulty.Easy] = 58, [Difficulty.Medium] = 70, [Difficulty.Hard] = 82, [Difficulty.Expert] = 94,
    };

    private static readonly Dictionary<int, Lane> FiveFret = new()
    {
        [-1] = Lane.Open, [0] = Lane.Green, [1] = Lane.Red, [2] = Lane.Yellow, [3] = Lane.Blue, [4] = Lane.Orange,
    };

    private static readonly Dictionary<int, Lane> SixFret = new()
    {
        [0] = Lane.Open, [1] = Lane.W1, [2] = Lane.W2, [3] = Lane.W3, [4] = Lane.B1, [5] = Lane.B2, [6] = Lane.B3,
    };

    private static readonly DrumLane[] FourLaneDrums = { DrumLane.Kick, DrumLane.Red, DrumLane.Yellow, DrumLane.Blue, DrumLane.Green };
    private static readonly DrumLane[] FiveLaneDrums = { DrumLane.Kick, DrumLane.Red, DrumLane.Yellow, DrumLane.Blue, DrumLane.Orange, DrumLane.Green };

    private const int Solo = 103;
    private const int TapNote = 104;
    private const int StarPower = 116;
    private const int DoubleKick = 95;
    private const int FillFirst = 120;
    private const int FillLast = 124;
    private const int Roll = 126;
    private const int DoubleRoll = 127;

    private static readonly Dictionary<int, DrumLane> Toms = new()
    {
        [110] = DrumLane.Yellow, [111] = DrumLane.Blue, [112] = DrumLane.Green,
    };

    // Phase Shift sysex: "PS\0" 0 <difficulty> <type> <on/off> 0xF7. Difficulty 0xFF is all.
    private const int SysExAll = 0xFF;
    private const int SysExOpen = 1;
    private const int SysExTap = 4;

    private static readonly Regex Bracketed = new(@"^\[(.*)\]$", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    private static readonly Regex SectionName = new(@"^(?:section[\s_]+|prc_)(.+)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private readonly record struct PairedNote(long Tick, int Note, long Length, int Velocity);

    public static Result<ParsedChart> Parse(byte[] data, ChartOptions? options = null)
    {
        options ??= new ChartOptions();
        var parsed = MidiFile.Parse(data);
        if (!parsed.Ok)
        {
            return Result<ParsedChart>.Fail(parsed.Error!);
        }

        var file = parsed.Unwrap();
        if (file.Tracks.Count == 0)
        {
            return Result<ParsedChart>.Fail("MIDI file has no tracks");
        }

        var resolution = file.Division;

        // Tempo and time signatures come from the first track.
        var tempos = new List<(long, double)>();
        var signatures = new List<(long, int, int)>();
        foreach (var e in file.Tracks[0].Events)
        {
            if (e.Kind != MidiEventKind.Meta)
            {
                continue;
            }

            if (e.Meta == MidiFile.MetaTempo && e.Data.Length == 3)
            {
                var us = (e.Data[0] << 16) | (e.Data[1] << 8) | e.Data[2];
                if (us > 0)
                {
                    tempos.Add((e.Tick, 60000000.0 / us));
                }
            }
            else if (e.Meta == MidiFile.MetaTimeSignature && e.Data.Length >= 2)
            {
                int num = e.Data[0], exp = e.Data[1];
                if (num > 0 && exp <= 6)
                {
                    signatures.Add((e.Tick, num, 1 << exp));
                }
            }
        }

        var timing = new TempoMap(resolution, tempos);
        var tracks = new Dictionary<Instrument, IReadOnlyDictionary<Difficulty, Track>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Vocals? vocals = null;
        var sections = new List<(long Tick, string Name)>();
        var other = new List<(long Tick, string Text)>();
        foreach (var track in file.Tracks)
        {
            var name = (track.Name ?? string.Empty).Trim().ToUpperInvariant();
            if (!TrackKinds.TryGetValue(name, out var kind) || !seen.Add(kind))
            {
                continue;
            }

            if (kind == EventsTrack)
            {
                (sections, other) = GlobalEvents(track);
            }
            else if (kind == VocalsTrack)
            {
                vocals = ReadVocals(track, timing);
            }
            else
            {
                var inst = Instruments[kind];
                var diffs = ReadInstrument(track, inst, timing, options, resolution);
                if (diffs.Count > 0)
                {
                    tracks[inst] = diffs;
                }
            }
        }

        return Result<ParsedChart>.Success(new ParsedChart
        {
            Format = "mid",
            Resolution = resolution,
            OffsetMs = 0,
            Tempos = timing.Tempos,
            TimeSignatures = timing.TimeSignatures(signatures),
            Sections = sections.OrderBy(s => s.Tick).Select(s => new Section(s.Tick, timing.Time(s.Tick), s.Name)).ToList(),
            Events = ChartReader.Timed(other, timing),
            Tracks = tracks,
            Vocals = vocals,
        });
    }

    /// <summary>Note-ons paired with the next note-off of the same number. A note never
    /// turned off gets length 0. Sorted by tick, then note.</summary>
    private static List<PairedNote> Paired(MidiTrack track)
    {
        var open = new Dictionary<int, Queue<MidiEvent>>();
        var result = new List<PairedNote>();
        foreach (var e in track.Events)
        {
            if (e.Kind != MidiEventKind.Note)
            {
                continue;
            }

            if (e.On)
            {
                if (!open.TryGetValue(e.Note, out var queue))
                {
                    queue = new Queue<MidiEvent>();
                    open[e.Note] = queue;
                }

                queue.Enqueue(e);
            }
            else if (open.TryGetValue(e.Note, out var queue) && queue.Count > 0)
            {
                var on = queue.Dequeue();
                result.Add(new PairedNote(on.Tick, e.Note, e.Tick - on.Tick, on.Velocity));
            }
        }

        foreach (var (note, queue) in open)
        {
            foreach (var on in queue)
            {
                result.Add(new PairedNote(on.Tick, note, 0, on.Velocity));
            }
        }

        return result.OrderBy(n => n.Tick).ThenBy(n => n.Note).ToList();
    }

    /// <summary>Text, lyric and other text-like meta events (not the track name).</summary>
    private static List<(long Tick, string Text)> Texts(MidiTrack track) =>
        track.Events
            .Where(e => e.Kind == MidiEventKind.Meta && e.Meta is >= 0x01 and <= 0x07 && e.Meta != MidiFile.MetaTrackName)
            .Select(e => (e.Tick, MidiFile.DecodeText(e.Data)))
            .ToList();

    private static bool HasText(List<(long Tick, string Text)> texts, string wanted) =>
        texts.Any(t => t.Text == wanted || t.Text == "[" + wanted + "]");

    /// <summary>Phase Shift sysex ranges by (difficulty byte, type).</summary>
    private static Dictionary<(int Diff, int Type), List<TickRange>> SysExRanges(MidiTrack track)
    {
        var result = new Dictionary<(int, int), List<TickRange>>();
        var starts = new Dictionary<(int, int), long>();
        foreach (var e in track.Events)
        {
            var d = e.Data;
            if (e.Kind != MidiEventKind.SysEx || d.Length < 7 || d[0] != 'P' || d[1] != 'S' || d[2] != 0 || d[3] != 0)
            {
                continue;
            }

            int diff = d[4], type = d[5], on = d[6];
            if (diff > 3 && diff != SysExAll)
            {
                continue;
            }

            var key = (diff, type);
            if (on != 0)
            {
                starts.TryAdd(key, e.Tick);
            }
            else if (starts.Remove(key, out var start))
            {
                if (!result.TryGetValue(key, out var list))
                {
                    list = new List<TickRange>();
                    result[key] = list;
                }

                list.Add(new TickRange(start, e.Tick - start));
            }
        }

        return result;
    }

    private static IEnumerable<TickRange> SysExFor(Dictionary<(int, int), List<TickRange>> ranges, Difficulty diff, int type)
    {
        foreach (var d in new[] { (int)diff, SysExAll })
        {
            if (ranges.TryGetValue((d, type), out var list))
            {
                foreach (var r in list)
                {
                    yield return r;
                }
            }
        }
    }

    /// <summary>One phrase per tick for notes matching <paramref name="wanted"/>.</summary>
    private static List<TickRange> PhrasesOf(List<PairedNote> paired, Func<int, bool> wanted)
    {
        var result = new List<TickRange>();
        var seen = new HashSet<long>();
        foreach (var n in paired)
        {
            if (wanted(n.Note) && seen.Add(n.Tick))
            {
                result.Add(new TickRange(n.Tick, n.Length, n.Note == DoubleRoll));
            }
        }

        return result;
    }

    private sealed class Context
    {
        public Context(List<PairedNote> paired, TempoMap timing) => (Paired, Timing) = (paired, timing);

        public List<PairedNote> Paired { get; }

        public TempoMap Timing { get; }

        public Dictionary<(int Diff, int Type), List<TickRange>> SysEx { get; init; } = new();

        public double HopoThreshold { get; init; }

        public double SustainCutoff { get; init; }

        public bool EnhancedOpens { get; init; }

        public bool Dynamics { get; init; }

        public List<TickRange> Taps { get; init; } = new();

        public bool FiveLane { get; set; }

        public bool Pro { get; set; }

        public Dictionary<DrumLane, List<TickRange>> Toms { get; } = new();
    }

    private static Dictionary<Difficulty, Track> ReadInstrument(MidiTrack track, Instrument inst, TempoMap timing, ChartOptions options, int resolution)
    {
        var paired = Paired(track);
        var texts = Texts(track);
        var ctx = new Context(paired, timing)
        {
            SysEx = SysExRanges(track),
            HopoThreshold = options.HopoFrequency ?? (options.EighthNoteHopo == true ? resolution / 2.0 : resolution * 170 / 480.0),
            SustainCutoff = options.SustainCutoffThreshold ?? resolution / 3.0,
            EnhancedOpens = HasText(texts, "ENHANCED_OPENS"),
            Dynamics = HasText(texts, "ENABLE_CHART_DYNAMICS"),
            Taps = PhrasesOf(paired, n => n == TapNote),
        };

        var starPower = NoteBuilder.Phrases(PhrasesOf(paired, n => n == StarPower), timing);
        var solos = NoteBuilder.Phrases(PhrasesOf(paired, n => n == Solo), timing);
        IReadOnlyList<Phrase> fills = Array.Empty<Phrase>(), rolls = Array.Empty<Phrase>();

        if (inst == Instrument.Drums)
        {
            ctx.FiveLane = options.FiveLaneDrums ?? paired.Any(n => FiveFretBase.Values.Any(b => n.Note == b + 5));

            // .mid drum charts are pro unless song.ini says pro_drums = False
            ctx.Pro = options.ProDrums != false && !ctx.FiveLane;
            foreach (var (note, lane) in Toms)
            {
                ctx.Toms[lane] = PhrasesOf(paired, n => n == note);
            }

            fills = NoteBuilder.Phrases(PhrasesOf(paired, n => n is >= FillFirst and <= FillLast), timing);
            rolls = NoteBuilder.Phrases(PhrasesOf(paired, n => n is Roll or DoubleRoll), timing);
        }

        var result = new Dictionary<Difficulty, Track>();
        foreach (var diff in NoteBuilder.Difficulties)
        {
            Track t;
            if (inst == Instrument.Drums)
            {
                t = new Track
                {
                    DrumNotes = DrumDifficulty(ctx, diff),
                    FiveLane = ctx.FiveLane,
                    Pro = ctx.Pro,
                    StarPower = starPower,
                    Solos = solos,
                    Fills = fills,
                    Rolls = rolls,
                };
            }
            else
            {
                t = new Track { Chords = FretDifficulty(ctx, diff, inst.IsSixFret()), StarPower = starPower, Solos = solos };
            }

            if (t.NoteCount > 0)
            {
                result[diff] = t;
            }
        }

        return result;
    }

    private static IReadOnlyList<Chord> FretDifficulty(Context ctx, Difficulty diff, bool sixFret)
    {
        var baseNote = (sixFret ? SixFretBase : FiveFretBase)[diff];
        var lanes = sixFret ? SixFret : FiveFret;
        int forceHopo = sixFret ? 7 : 5, forceStrum = sixFret ? 8 : 6;
        var laneNotes = new List<LaneNote>();
        var hopoRanges = new List<TickRange>();
        var strumRanges = new List<TickRange>();
        foreach (var n in ctx.Paired)
        {
            var offset = n.Note - baseNote;
            if (lanes.TryGetValue(offset, out var lane) && (lane != Lane.Open || sixFret || ctx.EnhancedOpens))
            {
                laneNotes.Add(new LaneNote(n.Tick, lane, n.Length));
            }
            else if (offset == forceHopo)
            {
                hopoRanges.Add(new TickRange(n.Tick, n.Length));
            }
            else if (offset == forceStrum)
            {
                strumRanges.Add(new TickRange(n.Tick, n.Length));
            }
        }

        var ticks = NoteBuilder.Ticks(laneNotes.Select(n => n.Tick));
        var force = new Dictionary<long, bool>();
        var tap = new HashSet<long>();
        var open = new HashSet<long>();
        NoteBuilder.Mark(ticks, hopoRanges, t => force[t] = true);
        NoteBuilder.Mark(ticks, strumRanges, t => force[t] = false);
        NoteBuilder.Mark(ticks, ctx.Taps, t => tap.Add(t));
        NoteBuilder.Mark(ticks, SysExFor(ctx.SysEx, diff, SysExTap), t => tap.Add(t));
        NoteBuilder.Mark(ticks, SysExFor(ctx.SysEx, diff, SysExOpen), t => open.Add(t));

        return NoteBuilder.BuildFret(laneNotes, new FretOptions(ctx.Timing)
        {
            HopoThreshold = ctx.HopoThreshold,
            SustainCutoff = ctx.SustainCutoff,
            Force = force,
            Tap = tap,
            OpenTicks = open,
        });
    }

    private static IReadOnlyList<DrumNote> DrumDifficulty(Context ctx, Difficulty diff)
    {
        var baseNote = FiveFretBase[diff];
        var names = ctx.FiveLane ? FiveLaneDrums : FourLaneDrums;
        var notes = new List<(long Tick, DrumLane Lane, bool Double, bool Accent, bool Ghost)>();
        foreach (var n in ctx.Paired)
        {
            var index = n.Note - baseNote;
            var isDouble = diff == Difficulty.Expert && n.Note == DoubleKick;
            if (isDouble)
            {
                index = 0;
            }

            if (index < 0 || index >= names.Length)
            {
                continue;
            }

            var lane = names[index];
            var dynamic = ctx.Dynamics && lane != DrumLane.Kick;
            notes.Add((n.Tick, lane, isDouble, dynamic && n.Velocity == 127, dynamic && n.Velocity == 1));
        }

        // Pro drums: yellow, blue and green are cymbals unless a tom marker covers them.
        var toms = new HashSet<(DrumLane, long)>();
        foreach (var group in notes.GroupBy(n => n.Lane))
        {
            if (ctx.Toms.TryGetValue(group.Key, out var ranges))
            {
                NoteBuilder.Mark(NoteBuilder.Ticks(group.Select(n => n.Tick)), ranges, t => toms.Add((group.Key, t)));
            }
        }

        var raw = notes.Select(n =>
        {
            var cymbal = ctx.FiveLane
                ? n.Lane is DrumLane.Yellow or DrumLane.Orange
                : ctx.Pro && n.Lane is DrumLane.Yellow or DrumLane.Blue or DrumLane.Green && !toms.Contains((n.Lane, n.Tick));
            return new RawDrumNote(n.Tick, n.Lane, cymbal, n.Accent, n.Ghost, n.Double);
        });
        return NoteBuilder.BuildDrums(raw, ctx.Timing);
    }

    private static Vocals? ReadVocals(MidiTrack track, TempoMap timing)
    {
        var paired = Paired(track);
        var lyrics = new List<(long Tick, string Text)>();
        var byTick = new Dictionary<long, string>();
        foreach (var (tick, text) in Texts(track))
        {
            if (!Bracketed.IsMatch(text))
            {
                lyrics.Add((tick, text));
                byTick.TryAdd(tick, text);
            }
        }

        var sung = paired
            .Where(n => n.Note is >= 36 and <= 84)
            .Select(n => new VocalNote(n.Tick, Math.Max(n.Length, 0), timing.Time(n.Tick), timing.Time(n.Tick + Math.Max(n.Length, 0)), n.Note,
                byTick.TryGetValue(n.Tick, out var lyric) ? lyric : null))
            .OrderBy(n => n.Tick)
            .ToList();
        if (sung.Count == 0 && lyrics.Count == 0)
        {
            return null;
        }

        return new Vocals
        {
            Notes = sung,
            Lyrics = ChartReader.Timed(lyrics, timing),
            Phrases = NoteBuilder.Phrases(PhrasesOf(paired, n => n is 105 or 106), timing),
        };
    }

    private static (List<(long Tick, string Name)> Sections, List<(long Tick, string Text)> Other) GlobalEvents(MidiTrack track)
    {
        var sections = new List<(long, string)>();
        var other = new List<(long, string)>();
        foreach (var (tick, raw) in Texts(track))
        {
            var bracketed = Bracketed.Match(raw);
            var text = bracketed.Success ? bracketed.Groups[1].Value : raw;
            var name = SectionName.Match(text);
            if (name.Success)
            {
                sections.Add((tick, name.Groups[1].Value));
            }
            else
            {
                other.Add((tick, text));
            }
        }

        return (sections, other);
    }
}
