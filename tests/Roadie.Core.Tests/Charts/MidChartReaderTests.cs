using Roadie.Charts;
using static Roadie.Tests.Charts.ChartTestHelpers;
using static Roadie.Tests.Support.MidiWriter;

namespace Roadie.Tests.Charts;

public class MidChartReaderTests
{
    private static readonly Ev[] TempoTrack = { new Name(0, "tempo"), new SetTempo(0, 120), new TimeSig(0, 4, 2) };

    /// <summary>Tempo track plus a track called <paramref name="name"/>. Resolution 480.</summary>
    private static byte[] Song(string name, params Ev[] events) =>
        File(480, TempoTrack, new Ev[] { new Name(0, name) }.Concat(events).ToArray());

    private static ParsedChart Parse(byte[] data, ChartOptions? options = null) => Ok(MidChartReader.Parse(data, options));

    private static Track Guitar(ParsedChart c, Difficulty d = Difficulty.Expert) => c.Tracks[Instrument.Guitar][d];

    private static Track Drums(ParsedChart c, Difficulty d = Difficulty.Expert) => c.Tracks[Instrument.Drums][d];

    // ---- file structure ----

    [Fact]
    public void Reads_resolution_tempos_and_time_signatures_from_the_first_track()
    {
        var c = Parse(File(480,
            new Ev[] { new SetTempo(0, 120), new TimeSig(0, 4, 2), new SetTempo(1920, 60), new TimeSig(1920, 6, 3) },
            new Ev[] { new Name(0, "PART GUITAR"), new SetTempo(0, 200), new Note(0, 96) }));
        Assert.Equal("mid", c.Format);
        Assert.Equal(480, c.Resolution);
        Assert.Equal(new ChartMetadata(), c.Metadata);
        Assert.Equal(0, c.OffsetMs);
        Assert.Equal(2, c.Tempos.Count);
        Close(60, c.Tempos[1].Bpm);
        Close(2, c.Tempos[1].Time);
        Assert.Equal(new[] { new TimeSignature(0, 4, 4, 0), new TimeSignature(1920, 6, 8, 2.0) }, c.TimeSignatures);
    }

    [Fact]
    public void Passes_on_reader_errors()
    {
        var c = MidChartReader.Parse("nope"u8.ToArray());
        Assert.Equal("not a MIDI file", c.Error);
    }

    [Fact]
    public void Rejects_a_file_with_no_tracks()
    {
        Assert.Equal("MIDI file has no tracks", MidChartReader.Parse(Header(1, 0, 480)).Error);
    }

    [Fact]
    public void Skips_bad_tempo_and_time_signature_events()
    {
        byte[] B(params int[] b) => b.Select(x => (byte)x).ToArray();
        var c = Parse(File(480, new Ev[]
        {
            new Raw(0, B(0xFF, 0x51, 3, 0, 0, 0)), new Raw(0, B(0xFF, 0x51, 2, 1, 1)), new Raw(0, B(0xFF, 0x58, 4, 0, 2, 24, 8)),
            new Raw(0, B(0xFF, 0x58, 4, 4, 9, 24, 8)), new Raw(0, B(0xFF, 0x58, 1, 4)),
        }));
        Assert.Single(c.Tempos);
        Assert.Equal(120, c.Tempos[0].Bpm);
        Assert.Empty(c.TimeSignatures);
    }

    [Fact]
    public void Matches_track_names_loosely_and_uses_the_first_of_duplicates()
    {
        var c = Parse(File(480, TempoTrack,
            new Ev[] { new Name(0, "  part bass "), new Note(0, 96) },
            new Ev[] { new Name(0, "PART BASS"), new Note(0, 97), new Note(480, 97) },
            new Ev[] { new Name(0, "PART REAL_GUITAR"), new Note(0, 96) },
            new Ev[] { new Note(0, 96) }));
        Assert.Single(c.Tracks[Instrument.Bass][Difficulty.Expert].Chords);
        Assert.Equal(new[] { Instrument.Bass }, c.Tracks.Keys);
    }

    [Theory]
    [InlineData("PART GUITAR", Instrument.Guitar)]
    [InlineData("T1 GEMS", Instrument.Guitar)]
    [InlineData("PART GUITAR COOP", Instrument.GuitarCoop)]
    [InlineData("PART BASS", Instrument.Bass)]
    [InlineData("PART RHYTHM", Instrument.Rhythm)]
    [InlineData("PART KEYS", Instrument.Keys)]
    [InlineData("PART DRUMS", Instrument.Drums)]
    [InlineData("PART DRUM", Instrument.Drums)]
    [InlineData("PART GUITAR GHL", Instrument.GhlGuitar)]
    [InlineData("PART BASS GHL", Instrument.GhlBass)]
    [InlineData("PART RHYTHM GHL", Instrument.GhlRhythm)]
    [InlineData("PART GUITAR COOP GHL", Instrument.GhlCoop)]
    public void Maps_every_instrument_track_name(string name, Instrument inst)
    {
        var c = Parse(Song(name, new Note(0, inst.IsSixFret() ? 95 : 96)));
        Assert.Equal(1, c.Tracks[inst][Difficulty.Expert].NoteCount);
    }

    // ---- 5-fret ----

    [Fact]
    public void Reads_each_difficultys_lanes_and_pairs_note_offs()
    {
        var events = new List<Ev>();
        var bases = new[] { 60, 72, 84, 96 };
        for (var i = 0; i < bases.Length; i++)
        {
            for (var lane = 0; lane <= 4; lane++)
            {
                events.Add(new Note((lane * 960) + i + 1, bases[i] + lane));
            }
        }

        var c = Parse(Song("PART GUITAR", events.ToArray()));
        foreach (var d in Enum.GetValues<Difficulty>())
        {
            Assert.Equal(new[] { Lane.Green, Lane.Red, Lane.Yellow, Lane.Blue, Lane.Orange }, Guitar(c, d).Chords.Select(n => n.Lanes[0]));
        }
    }

    [Fact]
    public void Groups_chords_and_keeps_sustains_longer_than_a_third_of_a_beat()
    {
        var n = Guitar(Parse(Song("PART GUITAR", new Note(0, 96, 480), new Note(0, 98, 160), new Note(960, 100, 161)))).Chords;
        Assert.Equal(new[] { Lane.Green, Lane.Yellow }, n[0].Lanes);
        Assert.Equal(new Dictionary<Lane, long> { [Lane.Green] = 480, [Lane.Yellow] = 0 }, n[0].Lengths);
        Close(0.5, n[0].EndTime);
        Assert.Equal(161, n[1].Length);
    }

    [Fact]
    public void Honours_sustain_cutoff_threshold()
    {
        var data = Song("PART GUITAR", new Note(0, 96, 200));
        Assert.Equal(0, Guitar(Parse(data, new ChartOptions { SustainCutoffThreshold = 240 })).Chords[0].Length);
        Assert.Equal(200, Guitar(Parse(data)).Chords[0].Length);
    }

    [Fact]
    public void Finds_natural_HOPOs_within_170_480_of_a_beat()
    {
        var c = Parse(Song("PART GUITAR", new Note(0, 96), new Note(170, 97), new Note(341, 98)));
        Assert.Equal(new[] { "0 Green Strum", "170 Red Hopo", "341 Yellow Strum" }, Summary(Guitar(c).Chords));
    }

    [Fact]
    public void Honours_eighthnote_hopo_and_hopo_frequency()
    {
        var data = Song("PART GUITAR", new Note(0, 96), new Note(240, 97));
        Assert.Equal(NoteType.Strum, Guitar(Parse(data)).Chords[1].Type);
        Assert.Equal(NoteType.Hopo, Guitar(Parse(data, new ChartOptions { EighthNoteHopo = true })).Chords[1].Type);
        Assert.Equal(NoteType.Hopo, Guitar(Parse(data, new ChartOptions { HopoFrequency = 300 })).Chords[1].Type);
    }

    [Fact]
    public void Applies_force_HOPO_and_force_strum_markers_over_their_length()
    {
        var c = Parse(Song("PART GUITAR",
            new Note(0, 96), new Note(960, 97), new Note(1440, 98),
            new Note(960, 101, 600),                                    // covers 960 and 1440
            new Note(1920, 96), new Note(2000, 97), new Note(2000, 102), // zero-length marker
            new Note(3000, 89, 1)));                                    // Hard's force HOPO: no effect on Expert
        Assert.Equal(new[] { "0 Green Strum", "960 Red Hopo", "1440 Yellow Hopo", "1920 Green Strum", "2000 Red Strum" }, Summary(Guitar(c).Chords));
    }

    [Fact]
    public void Reads_taps_from_note_104_and_from_Phase_Shift_sysex()
    {
        var c = Parse(Song("PART GUITAR",
            new Note(0, 96), new Note(0, 104, 10),
            new Note(960, 97), new PhaseShift(950, 3, 4, true), new PhaseShift(970, 3, 4, false),
            new Note(1920, 98), new PhaseShift(1900, 0xFF, 4, true), new PhaseShift(1950, 0xFF, 4, false),
            new Note(2880, 99), new PhaseShift(2870, 0, 4, true), new PhaseShift(2890, 0, 4, false))); // Easy only
        Assert.Equal(new[] { "0 Green Tap", "960 Red Tap", "1920 Yellow Tap", "2880 Blue Strum" }, Summary(Guitar(c).Chords));
    }

    [Fact]
    public void Reads_open_notes_from_Phase_Shift_sysex()
    {
        var c = Parse(Song("PART GUITAR",
            new Note(0, 96), new Note(0, 98), new PhaseShift(0, 3, 1, true), new PhaseShift(1, 3, 1, false),
            new Note(480, 97),
            new PhaseShift(960, 3, 1, true), // never turned off: ignored
            new Note(960, 96)));
        Assert.Equal(new[] { "0 Open Strum", "480 Red Strum", "960 Green Strum" }, Summary(Guitar(c).Chords));
    }

    [Fact]
    public void Ignores_sysex_that_isnt_Phase_Shifts_or_is_too_short()
    {
        var c = Parse(Song("PART GUITAR",
            new Note(0, 96), new SysEx(0, "XS\0\0\u0003\u0004\u0001÷"u8.ToArray()), new SysEx(0, "PS\0\0\u0003"u8.ToArray()),
            new SysEx(0, new byte[] { (byte)'P', (byte)'S', 0, 0, 9, 4, 1, 0xF7 })));
        Assert.Equal(NoteType.Strum, Guitar(c).Chords[0].Type);
    }

    [Fact]
    public void Reads_open_notes_one_below_green_with_ENHANCED_OPENS()
    {
        var events = new List<Ev> { new Note(0, 95), new Note(960, 59) };
        Assert.False(Parse(Song("PART GUITAR", events.ToArray())).Tracks.ContainsKey(Instrument.Guitar));
        events.Add(new Text(0, "[ENHANCED_OPENS]"));
        var c = Parse(Song("PART GUITAR", events.ToArray()));
        Assert.Equal(new[] { Lane.Open }, Guitar(c).Chords[0].Lanes);
        Assert.Equal(new[] { Lane.Open }, Guitar(c, Difficulty.Easy).Chords[0].Lanes);
    }

    [Fact]
    public void Shares_star_power_and_solos_across_difficulties()
    {
        var c = Parse(Song("PART GUITAR", new Note(0, 96), new Note(0, 60), new Note(0, 116, 960), new Note(480, 103, 480)));
        foreach (var d in new[] { Difficulty.Easy, Difficulty.Expert })
        {
            Assert.Equal(new[] { new Phrase(0, 960, 0, 1.0) }, Guitar(c, d).StarPower);
            Assert.Equal(new[] { new Phrase(480, 480, 0.5, 1.0) }, Guitar(c, d).Solos);
        }

        Assert.False(c.Tracks[Instrument.Guitar].ContainsKey(Difficulty.Hard));
    }

    [Fact]
    public void Pairs_repeated_notes_in_order_and_keeps_notes_never_turned_off()
    {
        var n = Guitar(Parse(Song("PART GUITAR",
            new On(0, 96), new Off(240, 96), new On(240, 96), new Off(720, 96), new Off(960, 97), new On(1200, 98)))).Chords;
        Assert.Equal(3, n.Count);
        Assert.Equal(240, n[0].Length);
        Assert.Equal(480, n[1].Length);
        Assert.Equal(new[] { Lane.Yellow }, n[2].Lanes);
        Assert.Equal(0, n[2].Length);
    }

    // ---- 6-fret ----

    [Fact]
    public void Reads_GHL_lanes_forcing_and_difficulties()
    {
        var c = Parse(Song("PART GUITAR GHL",
            new Note(0, 94), new Note(960, 95), new Note(1920, 96), new Note(2880, 97),
            new Note(3840, 98), new Note(4800, 99), new Note(5760, 100),
            new Note(5760, 101),                        // force HOPO
            new Note(6000, 95), new Note(6000, 102),    // force strum
            new Note(0, 58), new Note(0, 64)));
        var t = c.Tracks[Instrument.GhlGuitar];
        Assert.Equal(new[]
        {
            "0 Open Strum", "960 W1 Strum", "1920 W2 Strum", "2880 W3 Strum",
            "3840 B1 Strum", "4800 B2 Strum", "5760 B3 Hopo", "6000 W1 Strum",
        }, Summary(t[Difficulty.Expert].Chords));
        Assert.Equal(new[] { "0 Open+B3 Strum" }, Summary(t[Difficulty.Easy].Chords));
    }

    // ---- drums ----

    [Fact]
    public void Reads_4_lane_pro_drums_cymbals_unless_tom_marked()
    {
        var t = Drums(Parse(Song("PART DRUMS",
            new Note(0, 96), new Note(0, 98), new Note(480, 99), new Note(960, 100),
            new Note(1440, 97), new Note(1440, 98), new Note(1440, 110, 10),
            new Note(1920, 99), new Note(1920, 111), new Note(2400, 100), new Note(2400, 112),
            new Note(2880, 95))));
        Assert.True(t.Pro);
        Assert.False(t.FiveLane);
        Assert.Equal(new[]
        {
            "0 Kick", "0 Yellow cymbal", "480 Blue cymbal", "960 Green cymbal",
            "1440 Red", "1440 Yellow", "1920 Blue", "2400 Green", "2880 Kick double_kick",
        }, DrumSummary(t));
    }

    [Fact]
    public void Turns_cymbals_off_when_song_ini_says_pro_drums_False()
    {
        var t = Drums(Parse(Song("PART DRUMS", new Note(0, 98)), new ChartOptions { ProDrums = false }));
        Assert.False(t.Pro);
        Assert.False(t.DrumNotes[0].Cymbal);
    }

    [Fact]
    public void Only_treats_note_95_as_double_kick_on_Expert()
    {
        var c = Parse(Song("PART DRUMS", new Note(0, 95), new Note(0, 84)));
        Assert.Equal(new[] { "0 Kick double_kick" }, DrumSummary(Drums(c)));
        Assert.Equal(new[] { "0 Kick" }, DrumSummary(Drums(c, Difficulty.Hard)));
    }

    [Fact]
    public void Reads_accents_and_ghosts_only_with_ENABLE_CHART_DYNAMICS()
    {
        var events = new List<Ev> { new Note(0, 97, 0, 127), new Note(480, 98, 0, 1), new Note(960, 96, 0, 127), new Note(1440, 99, 0, 64) };
        Assert.Equal(new[] { "0 Red", "480 Yellow cymbal", "960 Kick", "1440 Blue cymbal" }, DrumSummary(Drums(Parse(Song("PART DRUMS", events.ToArray())))));
        events.Add(new Text(0, "[ENABLE_CHART_DYNAMICS]"));
        Assert.Equal(new[] { "0 Red accent", "480 Yellow cymbal,ghost", "960 Kick", "1440 Blue cymbal" }, DrumSummary(Drums(Parse(Song("PART DRUMS", events.ToArray())))));
    }

    [Fact]
    public void Detects_5_lane_drums_from_note_101_or_song_ini()
    {
        var t = Drums(Parse(Song("PART DRUMS", new Note(0, 97), new Note(100, 98), new Note(200, 99), new Note(300, 100), new Note(400, 101))));
        Assert.True(t.FiveLane);
        Assert.False(t.Pro);
        Assert.Equal(new[] { "0 Red", "100 Yellow cymbal", "200 Blue", "300 Orange cymbal", "400 Green" }, DrumSummary(t));
        Assert.Equal(DrumLane.Orange, Drums(Parse(Song("PART DRUMS", new Note(0, 100)), new ChartOptions { FiveLaneDrums = true })).DrumNotes[0].Lane);
        Assert.False(Parse(Song("PART DRUMS", new Note(0, 101)), new ChartOptions { FiveLaneDrums = false }).Tracks.ContainsKey(Instrument.Drums));
    }

    [Fact]
    public void Detects_5_lane_from_any_difficulty()
    {
        Assert.Equal(DrumLane.Orange, Drums(Parse(Song("PART DRUMS", new Note(0, 65), new Note(0, 100)))).DrumNotes[0].Lane);
    }

    [Fact]
    public void Reads_fills_one_per_tick_and_rolls()
    {
        var t = Drums(Parse(Song("PART DRUMS",
            new Note(0, 96),
            new Note(480, 120, 480), new Note(480, 121, 480), new Note(480, 124, 480),
            new Note(1920, 126, 240), new Note(2400, 127, 240))));
        Assert.Equal(new[] { new Phrase(480, 480, 0.5, 1.0) }, t.Fills);
        Assert.Equal(new[] { new Phrase(1920, 240, 2.0, 2.25), new Phrase(2400, 240, 2.5, 2.75, Double: true) }, t.Rolls);
    }

    // ---- vocals and events ----

    [Fact]
    public void Reads_sung_notes_with_lyrics_lyrics_and_phrases()
    {
        var c = Parse(Song("PART VOCALS",
            new Note(0, 105, 960), new Note(0, 60, 240), new Lyric(0, "Hel-"),
            new Note(240, 64, 240), new Lyric(240, "lo"),
            new Lyric(480, "spoken"), new Text(480, "[play]"),
            new Note(1920, 106, 480), new Note(1920, 30), new Note(1920, 96)));
        var v = c.Vocals!;
        Assert.Equal(new[] { new VocalNote(0, 240, 0, 0.25, 60, "Hel-"), new VocalNote(240, 240, 0.25, 0.5, 64, "lo") }, v.Notes);
        Assert.Equal(new[] { new TextEvent(0, 0, "Hel-"), new TextEvent(240, 0.25, "lo"), new TextEvent(480, 0.5, "spoken") }, v.Lyrics);
        Assert.Equal(new[] { new Phrase(0, 960, 0, 1.0), new Phrase(1920, 480, 2.0, 2.5) }, v.Phrases);
        Assert.Empty(c.Tracks);
    }

    [Fact]
    public void Has_no_vocals_for_an_empty_vocals_track()
    {
        Assert.Null(Parse(Song("PART VOCALS", new Note(0, 105, 10))).Vocals);
    }

    [Fact]
    public void Reads_sections_in_both_styles_and_other_events()
    {
        var c = Parse(Song("EVENTS",
            new Text(0, "[section Intro]"), new Text(960, "[prc_verse_1]"), new Text(1920, "section_chorus"),
            new Text(2880, "[end]"), new Lyric(2880, "[music_start]")));
        Assert.Equal(new[] { new Section(0, 0, "Intro"), new Section(960, 1.0, "verse_1"), new Section(1920, 2.0, "chorus") }, c.Sections);
        Assert.Equal(new[] { new TextEvent(2880, 3.0, "end"), new TextEvent(2880, 3.0, "music_start") }, c.Events);
    }
}

/// <summary>The same song written as .chart and .mid must parse the same.</summary>
public class SameSongInBothFormatsTests
{
    private const string Chart = """
        [Song]
        {
          Resolution = 480
        }
        [SyncTrack]
        {
          0 = TS 4
          0 = B 120000
          1920 = B 100000
        }
        [Events]
        {
          0 = E "section Intro"
          1920 = E "section Verse"
        }
        [ExpertSingle]
        {
          0 = N 0 480
          0 = N 1 480
          0 = S 2 1920
          960 = N 2 0
          1080 = N 3 0
          1200 = N 3 0
          1200 = N 5 0
          1920 = N 4 960
          2880 = N 7 0
          3000 = N 0 0
          3000 = N 6 0
        }
        [ExpertDrums]
        {
          0 = N 0 0
          0 = N 2 0
          0 = N 66 0
          480 = N 1 0
          960 = N 3 0
          960 = N 32 0
        }
        """;

    private static readonly byte[] Mid = File(480,
        new Ev[] { new SetTempo(0, 120), new TimeSig(0, 4, 2), new SetTempo(1920, 100) },
        new Ev[] { new Name(0, "EVENTS"), new Text(0, "[section Intro]"), new Text(1920, "[section Verse]") },
        new Ev[]
        {
            new Name(0, "PART GUITAR"), new Text(0, "[ENHANCED_OPENS]"),
            new Note(0, 96, 480), new Note(0, 97, 480), new Note(0, 116, 1920),
            new Note(960, 98), new Note(1080, 99), new Note(1200, 99), new Note(1200, 101),
            new Note(1920, 100, 960), new Note(2880, 95), new Note(3000, 96), new Note(3000, 104),
        },
        new Ev[]
        {
            new Name(0, "PART DRUMS"),
            new Note(0, 96), new Note(0, 98), new Note(480, 97), new Note(960, 99), new Note(960, 111), new Note(960, 95),
        });

    private readonly ParsedChart _chart = Ok(ChartReader.Parse(Chart, new ChartOptions { SustainCutoffThreshold = 160 }));
    private readonly ParsedChart _mid = Ok(MidChartReader.Parse(Mid));

    [Fact]
    public void Has_the_same_guitar_notes()
    {
        var chart = _chart.Tracks[Instrument.Guitar][Difficulty.Expert].Chords;
        var mid = _mid.Tracks[Instrument.Guitar][Difficulty.Expert].Chords;
        Assert.Equal(Summary(chart), Summary(mid));
        Assert.Equal(chart.Select(c => (c.Length, c.Time, c.EndTime, string.Join(",", c.Lengths.OrderBy(l => l.Key)))),
            mid.Select(c => (c.Length, c.Time, c.EndTime, string.Join(",", c.Lengths.OrderBy(l => l.Key)))));
        Assert.Equal(new[]
        {
            "0 Green+Red Strum", "960 Yellow Strum", "1080 Blue Hopo", "1200 Blue Hopo",
            "1920 Orange Strum", "2880 Open Strum", "3000 Green Tap",
        }, Summary(mid));
    }

    [Fact]
    public void Has_the_same_drums()
    {
        var chart = _chart.Tracks[Instrument.Drums][Difficulty.Expert];
        var mid = _mid.Tracks[Instrument.Drums][Difficulty.Expert];
        Assert.Equal(chart.DrumNotes, mid.DrumNotes);
        Assert.Equal((chart.Pro, chart.FiveLane), (mid.Pro, mid.FiveLane));
    }

    [Fact]
    public void Has_the_same_timing_sections_and_star_power()
    {
        Assert.Equal(_chart.Tempos.Count, _mid.Tempos.Count);
        for (var i = 0; i < _mid.Tempos.Count; i++)
        {
            Assert.Equal(_chart.Tempos[i].Tick, _mid.Tempos[i].Tick);
            Close(_chart.Tempos[i].Time, _mid.Tempos[i].Time);
            Close(_chart.Tempos[i].Bpm, _mid.Tempos[i].Bpm);
        }

        Assert.Equal(_chart.TimeSignatures, _mid.TimeSignatures);
        Assert.Equal(_chart.Sections, _mid.Sections);
        Assert.Equal(_chart.Tracks[Instrument.Guitar][Difficulty.Expert].StarPower, _mid.Tracks[Instrument.Guitar][Difficulty.Expert].StarPower);
    }
}
