using System.Text;
using Roadie.Charts;
using static Roadie.Tests.Support.MidiWriter;

namespace Roadie.Tests.Charts;

public class MidiFileTests
{
    private static MidiFile Parse(byte[] data)
    {
        var f = MidiFile.Parse(data);
        Assert.True(f.Ok, f.Error);
        return f.Unwrap();
    }

    private static byte[] B(params int[] bytes) => bytes.Select(b => (byte)b).ToArray();

    private static readonly byte[] EndOfTrack = B(0, 0xFF, 0x2F, 0);

    [Fact]
    public void Reads_the_header_and_track_names()
    {
        var f = Parse(File(192, new Ev[] { new Name(0, "first") }, new Ev[] { new Name(0, "PART GUITAR") }));
        Assert.Equal(1, f.Format);
        Assert.Equal(192, f.Division);
        Assert.Equal(2, f.Tracks.Count);
        Assert.Equal("first", f.Tracks[0].Name);
        Assert.Equal("PART GUITAR", f.Tracks[1].Name);
    }

    [Fact]
    public void Reads_notes_with_absolute_ticks()
    {
        var e = Parse(File(480, new Ev[] { new Note(0, 60, 100, 90), new Note(480, 62, 0x3FFF, 1) })).Tracks[0].Events;
        Assert.Equal(4, e.Count);
        Assert.Equal(new MidiEvent(0, MidiEventKind.Note) { On = true, Note = 60, Velocity = 90 }, e[0] with { Data = Array.Empty<byte>() });
        Assert.False(e[1].On);
        Assert.Equal(100, e[1].Tick);
        Assert.Equal(480, e[2].Tick);
        Assert.Equal(480 + 0x3FFF, e[3].Tick);
    }

    [Fact]
    public void Treats_note_on_with_velocity_0_as_note_off()
    {
        var body = Concat(Vlq(0), B(0x90, 60, 100), Vlq(10), B(0x90, 60, 0), EndOfTrack);
        var f = Parse(Concat(Header(0, 1, 480), Chunk("MTrk", body)));
        Assert.False(f.Tracks[0].Events[1].On);
        Assert.Equal(0, f.Format);
    }

    [Fact]
    public void Supports_running_status_and_skips_other_channel_messages()
    {
        var body = Concat(
            B(0, 0x91, 60, 100), B(10, 61, 100),   // running status note-on, channel 1
            B(0, 0xB0, 7, 100),                    // control change
            B(0, 0xC0, 5),                         // program change (1 data byte)
            B(0, 0xD0, 5),                         // channel pressure (1)
            B(0, 0xE0, 0, 64),                     // pitch bend
            B(0, 0xA0, 60, 1),                     // aftertouch
            B(5, 0x81, 60, 0),                     // note-off, channel 1
            EndOfTrack);
        var e = Parse(Concat(Header(0, 1, 480), Chunk("MTrk", body))).Tracks[0].Events;
        Assert.Equal(3, e.Count);
        Assert.Equal((10L, true, 61, 100, 1), (e[1].Tick, e[1].On, e[1].Note, e[1].Velocity, e[1].Channel));
        Assert.Equal((15L, false, 60, 0, 1), (e[2].Tick, e[2].On, e[2].Note, e[2].Velocity, e[2].Channel));
    }

    [Fact]
    public void Reads_meta_and_sysex_events()
    {
        var e = Parse(File(480, new Ev[]
        {
            new SetTempo(0, 120), new TimeSig(0, 6, 3), new Lyric(10, "la"), new Text(20, "[section intro]"),
            new SysEx(30, Concat(Encoding.ASCII.GetBytes("PS"), B(0, 0, 3, 1, 1, 0xF7))), new Raw(40, B(0xF7, 2, 1, 2)),
        })).Tracks[0].Events;
        Assert.Equal(MidiFile.MetaTempo, e[0].Meta);
        Assert.Equal(B(7, 161, 32), e[0].Data);
        Assert.Equal(B(6, 3, 24, 8), e[1].Data);
        Assert.Equal((10L, MidiEventKind.Meta, MidiFile.MetaLyric), (e[2].Tick, e[2].Kind, e[2].Meta));
        Assert.Equal("la", Encoding.ASCII.GetString(e[2].Data));
        Assert.Equal(MidiEventKind.SysEx, e[4].Kind);
        Assert.Equal(Concat(Encoding.ASCII.GetBytes("PS"), B(0, 0, 3, 1, 1, 0xF7)), e[4].Data);
        Assert.Equal(B(1, 2), e[5].Data);
    }

    [Fact]
    public void Stops_a_track_at_End_of_Track()
    {
        var body = Concat(B(0, 0x90, 60, 100), EndOfTrack, B(0, 0x90, 61, 100));
        Assert.Single(Parse(Concat(Header(0, 1, 480), Chunk("MTrk", body))).Tracks[0].Events);
    }

    [Fact]
    public void Reads_a_track_without_End_of_Track()
    {
        Assert.Single(Parse(Concat(Header(0, 1, 480), Chunk("MTrk", B(0, 0x90, 60, 100)))).Tracks[0].Events);
    }

    [Fact]
    public void Skips_unknown_chunks_and_ignores_trailing_bytes()
    {
        var f = Parse(Concat(Header(1, 1, 480), Chunk("XFIH", Encoding.ASCII.GetBytes("junk")), Track(new Name(0, "x")), B(0, 0)));
        Assert.Single(f.Tracks);
        Assert.Equal("x", f.Tracks[0].Name);
    }

    [Fact]
    public void Accepts_a_longer_header()
    {
        var f = Parse(Concat(Header(1, 1, 96, length: 8), B(0, 0), Track()));
        Assert.Equal(96, f.Division);
        Assert.Single(f.Tracks);
    }

    [Fact]
    public void Keeps_the_first_track_name()
    {
        Assert.Equal("a", Parse(File(480, new Ev[] { new Name(0, "a"), new Name(1, "b") })).Tracks[0].Name);
    }

    [Fact]
    public void Reads_non_UTF8_text_as_Latin1()
    {
        var f = Parse(File(480, new Ev[] { new Raw(0, B(0xFF, 0x03, 4, (byte)'C', (byte)'a', (byte)'f', 0xE9)) }));
        Assert.Equal("Café", f.Tracks[0].Name);
    }

    public static TheoryData<string, byte[], string> Rejected() => new()
    {
        { "empty input", Array.Empty<byte>(), "not a MIDI file" },
        { "a non-MIDI file", Concat(Encoding.ASCII.GetBytes("OggS"), new byte[20]), "not a MIDI file" },
        { "a short header", Concat(Encoding.ASCII.GetBytes("MThd"), UInt32(2), B(0, 1), new byte[8]), "not a MIDI file" },
        { "a header past the end", Header(1, 1, 480, length: 60), "not a MIDI file" },
        { "SMPTE timing", Header(1, 0, 0xE728), "SMPTE timing is not supported" },
        { "division 0", Header(1, 0, 0), "invalid timing division 0" },
        { "a truncated chunk", Concat(Header(1, 1, 480), Encoding.ASCII.GetBytes("MTrk"), UInt32(100), B(0, 0x90)), "truncated MIDI file" },
        { "a bad delta time", Concat(Header(1, 1, 480), Chunk("MTrk", B(0xFF, 0xFF, 0xFF, 0xFF, 0))), "bad delta time in track 1" },
        { "a delta with no event", Concat(Header(1, 1, 480), Chunk("MTrk", B(0))), "truncated event in track 1" },
        { "a cut-off meta type", Concat(Header(1, 1, 480), Chunk("MTrk", B(0, 0xFF))), "truncated meta event in track 1" },
        { "a cut-off meta body", Concat(Header(1, 1, 480), Chunk("MTrk", B(0, 0xFF, 1, 5, 97, 98))), "truncated meta event in track 1" },
        { "a cut-off sysex", Concat(Header(1, 1, 480), Chunk("MTrk", B(0, 0xF0, 9, 97, 98))), "truncated sysex event in track 1" },
        { "a system message", Concat(Header(1, 1, 480), Chunk("MTrk", B(0, 0xF2, 0, 0))), "unsupported event 0xF2 in track 1" },
        { "data with no status", Concat(Header(1, 1, 480), Chunk("MTrk", B(0, 60, 100))), "data byte without a status byte in track 1" },
        { "a cut-off note", Concat(Header(1, 1, 480), Chunk("MTrk", B(0, 0x90, 60))), "truncated channel event in track 1" },
        { "a bad second track", Concat(Header(1, 2, 480), Track(), Chunk("MTrk", B(0, 60))), "data byte without a status byte in track 2" },
    };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void Rejects(string what, byte[] data, string error)
    {
        var f = MidiFile.Parse(data);
        Assert.False(f.Ok, what);
        Assert.Equal(error, f.Error);
    }
}
