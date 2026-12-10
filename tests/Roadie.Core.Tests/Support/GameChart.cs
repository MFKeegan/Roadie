using System.Text;
using Roadie.Library;

namespace Roadie.Tests.Support;

/// <summary>Reads what <see cref="GameChartWriter"/> writes, the way the game does.</summary>
internal sealed class GameChart
{
    public sealed record FretNote(long Time, int Lanes, int Style, long Sustain);

    public sealed record DrumHit(long Time, int Lanes, int Dynamics);

    public sealed record FretPart(List<(long Start, long End)> Powers, List<(long Start, long End)> Solos, List<(long Time, int Stem)> Stems, List<FretNote>[] Notes);

    public sealed record DrumPart(
        List<(long Start, long End)> Powers,
        List<(long Start, long End)> SingleLanes,
        List<(long Start, long End)> DoubleLanes,
        List<(long Start, long End)> Activations,
        List<DrumHit>[] Hits,
        List<long> DoubleKicks);

    public int Resolution { get; private init; }

    public long End { get; private init; }

    public List<(long Tick, int Micros)> Tempos { get; } = new();

    public List<(long Tick, int Numerator, int Exponent)> Signatures { get; } = new();

    public List<(long Time, int Type)> Beats { get; private set; } = new();

    public List<(long Time, string Name)> Sections { get; } = new();

    public FretPart? Lead { get; private set; }

    public FretPart? Rhythm { get; private set; }

    public DrumPart? Drums { get; private set; }

    public static GameChart Read(byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        Assert.Equal(GameChartWriter.FileMagic, r.ReadInt32());
        Assert.Equal(GameChartWriter.Version, r.ReadInt32());
        var chart = new GameChart { Resolution = r.ReadInt32(), End = r.ReadInt64() };
        var blocks = new List<byte[]>();
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(GameChartWriter.BlockMagic, r.ReadInt32());
            var length = r.ReadInt32();
            blocks.Add(r.ReadBytes(length));
            Assert.Equal(length, blocks[i].Length);
        }

        Assert.Equal(data.Length, r.BaseStream.Position);
        Block(blocks[0], chart.ReadSync);
        Block(blocks[1], b => chart.Beats = Timed(b, x => (int)x.ReadByte()));
        Block(blocks[2], b => chart.Sections.AddRange(Timed(b, x => x.ReadString())));
        Block(blocks[4], b => chart.Lead = Fret(b));
        Block(blocks[5], b => chart.Rhythm = Fret(b));
        Block(blocks[6], b => chart.Drums = DrumTrack(b));
        Assert.All(new[] { 3, 7, 8, 9 }, i => Assert.Empty(blocks[i]));
        return chart;
    }

    /// <summary>The time of a tick, from the tempos alone.</summary>
    public double TimeOf(long tick)
    {
        double time = 0;
        for (var i = 0; i < Tempos.Count && Tempos[i].Tick < tick; i++)
        {
            var end = i + 1 < Tempos.Count ? Math.Min(tick, Tempos[i + 1].Tick) : tick;
            time += (double)(end - Tempos[i].Tick) / Resolution * Tempos[i].Micros;
        }

        return time;
    }

    private static void Block(byte[] data, Action<BinaryReader> read)
    {
        if (data.Length == 0)
        {
            return;
        }

        using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        read(r);
        Assert.Equal(data.Length, r.BaseStream.Position);
    }

    private void ReadSync(BinaryReader r)
    {
        long tick = 0;
        for (var n = r.ReadInt32(); n > 0; n--)
        {
            Tempos.Add((tick += r.Read7BitEncodedInt(), r.ReadInt32()));
        }

        tick = 0;
        for (var n = r.ReadInt32(); n > 0; n--)
        {
            Signatures.Add((tick += r.Read7BitEncodedInt(), r.ReadByte(), r.ReadByte()));
        }
    }

    private static List<(long Time, T Value)> Timed<T>(BinaryReader r, Func<BinaryReader, T> value)
    {
        var list = new List<(long, T)>();
        long time = 0;
        for (var n = r.ReadInt32(); n > 0; n--)
        {
            time += r.Read7BitEncodedInt();
            list.Add((time, value(r)));
        }

        return list;
    }

    private static List<(long Start, long End)> Phrases(BinaryReader r)
    {
        var list = new List<(long, long)>();
        long last = 0;
        for (var n = r.ReadInt32(); n > 0; n--)
        {
            var start = last + r.Read7BitEncodedInt();
            last = start + r.Read7BitEncodedInt();
            list.Add((start, last));
        }

        return list;
    }

    private static FretPart Fret(BinaryReader r)
    {
        var powers = Phrases(r);
        var solos = Phrases(r);
        Phrases(r);
        Phrases(r);
        Timed(r, x => x.ReadByte());
        var stems = Timed(r, x => (int)x.ReadByte());
        var notes = new List<FretNote>[4];
        for (var d = 0; d < 4; d++)
        {
            notes[d] = Timed(r, x => (Frets: x.ReadByte(), Sustain: x.Read7BitEncodedInt()))
                .Select(n => new FretNote(n.Time, n.Value.Frets & 63, n.Value.Frets >> 6, n.Value.Sustain)).ToList();
        }

        return new FretPart(powers, solos, stems, notes);
    }

    private static DrumPart DrumTrack(BinaryReader r)
    {
        var phrases = Enumerable.Range(0, 8).Select(_ => Phrases(r)).ToList();
        Timed(r, x => (x.ReadByte(), x.ReadSingle()));
        Timed(r, x => x.ReadByte());
        Timed(r, x => x.ReadByte());
        var hits = new List<DrumHit>[4];
        for (var d = 0; d < 4; d++)
        {
            hits[d] = Timed(r, x => (Lanes: x.ReadByte(), Dynamics: x.ReadByte()))
                .Select(n => new DrumHit(n.Time, n.Value.Lanes, n.Value.Dynamics)).ToList();
        }

        var doubles = Timed(r, x => x.ReadByte()).Select(x => x.Time).ToList();
        return new DrumPart(phrases[0], phrases[2], phrases[3], phrases[4], hits, doubles);
    }
}
