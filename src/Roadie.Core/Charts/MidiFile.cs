using System.Globalization;

namespace Roadie.Charts;

public enum MidiEventKind
{
    Note,
    Meta,
    SysEx,
}

/// <summary>One event. Notes: <see cref="On"/> is false for note-off and for note-on with
/// velocity 0. Meta and sysex events carry their bytes in <see cref="Data"/>.</summary>
public sealed record MidiEvent(long Tick, MidiEventKind Kind)
{
    public bool On { get; init; }

    public int Note { get; init; }

    public int Velocity { get; init; }

    public int Channel { get; init; }

    public int Meta { get; init; }

    public byte[] Data { get; init; } = Array.Empty<byte>();
}

public sealed record MidiTrack(string? Name, IReadOnlyList<MidiEvent> Events);

/// <summary>Standard MIDI File reader (formats 0, 1 and 2, ticks-per-beat timing).
/// Returns raw events; <see cref="MidChartReader"/> gives them meaning.</summary>
public sealed class MidiFile
{
    public const int MetaText = 0x01;
    public const int MetaTrackName = 0x03;
    public const int MetaLyric = 0x05;
    public const int MetaEndOfTrack = 0x2F;
    public const int MetaTempo = 0x51;
    public const int MetaTimeSignature = 0x58;

    private MidiFile(int format, int division, IReadOnlyList<MidiTrack> tracks)
    {
        Format = format;
        Division = division;
        Tracks = tracks;
    }

    public int Format { get; }

    /// <summary>Ticks per beat.</summary>
    public int Division { get; }

    public IReadOnlyList<MidiTrack> Tracks { get; }

    public static Result<MidiFile> Parse(byte[] data)
    {
        if (data.Length < 14 || data[0] != 'M' || data[1] != 'T' || data[2] != 'h' || data[3] != 'd')
        {
            return Result<MidiFile>.Fail("not a MIDI file");
        }

        var headerLength = UInt32(data, 4);
        if (headerLength < 6 || 8 + headerLength > data.Length)
        {
            return Result<MidiFile>.Fail("not a MIDI file");
        }

        var format = UInt16(data, 8);
        var division = UInt16(data, 12);
        if (division >= 0x8000)
        {
            return Result<MidiFile>.Fail("SMPTE timing is not supported");
        }

        if (division == 0)
        {
            return Result<MidiFile>.Fail("invalid timing division 0");
        }

        var tracks = new List<MidiTrack>();
        var pos = 8 + headerLength;
        while (pos + 8 <= data.Length)
        {
            var length = UInt32(data, (int)pos + 4);
            var start = pos + 8;
            var stop = start + length; // exclusive
            if (stop > data.Length)
            {
                return Result<MidiFile>.Fail("truncated MIDI file");
            }

            if (data[pos] == 'M' && data[pos + 1] == 'T' && data[pos + 2] == 'r' && data[pos + 3] == 'k')
            {
                var track = ReadTrack(data, (int)start, (int)stop);
                if (!track.Ok)
                {
                    return Result<MidiFile>.Fail(track.Error + " in track " + (tracks.Count + 1).ToString(CultureInfo.InvariantCulture));
                }

                tracks.Add(track.Unwrap());
            }

            pos = stop;
        }

        return Result<MidiFile>.Success(new MidiFile(format, division, tracks));
    }

    private static long UInt32(byte[] d, int p) => ((long)d[p] << 24) | ((long)d[p + 1] << 16) | ((long)d[p + 2] << 8) | d[p + 3];

    private static int UInt16(byte[] d, int p) => (d[p] << 8) | d[p + 1];

    /// <summary>Variable-length quantity at <paramref name="pos"/> (up to 4 bytes).</summary>
    private static bool Vlq(byte[] data, ref int pos, int stop, out long value)
    {
        value = 0;
        for (var i = 0; i < 4; i++)
        {
            if (pos >= stop)
            {
                return false;
            }

            var b = data[pos++];
            value = (value << 7) | (uint)(b & 0x7F);
            if (b < 0x80)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Body(byte[] data, ref int pos, int stop, out byte[] body)
    {
        body = Array.Empty<byte>();
        if (!Vlq(data, ref pos, stop, out var length) || pos + length > stop)
        {
            return false;
        }

        body = data.AsSpan(pos, (int)length).ToArray();
        pos += (int)length;
        return true;
    }

    private static Result<MidiTrack> ReadTrack(byte[] data, int pos, int stop)
    {
        var events = new List<MidiEvent>();
        long tick = 0;
        int? status = null;
        string? name = null;
        while (pos < stop)
        {
            if (!Vlq(data, ref pos, stop, out var delta))
            {
                return Result<MidiTrack>.Fail("bad delta time");
            }

            tick += delta;
            if (pos >= stop)
            {
                return Result<MidiTrack>.Fail("truncated event");
            }

            var b = data[pos];
            if (b == 0xFF)
            {
                if (pos + 1 >= stop)
                {
                    return Result<MidiTrack>.Fail("truncated meta event");
                }

                int meta = data[pos + 1];
                pos += 2;
                if (!Body(data, ref pos, stop, out var body))
                {
                    return Result<MidiTrack>.Fail("truncated meta event");
                }

                if (meta == MetaEndOfTrack)
                {
                    break;
                }

                if (meta == MetaTrackName && name == null)
                {
                    name = DecodeText(body);
                }

                events.Add(new MidiEvent(tick, MidiEventKind.Meta) { Meta = meta, Data = body });
            }
            else if (b is 0xF0 or 0xF7)
            {
                pos++;
                if (!Body(data, ref pos, stop, out var body))
                {
                    return Result<MidiTrack>.Fail("truncated sysex event");
                }

                events.Add(new MidiEvent(tick, MidiEventKind.SysEx) { Data = body });
            }
            else if (b > 0xF0)
            {
                return Result<MidiTrack>.Fail(string.Format(CultureInfo.InvariantCulture, "unsupported event 0x{0:X2}", b));
            }
            else
            {
                if (b >= 0x80)
                {
                    status = b;
                    pos++;
                }
                else if (status == null)
                {
                    return Result<MidiTrack>.Fail("data byte without a status byte");
                }

                var kind = status.Value & 0xF0;
                var size = kind is 0xC0 or 0xD0 ? 1 : 2;
                if (pos + size > stop)
                {
                    return Result<MidiTrack>.Fail("truncated channel event");
                }

                int d1 = data[pos];
                var d2 = size == 2 ? data[pos + 1] : 0;
                pos += size;
                if (kind is 0x80 or 0x90)
                {
                    events.Add(new MidiEvent(tick, MidiEventKind.Note)
                    {
                        On = kind == 0x90 && d2 > 0,
                        Note = d1,
                        Velocity = d2,
                        Channel = status.Value & 0x0F,
                    });
                }
            }
        }

        return Result<MidiTrack>.Success(new MidiTrack(name, events));
    }

    /// <summary>Text in MIDI files has no set encoding. Charts are almost always ASCII;
    /// UTF-8 is used when the bytes are valid UTF-8, Latin-1 otherwise.</summary>
    internal static string DecodeText(byte[] bytes)
    {
        try
        {
            return new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (System.Text.DecoderFallbackException)
        {
            return string.Concat(bytes.Select(b => (char)b));
        }
    }
}
