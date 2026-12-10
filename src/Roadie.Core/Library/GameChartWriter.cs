using System.Text;
using Roadie.Charts;

namespace Roadie.Library;

/// <summary>Writes a parsed chart in the form the game loads: a header, then ten blocks
/// (sync, beats, sections, venue, lead guitar, rhythm guitar, drums, vocals and two gamepad
/// parts), where an empty block means the song doesn't have it. Times are microseconds, each
/// stored as the distance from the one before. The game works out ticks from the times and
/// the sync block.</summary>
public sealed class GameChartWriter
{
    public const int FileMagic = 0x74635453; // "STct"
    public const int BlockMagic = 0x6B745453; // "STtk"
    public const int Version = 0x18E6AED;

    /// <summary>Silence kept after the last note when the chart doesn't mark its end.</summary>
    private const long EndPadding = 3_000_000;

    private static readonly Difficulty[] Difficulties = { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert };

    private readonly ParsedChart _chart;
    private readonly long _offset;

    private GameChartWriter(ParsedChart chart)
    {
        _chart = chart;
        _offset = (long)Math.Round(chart.OffsetMs * 1000);
    }

    /// <param name="chart">The song's chart. Its offset is applied: a positive one moves the
    /// notes later.</param>
    /// <param name="rhythmStem">The audio stem the rhythm guitar part is heard on.</param>
    public static byte[] Write(ParsedChart chart, GameStem rhythmStem = GameStem.Bass) => new GameChartWriter(chart).Build(rhythmStem);

    private byte[] Build(GameStem rhythmStem)
    {
        var output = new Block();
        output.Int32(FileMagic);
        output.Int32(Version);
        output.Int32(_chart.Resolution);
        output.Int64(EndTime());

        output.Add(Sync());
        output.Add(Beats());
        output.Add(Sections());
        output.Add(null); // venue: the game picks its own cameras and lights
        output.Add(Fret(GameParts.Lead(_chart), GameStem.Guitar));
        output.Add(Fret(GameParts.Rhythm(_chart), rhythmStem));
        output.Add(Drums());
        output.Add(null); // vocals
        output.Add(null); // four lane gamepad
        output.Add(null); // five lane gamepad
        return output.ToArray();
    }

    private long Time(double seconds) => (long)Math.Round(seconds * 1_000_000) + _offset;

    private long EndTime()
    {
        var last = Math.Max(0, Time(GameParts.LastNoteEnd(_chart)));
        var end = _chart.Events.LastOrDefault(e => e.Text.Trim('[', ']', ' ') == "end");
        return end != null && Time(end.Time) > last ? Time(end.Time) : last + EndPadding;
    }

    private Block Sync()
    {
        var (tempos, firstTick, shift) = ShiftedTempos();
        var b = new Block();
        b.Int32(tempos.Count);
        long tick = 0;
        foreach (var t in tempos)
        {
            b.VarInt(t.Tick - tick);
            b.Int32(t.MicrosPerBeat);
            tick = t.Tick;
        }

        var signatures = new List<(long Tick, int Numerator, int Exponent)> { (0, 4, 2) };
        foreach (var ts in _chart.TimeSignatures)
        {
            var at = Math.Max(0, ts.Tick <= firstTick ? 0 : ts.Tick - firstTick + shift);
            var entry = (at, Math.Clamp(ts.Numerator, 1, 255), Exponent(ts.Denominator));
            if (signatures[^1].Tick == at)
            {
                signatures[^1] = entry;
            }
            else
            {
                signatures.Add(entry);
            }
        }

        b.Int32(signatures.Count);
        tick = 0;
        foreach (var (at, numerator, exponent) in signatures)
        {
            b.VarInt(at - tick);
            b.Byte((byte)numerator);
            b.Byte((byte)exponent);
            tick = at;
        }

        return b;
    }

    /// <summary>The tempo map moved by the chart's offset, so that ticks and times still
    /// agree. Moving later adds beats in front that last exactly the offset; moving earlier
    /// cuts the start off. <c>FirstTick</c> is the chart tick the result starts from, and
    /// <c>Shift</c> how many ticks were added before it.</summary>
    private (List<(long Tick, int MicrosPerBeat)> Tempos, long FirstTick, long Shift) ShiftedTempos()
    {
        var source = _chart.Tempos;
        var result = new List<(long Tick, int MicrosPerBeat)>();
        long first = 0;
        long shift = 0;
        if (_offset > 0)
        {
            var beats = Math.Max(1, (long)Math.Round((double)_offset / Micros(source.Count > 0 ? source[0].Bpm : TempoMap.DefaultBpm)));
            result.Add((0, (int)Math.Clamp(_offset / beats, 1, int.MaxValue)));
            shift = beats * _chart.Resolution;
        }
        else if (_offset < 0)
        {
            var start = -_offset / 1_000_000.0;
            var at = source.LastOrDefault(t => t.Time <= start);
            var (tick, time, bpm) = at != null ? (at.Tick, at.Time, at.Bpm) : (0, 0, TempoMap.DefaultBpm);
            first = tick + (long)Math.Round((start - time) * bpm / 60 * _chart.Resolution);
            result.Add((0, Micros(bpm)));
        }

        foreach (var t in source)
        {
            if (t.Tick < first)
            {
                continue;
            }

            var at = t.Tick - first + shift;
            if (result.Count > 0 && result[^1].Tick == at)
            {
                result.RemoveAt(result.Count - 1);
            }

            result.Add((at, Micros(t.Bpm)));
        }

        if (result.Count == 0)
        {
            result.Add((0, Micros(TempoMap.DefaultBpm)));
        }

        return (result, first, shift);
    }

    private static int Micros(double bpm) => (int)Math.Clamp(Math.Round(60_000_000 / bpm), 1, int.MaxValue);

    private static int Exponent(int denominator)
    {
        var e = 0;
        while (e < 6 && 1 << e < denominator)
        {
            e++;
        }

        return e;
    }

    private Block Beats()
    {
        const byte measure = 0, strong = 1;
        var map = new TempoMap(_chart.Resolution, _chart.Tempos.Select(t => (t.Tick, t.Bpm)));
        var end = EndTime();
        var signatures = _chart.TimeSignatures.Where(t => t.Tick >= 0).ToList();
        var beats = new List<(long Time, byte Type)>();
        double tick = 0;
        int numerator = 4, beat = 0, next = 0;
        var step = (double)_chart.Resolution;
        while (true)
        {
            // A new time signature starts a new measure.
            while (next < signatures.Count && signatures[next].Tick <= tick)
            {
                var ts = signatures[next++];
                tick = ts.Tick;
                numerator = Math.Max(1, ts.Numerator);
                step = Math.Max(1, _chart.Resolution * 4.0 / Math.Max(1, ts.Denominator));
                beat = 0;
            }

            var time = Time(map.Time((long)Math.Round(tick)));
            if (time > end)
            {
                break;
            }

            if (time >= 0 && (beats.Count == 0 || time > beats[^1].Time))
            {
                beats.Add((time, beat % numerator == 0 ? measure : strong));
            }

            beat++;
            tick += step;
        }

        var b = new Block();
        b.Int32(beats.Count);
        long last = 0;
        foreach (var (time, type) in beats)
        {
            b.VarInt(time - last);
            b.Byte(type);
            last = time;
        }

        return b;
    }

    private Block Sections()
    {
        var b = new Block();
        var sections = _chart.Sections.Select(s => (Time: Math.Max(0, Time(s.Time)), s.Name)).OrderBy(s => s.Time).ToList();
        CutAtGap(sections, s => s.Time, s => s.Time);
        b.Int32(sections.Count);
        long last = 0;
        foreach (var (time, name) in sections)
        {
            b.VarInt(time - last);
            b.String(name);
            last = time;
        }

        return b;
    }

    private Block? Fret(Instrument? instrument, GameStem stem)
    {
        if (instrument is not { } i)
        {
            return null;
        }

        var tracks = _chart.Tracks[i];
        var b = new Block();
        Phrases(b, Widest(tracks, t => t.StarPower));
        Phrases(b, Widest(tracks, t => t.Solos));
        b.Int32(0); // face-off, player 1
        b.Int32(0); // face-off, player 2
        b.Int32(0); // fret hand positions

        // The stem that goes quiet when the player misses, from the start of the song.
        b.Int32(1);
        b.VarInt(0);
        b.Byte((byte)stem);

        foreach (var d in Difficulties)
        {
            FretNotes(b, tracks.TryGetValue(d, out var t) ? t.Chords : Array.Empty<Chord>());
        }

        return b;
    }

    /// <summary>Notes are one entry per sustain length: the game joins entries at the same
    /// time into one chord.</summary>
    private void FretNotes(Block b, IReadOnlyList<Chord> chords)
    {
        var notes = new List<(long Time, byte Frets, long Length)>();
        foreach (var chord in chords)
        {
            var time = Time(chord.Time);
            if (time < 0 || (notes.Count > 0 && notes[^1].Time >= time))
            {
                continue;
            }

            var style = chord.Type switch { NoteType.Hopo => 1, NoteType.Tap => 2, _ => 0 };
            var length = Time(chord.EndTime) - time;
            foreach (var group in chord.Lanes.Where(l => l <= Lane.Orange).GroupBy(l => chord.Lengths.TryGetValue(l, out var n) ? n : 0).OrderBy(g => g.Key))
            {
                var lanes = group.Aggregate(0, (mask, lane) => mask | 1 << (int)lane);
                var sustain = group.Key <= 0 || chord.Length <= 0 ? 0
                    : group.Key == chord.Length ? length
                    : (long)Math.Round(length * ((double)group.Key / chord.Length));
                notes.Add((time, (byte)(lanes | style << 6), Math.Max(0, sustain)));
            }
        }

        CutAtGap(notes, n => n.Time, n => n.Time);
        b.Int32(notes.Count);
        long last = 0;
        foreach (var (time, frets, length) in notes)
        {
            b.VarInt(time - last);
            b.Byte(frets);
            b.VarInt(length);
            last = time;
        }
    }

    private Block? Drums()
    {
        if (GameParts.Drums(_chart) is not { } i)
        {
            return null;
        }

        var tracks = _chart.Tracks[i];
        var b = new Block();
        Phrases(b, Widest(tracks, t => t.StarPower));
        Phrases(b, Widest(tracks, t => t.Solos));
        Phrases(b, Widest(tracks, t => t.Rolls).Where(p => !p.Double));
        Phrases(b, Widest(tracks, t => t.Rolls).Where(p => p.Double));
        Phrases(b, Widest(tracks, t => t.Fills));
        b.Int32(0); // disco flips
        b.Int32(0); // face-off, player 1
        b.Int32(0); // face-off, player 2
        b.Int32(0); // drummer body, leg and hi-hat animations
        b.Int32(0);
        b.Int32(0);

        var doubleKicks = new List<long>();
        foreach (var d in Difficulties)
        {
            var hits = new List<(long Time, byte Lanes, byte Dynamics)>();
            if (tracks.TryGetValue(d, out var track))
            {
                foreach (var group in track.DrumNotes.GroupBy(n => n.Tick).OrderBy(g => g.Key))
                {
                    var time = Time(group.First().Time);
                    if (time < 0 || (hits.Count > 0 && hits[^1].Time >= time))
                    {
                        continue;
                    }

                    var (lanes, dynamics) = DrumHit(group.ToList(), track.FiveLane);
                    hits.Add((time, lanes, dynamics));
                    var kicks = group.Where(n => n.Lane == DrumLane.Kick).ToList();
                    if (d == Difficulty.Expert && kicks.Count > 0 && kicks.All(n => n.DoubleKick))
                    {
                        doubleKicks.Add(time);
                    }
                }
            }

            CutAtGap(hits, h => h.Time, h => h.Time);
            b.Int32(hits.Count);
            long last = 0;
            foreach (var (time, lanes, dynamics) in hits)
            {
                b.VarInt(time - last);
                b.Byte(lanes);
                b.Byte(dynamics);
                last = time;
            }
        }

        // Expert kicks only played with a double pedal.
        CutAtGap(doubleKicks, t => t, t => t);
        b.Int32(doubleKicks.Count);
        long previous = 0;
        foreach (var time in doubleKicks)
        {
            b.VarInt(time - previous);
            b.Byte(1);
            previous = time;
        }

        return b;
    }

    /// <summary>The game has kick, snare, three pads and three cymbals. Five lane charts are
    /// moved onto them: orange becomes the green cymbal, or the blue one when green is hit
    /// too.</summary>
    private static (byte Lanes, byte Dynamics) DrumHit(IReadOnlyList<DrumNote> notes, bool fiveLane)
    {
        int lanes = 0, dynamics = 0;
        var green = notes.Any(n => n.Lane == DrumLane.Green);
        foreach (var n in notes)
        {
            if (n.Lane == DrumLane.Kick)
            {
                lanes |= 1;
                continue;
            }

            // 0 snare, 1 yellow, 2 blue, 3 green
            var (color, cymbal) = n.Lane switch
            {
                DrumLane.Red => (0, false),
                DrumLane.Yellow => (1, n.Cymbal || fiveLane),
                DrumLane.Blue => (2, n.Cymbal),
                DrumLane.Orange => (green ? 2 : 3, true),
                _ => (3, n.Cymbal),
            };
            lanes |= 1 << (cymbal ? color + 4 : color + 1);
            dynamics |= n.Accent ? 1 << color : n.Ghost ? 16 << color : 0;
        }

        return ((byte)lanes, (byte)dynamics);
    }

    /// <summary>The game keeps one set of phrases per instrument. The hardest difficulty's
    /// is used.</summary>
    private static IReadOnlyList<Phrase> Widest(IReadOnlyDictionary<Difficulty, Track> tracks, Func<Track, IReadOnlyList<Phrase>> phrases) =>
        tracks.OrderByDescending(t => t.Key).Select(t => phrases(t.Value)).FirstOrDefault(p => p.Count > 0) ?? Array.Empty<Phrase>();

    /// <summary>Phrases are stored as a start and a length, each from the one before, so they
    /// can't overlap.</summary>
    private void Phrases(Block b, IEnumerable<Phrase> phrases)
    {
        var list = new List<(long Start, long End)>();
        foreach (var p in phrases.OrderBy(p => p.Tick))
        {
            var start = Math.Max(Time(p.Time), list.Count > 0 ? list[^1].End : 0);
            var end = Time(p.EndTime);
            if (end > start)
            {
                list.Add((start, end));
            }
        }

        CutAtGap(list, p => p.Start, p => p.End);
        b.Int32(list.Count);
        long last = 0;
        foreach (var (start, end) in list)
        {
            b.VarInt(start - last);
            b.VarInt(end - start);
            last = end;
        }
    }

    /// <summary>The distance to the next entry has to fit in 31 bits, about 35 minutes. Some
    /// whole-album charts have, say, their first solo after that. What comes after such a gap
    /// is left out.</summary>
    private static void CutAtGap<T>(List<T> items, Func<T, long> start, Func<T, long> end)
    {
        long last = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (start(items[i]) - last > int.MaxValue)
            {
                items.RemoveRange(i, items.Count - i);
                return;
            }

            last = end(items[i]);
        }
    }

    private sealed class Block
    {
        private readonly List<byte> _data = new();

        public void Byte(byte v) => _data.Add(v);

        public void Int32(int v) => _data.AddRange(LittleEndian(BitConverter.GetBytes(v)));

        public void Int64(long v) => _data.AddRange(LittleEndian(BitConverter.GetBytes(v)));

        /// <summary>Seven bits a byte, lowest first; the top bit says another follows.</summary>
        public void VarInt(long v)
        {
            var rest = (uint)checked((int)v);
            while (rest >= 0x80)
            {
                _data.Add((byte)(rest | 0x80));
                rest >>= 7;
            }

            _data.Add((byte)rest);
        }

        /// <summary>UTF-8, after its length in bytes.</summary>
        public void String(string v)
        {
            var bytes = Encoding.UTF8.GetBytes(v);
            VarInt(bytes.Length);
            _data.AddRange(bytes);
        }

        public void Add(Block? block)
        {
            Int32(BlockMagic);
            Int32(block?._data.Count ?? 0);
            if (block != null)
            {
                _data.AddRange(block._data);
            }
        }

        public byte[] ToArray() => _data.ToArray();

        private static byte[] LittleEndian(byte[] bytes)
        {
            if (!BitConverter.IsLittleEndian)
            {
                Array.Reverse(bytes);
            }

            return bytes;
        }
    }
}
