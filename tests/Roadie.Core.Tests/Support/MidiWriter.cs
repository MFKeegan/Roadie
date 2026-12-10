using System.Text;

namespace Roadie.Tests.Support;

/// <summary>Builds Standard MIDI Files for tests, so .mid tests say exactly what's in the
/// file instead of checking in binary blobs.</summary>
public static class MidiWriter
{
    public abstract record Ev(long Tick);

    public sealed record Name(long Tick, string Text) : Ev(Tick);

    public sealed record Text(long Tick, string Value) : Ev(Tick);

    public sealed record Lyric(long Tick, string Value) : Ev(Tick);

    public sealed record SetTempo(long Tick, double Bpm) : Ev(Tick);

    public sealed record TimeSig(long Tick, int Numerator, int DenominatorPower) : Ev(Tick);

    /// <summary>Note-on plus note-off.</summary>
    public sealed record Note(long Tick, int Number, long Length = 0, int Velocity = 100) : Ev(Tick);

    public sealed record On(long Tick, int Number, int Velocity = 100) : Ev(Tick);

    public sealed record Off(long Tick, int Number) : Ev(Tick);

    /// <summary>Data after F0, including the final F7.</summary>
    public sealed record SysEx(long Tick, byte[] Data) : Ev(Tick);

    /// <summary>Phase Shift sysex.</summary>
    public sealed record PhaseShift(long Tick, int Difficulty, int Type, bool IsOn) : Ev(Tick);

    /// <summary>Bytes written after the delta time.</summary>
    public sealed record Raw(long Tick, byte[] Bytes) : Ev(Tick);

    public static byte[] Vlq(long n)
    {
        var bytes = new List<byte> { (byte)(n & 0x7F) };
        n >>= 7;
        while (n > 0)
        {
            bytes.Insert(0, (byte)((n & 0x7F) | 0x80));
            n >>= 7;
        }

        return bytes.ToArray();
    }

    public static byte[] PsData(int difficulty, int type, bool on) =>
        new byte[] { (byte)'P', (byte)'S', 0, 0, (byte)difficulty, (byte)type, (byte)(on ? 1 : 0), 0xF7 };

    public static byte[] Track(params Ev[] events)
    {
        var list = new List<(long Tick, int Prio, byte[] Bytes, int Seq)>();
        void Add(long tick, int prio, byte[] bytes) => list.Add((tick, prio, bytes, list.Count));

        foreach (var e in events)
        {
            switch (e)
            {
                case Name n: Add(n.Tick, 1, Meta(0x03, Encoding.UTF8.GetBytes(n.Text))); break;
                case Text t: Add(t.Tick, 1, Meta(0x01, Encoding.UTF8.GetBytes(t.Value))); break;
                case Lyric l: Add(l.Tick, 1, Meta(0x05, Encoding.UTF8.GetBytes(l.Value))); break;
                case SetTempo t:
                    var us = (int)Math.Floor(60000000 / t.Bpm + 0.5);
                    Add(t.Tick, 1, Meta(0x51, new[] { (byte)(us >> 16), (byte)(us >> 8), (byte)us }));
                    break;
                case TimeSig ts: Add(ts.Tick, 1, Meta(0x58, new byte[] { (byte)ts.Numerator, (byte)ts.DenominatorPower, 24, 8 })); break;
                case SysEx s: Add(s.Tick, 1, Concat(new byte[] { 0xF0 }, Vlq(s.Data.Length), s.Data)); break;
                case PhaseShift p:
                    var d = PsData(p.Difficulty, p.Type, p.IsOn);
                    Add(p.Tick, 1, Concat(new byte[] { 0xF0 }, Vlq(d.Length), d));
                    break;
                case Raw r: Add(r.Tick, 1, r.Bytes); break;
                case On o: Add(o.Tick, 2, new byte[] { 0x90, (byte)o.Number, (byte)o.Velocity }); break;
                case Off o: Add(o.Tick, 0, new byte[] { 0x80, (byte)o.Number, 0 }); break;
                case Note n:
                    Add(n.Tick, 2, new byte[] { 0x90, (byte)n.Number, (byte)n.Velocity });

                    // zero-length notes: keep the off after the on
                    Add(n.Tick + n.Length, n.Length == 0 ? 3 : 0, new byte[] { 0x80, (byte)n.Number, 0 });
                    break;
                default: throw new ArgumentException("unknown event " + e);
            }
        }

        var body = new List<byte>();
        long last = 0;
        foreach (var e in list.OrderBy(e => e.Tick).ThenBy(e => e.Prio).ThenBy(e => e.Seq))
        {
            body.AddRange(Vlq(e.Tick - last));
            body.AddRange(e.Bytes);
            last = e.Tick;
        }

        body.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });
        return Concat(Encoding.ASCII.GetBytes("MTrk"), UInt32(body.Count), body.ToArray());
    }

    public static byte[] File(int division, params Ev[][] tracks) => File(division, 1, tracks);

    public static byte[] File(int division, int format, Ev[][] tracks)
    {
        var parts = new List<byte[]> { Header(format, tracks.Length, division) };
        parts.AddRange(tracks.Select(t => Track(t)));
        return Concat(parts.ToArray());
    }

    public static byte[] Header(int format, int tracks, int division, int length = 6) =>
        Concat(Encoding.ASCII.GetBytes("MThd"), UInt32(length), UInt16(format), UInt16(tracks), UInt16(division));

    public static byte[] Chunk(string id, params byte[] body) => Concat(Encoding.ASCII.GetBytes(id), UInt32(body.Length), body);

    public static byte[] UInt32(int n) => new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n };

    public static byte[] UInt16(int n) => new[] { (byte)(n >> 8), (byte)n };

    public static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    private static byte[] Meta(int kind, byte[] data) => Concat(new byte[] { 0xFF, (byte)kind }, Vlq(data.Length), data);
}
