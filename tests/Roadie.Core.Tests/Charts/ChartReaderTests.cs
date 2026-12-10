using System.Text;
using Roadie.Charts;
using static Roadie.Tests.Charts.ChartTestHelpers;

namespace Roadie.Tests.Charts;

public class ChartReaderTests
{
    private static readonly (string, string[]) SongSection = ("Song", new[] { "Name = \"My Song\"", "Artist = \"My Band\"", "Resolution = 192" });
    private static readonly (string, string[]) Sync = ("SyncTrack", new[] { "0 = TS 4", "0 = B 120000" });

    internal static string ChartText(string newline, params (string Name, string[] Lines)[] sections)
    {
        var lines = new List<string>();
        foreach (var (name, body) in sections)
        {
            lines.Add("[" + name + "]");
            lines.Add("{");
            lines.AddRange(body.Select(l => "  " + l));
            lines.Add("}");
        }

        return string.Join(newline, lines) + newline;
    }

    internal static string ChartText(params (string Name, string[] Lines)[] sections) => ChartText("\r\n", sections);

    private static string WithTrack(string name, params string[] lines) => ChartText(SongSection, Sync, (name, lines));

    private static ParsedChart Parse(string text, ChartOptions? options = null) => Ok(ChartReader.Parse(text, options));

    private static Track Guitar(ParsedChart c) => c.Tracks[Instrument.Guitar][Difficulty.Expert];

    private static byte[] Utf16(string s, bool bigEndian) =>
        (bigEndian ? new byte[] { 0xFE, 0xFF } : new byte[] { 0xFF, 0xFE })
            .Concat(new UnicodeEncoding(bigEndian, false).GetBytes(s)).ToArray();

    // ---- metadata ----

    [Fact]
    public void Reads_the_songs_details_from_the_Song_section()
    {
        var m = ChartReader.ReadMetadata(ChartText(("Song", new[]
        {
            "Name = \"My Song\"", "Artist = \"My Band\"", "Charter = \"Me\"", "Album = \"Album\"",
            "Year = \", 2026\"", "Genre = \"rock\"", "Offset = 0.25", "Resolution = 480",
            "PreviewStart = 12.5", "PreviewEnd = 20", "Difficulty = 3", "MusicStream = \"song.ogg\"",
        })));
        Assert.Equal(new ChartMetadata
        {
            Name = "My Song", Artist = "My Band", Charter = "Me", Album = "Album", Year = 2026, Genre = "rock",
            OffsetMs = 250, PreviewStartMs = 12500, PreviewEndMs = 20000, Difficulty = 3,
        }, m);
    }

    [Fact]
    public void Treats_keys_case_insensitively_and_accepts_unquoted_values()
    {
        var m = ChartReader.ReadMetadata("[Song]\n{\nname = Plain\nARTIST=Loud\n}\n");
        Assert.Equal("Plain", m.Name);
        Assert.Equal("Loud", m.Artist);
    }

    [Fact]
    public void Returns_empty_details_when_Song_is_missing_or_empty()
    {
        Assert.Equal(new ChartMetadata(), ChartReader.ReadMetadata(string.Empty));
        Assert.Equal(new ChartMetadata(), ChartReader.ReadMetadata("[Song]\n{\n  Name = \"\"\n  Year = \"\"\n}"));
    }

    [Fact]
    public void Handles_a_UTF8_byte_order_mark_and_non_ASCII_text()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("[Song]\n{\n  Name = \"Café\"\n}\n")).ToArray();
        Assert.Equal("Café", ChartReader.ReadMetadata(bytes).Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reads_UTF16_files_in_either_byte_order(bool bigEndian)
    {
        var text = "[Song]\r\n{\r\n  Name = \"Café 🎸\"\r\n}\r\n[ExpertSingle]\r\n{\r\n  0 = N 0 0\r\n}\r\n";
        Assert.Equal("Café 🎸", ChartReader.ReadMetadata(Utf16(text, bigEndian)).Name);
        Assert.Single(Guitar(Ok(ChartReader.Parse(Utf16(text, bigEndian)))).Chords);
    }

    [Fact]
    public void Stops_reading_after_Song()
    {
        Assert.Equal("A", ChartReader.ReadMetadata("[Song]\n{\nName = A\n}\n[Song]\n{\nName = B\n}\n").Name);
    }

    // ---- file structure ----

    [Fact]
    public void Parses_a_minimal_chart()
    {
        var c = Parse(WithTrack("ExpertSingle", "0 = N 0 0"));
        Assert.Equal("chart", c.Format);
        Assert.Equal(192, c.Resolution);
        Assert.Equal("My Song", c.Metadata.Name);
        Assert.Equal(0, c.OffsetMs);
        Assert.Single(Guitar(c).Chords);
        Assert.Null(c.Vocals);
        Assert.True(c.HasNotes);
    }

    [Fact]
    public void Defaults_to_resolution_192_without_Song()
    {
        var c = Parse(ChartText(Sync, ("ExpertSingle", new[] { "192 = N 0 0" })));
        Assert.Equal(192, c.Resolution);
        Close(0.5, Guitar(c).Chords[0].Time);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-192")]
    [InlineData("abc")]
    [InlineData("19.5")]
    public void Rejects_a_bad_Resolution(string bad)
    {
        var c = ChartReader.Parse(ChartText(("Song", new[] { "Resolution = " + bad })));
        Assert.False(c.Ok);
        Assert.Equal("invalid Resolution: " + bad, c.Error);
    }

    [Fact]
    public void Uses_Offset_from_Song()
    {
        Assert.Equal(-500, Parse(ChartText(("Song", new[] { "Offset = -0.5" }))).OffsetMs);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r")]
    public void Accepts_LF_and_CR_line_endings_tabs_and_extra_spaces(string newline)
    {
        var text = ChartText(newline, SongSection, Sync, ("ExpertSingle", new[] { "0 = N 0 0", "\t192   =   N   1   0  " }));
        Assert.Equal(2, Guitar(Parse(text)).Chords.Count);
    }

    [Fact]
    public void Skips_malformed_lines()
    {
        var c = Parse(WithTrack("ExpertSingle", "0 = N 0 0", "garbage", "= N 1 0", "x = N 1 0", "10 = N", "20 = N 1", "30 = Q 1 0", "-5 = N 1 0",
            "99999999999999999999999 = N 1 0", "40 = N 99999999999 0"));
        Assert.Single(Guitar(c).Chords);
    }

    [Fact]
    public void Ignores_unknown_sections_and_instruments()
    {
        var c = Parse(ChartText(SongSection, Sync, ("ExpertBanjo", new[] { "0 = N 0 0" }), ("Whatever", new[] { "0 = N 0 0" }),
            ("ExpertSingle", new[] { "0 = N 0 0" })));
        Assert.Equal(new[] { Instrument.Guitar }, c.Tracks.Keys);
    }

    [Fact]
    public void Maps_every_instrument_and_difficulty()
    {
        var instruments = new Dictionary<string, Instrument>
        {
            ["Single"] = Instrument.Guitar, ["DoubleGuitar"] = Instrument.GuitarCoop, ["DoubleBass"] = Instrument.Bass,
            ["DoubleRhythm"] = Instrument.Rhythm, ["Keyboard"] = Instrument.Keys, ["Drums"] = Instrument.Drums,
            ["GHLGuitar"] = Instrument.GhlGuitar, ["GHLBass"] = Instrument.GhlBass, ["GHLRhythm"] = Instrument.GhlRhythm,
            ["GHLCoop"] = Instrument.GhlCoop,
        };
        var difficulties = Enum.GetValues<Difficulty>();
        var sections = new List<(string, string[])> { SongSection, Sync };
        foreach (var d in difficulties)
        {
            sections.AddRange(instruments.Keys.Select(i => (d + i, new[] { "0 = N 0 0" })));
        }

        var c = Parse(ChartText(sections.ToArray()));
        foreach (var d in difficulties)
        {
            foreach (var inst in instruments.Values)
            {
                Assert.Equal(1, c.Tracks[inst][d].NoteCount);
            }
        }
    }

    [Fact]
    public void Leaves_out_difficulties_with_no_notes()
    {
        var c = Parse(WithTrack("ExpertSingle", "0 = S 2 192", "0 = E \"solo\""));
        Assert.False(c.Tracks.ContainsKey(Instrument.Guitar));
        Assert.False(c.HasNotes);
    }

    // ---- sync track ----

    [Fact]
    public void Reads_tempos_and_time_signatures_with_times()
    {
        var c = Parse(ChartText(SongSection, ("SyncTrack", new[] { "0 = TS 4", "0 = B 120000", "0 = A 0", "768 = TS 6 3", "768 = B 60000", "960 = TS 7 0" })));
        Assert.Equal(2, c.Tempos.Count);
        Assert.Equal(new Tempo(768, 60, 2.0), c.Tempos[1]);
        Assert.Equal(new[] { new TimeSignature(0, 4, 4, 0), new TimeSignature(768, 6, 8, 2.0), new TimeSignature(960, 7, 1, 3.0) }, c.TimeSignatures);
    }

    [Fact]
    public void Supports_fractional_BPM()
    {
        Close(123.456, Parse(ChartText(SongSection, ("SyncTrack", new[] { "0 = B 123456" }))).Tempos[0].Bpm);
    }

    [Fact]
    public void Skips_zero_tempos_and_impossible_time_signatures()
    {
        var c = Parse(ChartText(SongSection, ("SyncTrack", new[] { "0 = B 0", "0 = TS 0", "0 = TS 4 9", "0 = B abc", "0 = TS 4 99999999999" })));
        Assert.Single(c.Tempos);
        Assert.Equal(120, c.Tempos[0].Bpm);
        Assert.Empty(c.TimeSignatures);
    }

    // ---- 5-fret ----

    [Fact]
    public void Reads_lanes_opens_and_sustains()
    {
        var n = Guitar(Parse(WithTrack("ExpertSingle", "0 = N 0 0", "192 = N 1 96", "384 = N 2 0", "576 = N 3 0", "768 = N 4 0", "960 = N 7 192"))).Chords;
        Assert.Equal(6, n.Count);
        Assert.Equal(new[] { Lane.Green }, n[0].Lanes);
        Assert.Equal(192, n[1].Tick);
        Close(0.5, n[1].Time);
        Assert.Equal(new[] { Lane.Red }, n[1].Lanes);
        Assert.Equal(new Dictionary<Lane, long> { [Lane.Red] = 96 }, n[1].Lengths);
        Assert.Equal(96, n[1].Length);
        Close(0.75, n[1].EndTime);
        Assert.Equal(NoteType.Strum, n[1].Type);
        Assert.Equal(new[] { Lane.Orange }, n[4].Lanes);
        Assert.Equal(new[] { Lane.Open }, n[5].Lanes);
    }

    [Fact]
    public void Groups_notes_on_one_tick_into_a_chord_in_fret_order()
    {
        var n = Guitar(Parse(WithTrack("ExpertSingle", "0 = N 4 0", "0 = N 0 192", "0 = N 2 96"))).Chords[0];
        Assert.Equal(new[] { Lane.Green, Lane.Yellow, Lane.Orange }, n.Lanes);
        Assert.Equal(new Dictionary<Lane, long> { [Lane.Green] = 192, [Lane.Yellow] = 96, [Lane.Orange] = 0 }, n.Lengths);
        Assert.Equal(192, n.Length);
    }

    [Fact]
    public void Merges_duplicate_notes_keeping_the_longer_sustain()
    {
        Assert.Equal(new Dictionary<Lane, long> { [Lane.Green] = 100 },
            Guitar(Parse(WithTrack("ExpertSingle", "0 = N 0 50", "0 = N 0 100"))).Chords[0].Lengths);
    }

    [Fact]
    public void Finds_natural_HOPOs_within_65_192_of_a_beat_of_a_different_note()
    {
        var c = Parse(WithTrack("ExpertSingle",
            "0 = N 0 0",
            "65 = N 1 0",                   // close, different fret: HOPO
            "130 = N 1 0",                  // same fret again: strum
            "196 = N 2 0",                  // 66 ticks later: strum
            "250 = N 0 0", "250 = N 1 0",   // chords are never natural HOPOs
            "300 = N 1 0",                  // fret was in the chord before: strum
            "350 = N 2 0"));                // HOPO
        Assert.Equal(new[]
        {
            "0 Green Strum", "65 Red Hopo", "130 Red Strum", "196 Yellow Strum",
            "250 Green+Red Strum", "300 Red Strum", "350 Yellow Hopo",
        }, Summary(Guitar(c).Chords));
    }

    [Fact]
    public void Scales_the_HOPO_distance_with_the_resolution()
    {
        var text = ChartText(("Song", new[] { "Resolution = 480" }), ("ExpertSingle", new[] { "0 = N 0 0", "162 = N 1 0", "400 = N 2 0", "563 = N 3 0" }));
        Assert.Equal(new[] { "0 Green Strum", "162 Red Hopo", "400 Yellow Strum", "563 Blue Strum" }, Summary(Guitar(Parse(text)).Chords));
    }

    [Fact]
    public void Flips_strum_and_HOPO_on_forced_notes()
    {
        var c = Parse(WithTrack("ExpertSingle",
            "0 = N 0 0", "0 = N 5 0",                       // first note forced: HOPO
            "48 = N 1 0", "48 = N 5 0",                     // natural HOPO forced: strum
            "500 = N 0 0", "500 = N 2 0", "500 = N 5 0",    // forced chord: HOPO
            "900 = N 5 0"));                                // forced flag alone: no note
        Assert.Equal(new[] { "0 Green Hopo", "48 Red Strum", "500 Green+Yellow Hopo" }, Summary(Guitar(c).Chords));
    }

    [Fact]
    public void Marks_taps_which_beat_forcing()
    {
        var c = Parse(WithTrack("ExpertSingle", "0 = N 0 0", "0 = N 6 0", "300 = N 1 0", "300 = N 5 0", "300 = N 6 0"));
        Assert.Equal(new[] { "0 Green Tap", "300 Red Tap" }, Summary(Guitar(c).Chords));
    }

    [Fact]
    public void Honours_hopo_frequency_and_eighthnote_hopo()
    {
        var text = WithTrack("ExpertSingle", "0 = N 0 0", "96 = N 1 0");
        Assert.Equal(NoteType.Strum, Guitar(Parse(text)).Chords[1].Type);
        Assert.Equal(NoteType.Hopo, Guitar(Parse(text, new ChartOptions { EighthNoteHopo = true })).Chords[1].Type);
        Assert.Equal(NoteType.Hopo, Guitar(Parse(text, new ChartOptions { HopoFrequency = 100 })).Chords[1].Type);
        Assert.Equal(NoteType.Strum, Guitar(Parse(text, new ChartOptions { HopoFrequency = 50, EighthNoteHopo = true })).Chords[1].Type);
    }

    [Fact]
    public void Drops_sustains_at_or_under_sustain_cutoff_threshold()
    {
        var text = WithTrack("ExpertSingle", "0 = N 0 64", "192 = N 1 65");
        var n = Guitar(Parse(text, new ChartOptions { SustainCutoffThreshold = 64 })).Chords;
        Assert.Equal(0, n[0].Length);
        Assert.Equal(65, n[1].Length);
        Assert.Equal(64, Guitar(Parse(text)).Chords[0].Length);
    }

    [Fact]
    public void Reads_star_power_and_solos()
    {
        var t = Guitar(Parse(WithTrack("ExpertSingle", "0 = N 0 0", "0 = S 2 384", "0 = S 0 100", "192 = E solo", "384 = E soloend", "768 = E soloend", "800 = E \"solo\"")));
        Assert.Equal(new[] { new Phrase(0, 384, 0, 1.0) }, t.StarPower);
        Assert.Equal(new[] { new Phrase(192, 192, 0.5, 1.0) }, t.Solos);
    }

    // ---- 6-fret ----

    [Fact]
    public void Reads_white_black_and_open_GHL_lanes()
    {
        var c = Parse(WithTrack("ExpertGHLGuitar",
            "0 = N 0 0", "200 = N 1 0", "400 = N 2 0", "600 = N 3 0", "800 = N 4 0", "1000 = N 8 0",
            "1200 = N 7 0", "1400 = N 0 0", "1400 = N 3 0", "1400 = N 6 0"));
        Assert.Equal(new[]
        {
            "0 W1 Strum", "200 W2 Strum", "400 W3 Strum", "600 B1 Strum", "800 B2 Strum", "1000 B3 Strum",
            "1200 Open Strum", "1400 W1+B1 Tap",
        }, Summary(c.Tracks[Instrument.GhlGuitar][Difficulty.Expert].Chords));
    }

    [Fact]
    public void Treats_GHL_bass_the_same_way()
    {
        Assert.Equal(new[] { Lane.B3 }, Parse(WithTrack("HardGHLBass", "0 = N 8 0")).Tracks[Instrument.GhlBass][Difficulty.Hard].Chords[0].Lanes);
    }

    // ---- drums ----

    private static Track Drums(ChartOptions? options, params string[] lines) =>
        Parse(WithTrack("ExpertDrums", lines), options).Tracks[Instrument.Drums][Difficulty.Expert];

    [Fact]
    public void Reads_4_lane_drums_with_no_cymbals_unless_marked()
    {
        var t = Drums(null, "0 = N 0 0", "0 = N 1 0", "192 = N 2 0", "192 = N 3 0", "384 = N 4 0", "384 = N 32 0");
        Assert.False(t.FiveLane);
        Assert.False(t.Pro);
        Assert.Equal(new[] { "0 Kick", "0 Red", "192 Yellow", "192 Blue", "384 Kick double_kick", "384 Green" }, DrumSummary(t));
    }

    [Fact]
    public void Reads_pro_drums_cymbal_markers()
    {
        var t = Drums(null, "0 = N 2 0", "0 = N 66 0", "100 = N 3 0", "100 = N 67 0", "200 = N 4 0", "200 = N 68 0", "300 = N 2 0");
        Assert.True(t.Pro);
        Assert.Equal(new[] { "0 Yellow cymbal", "100 Blue cymbal", "200 Green cymbal", "300 Yellow" }, DrumSummary(t));
    }

    [Fact]
    public void Can_force_pro_drums_on_or_off()
    {
        Assert.True(Drums(new ChartOptions { ProDrums = true }, "0 = N 2 0").Pro);
        var t = Drums(new ChartOptions { ProDrums = false }, "0 = N 2 0", "0 = N 66 0");
        Assert.False(t.Pro);
        Assert.False(t.DrumNotes[0].Cymbal);
    }

    [Fact]
    public void Reads_accents_and_ghosts()
    {
        var t = Drums(null, "0 = N 1 0", "0 = N 34 0", "100 = N 2 0", "100 = N 41 0", "200 = N 4 0", "200 = N 37 0");
        Assert.Equal(new[] { "0 Red accent", "100 Yellow ghost", "200 Green accent" }, DrumSummary(t));
    }

    [Fact]
    public void Detects_5_lane_drums_from_lane_5_where_yellow_and_orange_are_cymbals()
    {
        var t = Drums(null, "0 = N 1 0", "100 = N 2 0", "200 = N 3 0", "300 = N 4 0", "400 = N 5 0", "400 = N 68 0");
        Assert.True(t.FiveLane);
        Assert.False(t.Pro);
        Assert.Equal(new[] { "0 Red", "100 Yellow cymbal", "200 Blue", "300 Orange cymbal", "400 Green" }, DrumSummary(t));
    }

    [Fact]
    public void Can_force_5_lane_on_or_off()
    {
        Assert.Equal(DrumLane.Orange, Drums(new ChartOptions { FiveLaneDrums = true }, "0 = N 4 0").DrumNotes[0].Lane);
        var t = Drums(new ChartOptions { FiveLaneDrums = false }, "0 = N 4 0", "0 = N 5 0");
        Assert.False(t.FiveLane);
        Assert.Equal(new[] { "0 Green" }, DrumSummary(t));
    }

    [Fact]
    public void Reads_drum_star_power_fills_and_rolls()
    {
        var t = Drums(null, "0 = N 0 0", "0 = S 2 192", "192 = S 64 192", "384 = S 65 96", "576 = S 66 96");
        Assert.Single(t.StarPower);
        Assert.Equal(new[] { new Phrase(192, 192, 0.5, 1.0) }, t.Fills);
        Assert.Equal(new[] { new Phrase(384, 96, 1.0, 1.25), new Phrase(576, 96, 1.5, 1.75, Double: true) }, t.Rolls);
    }

    // ---- global events ----

    private static ParsedChart Events(params string[] lines) =>
        Parse(ChartText(SongSection, Sync, ("Events", lines), ("ExpertSingle", new[] { "0 = N 0 0", "1536 = N 0 0" })));

    [Fact]
    public void Reads_sections_and_other_events()
    {
        var c = Events("0 = E \"section Intro\"", "768 = E \"section Verse 1\"", "1536 = E \"end\"", "1600 = E crowd_clap");
        Assert.Equal(new[] { new Section(0, 0, "Intro"), new Section(768, 2.0, "Verse 1") }, c.Sections);
        Assert.Equal(2, c.Events.Count);
        Assert.Equal(new TextEvent(1536, 4.0, "end"), c.Events[0]);
        Assert.Equal("crowd_clap", c.Events[1].Text);
        Close(1600 / 192.0 * 0.5, c.Events[1].Time);
    }

    [Fact]
    public void Reads_lyrics_and_vocal_phrases()
    {
        var c = Events(
            "0 = E \"phrase_start\"", "0 = E \"lyric Hel-\"", "96 = E \"lyric lo\"", "192 = E \"phrase_end\"",
            "384 = E \"phrase_start\"", "384 = E \"lyric world\"",
            "768 = E \"phrase_start\"", "768 = E \"lyric again\"");
        var v = c.Vocals!;
        Assert.Empty(v.Notes);
        Assert.Equal(new[] { new TextEvent(0, 0, "Hel-"), new TextEvent(96, 0.25, "lo"), new TextEvent(384, 1.0, "world"), new TextEvent(768, 2.0, "again") }, v.Lyrics);

        // a start ends the open phrase; the last one runs to the chart's last tick
        Assert.Equal(new[] { new Phrase(0, 192, 0, 0.5), new Phrase(384, 384, 1.0, 2.0), new Phrase(768, 768, 2.0, 4.0) }, v.Phrases);
    }
}
