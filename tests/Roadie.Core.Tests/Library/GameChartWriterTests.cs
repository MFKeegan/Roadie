using Roadie.Charts;
using Roadie.Library;
using Roadie.Tests.Charts;
using Roadie.Tests.Support;

namespace Roadie.Tests.Library;

public class GameChartWriterTests
{
    private const int Expert = 3;

    private static readonly string[] Tempo120 = { "0 = TS 4", "0 = B 120000" };

    private static GameChart Write(string[] sync, double offsetMs, ChartOptions? options, params (string Name, string[] Lines)[] tracks)
    {
        var text = ChartReaderTests.ChartText(new[] { ("Song", new[] { "Resolution = 192" }), ("SyncTrack", sync) }.Concat(tracks).ToArray());
        var chart = ChartTestHelpers.Ok(ChartReader.Parse(text, options));
        chart.OffsetMs = offsetMs;
        return GameChart.Read(GameChartWriter.Write(chart));
    }

    private static GameChart Write(params (string Name, string[] Lines)[] tracks) => Write(Tempo120, 0, null, tracks);

    [Fact]
    public void Writes_notes_with_their_times_frets_and_sustains()
    {
        // 192 ticks at 120 BPM is half a second.
        var c = Write(("ExpertSingle", new[] { "0 = N 0 0", "192 = N 1 192", "192 = N 2 192", "768 = N 7 0" }));
        Assert.Equal(192, c.Resolution);
        Assert.Equal(new[]
        {
            new GameChart.FretNote(0, 2, 0, 0),
            new GameChart.FretNote(500_000, 4 | 8, 0, 500_000),
            new GameChart.FretNote(2_000_000, 1, 0, 0),
        }, c.Lead!.Notes[Expert]);
        Assert.All(c.Lead.Notes.Take(3), Assert.Empty);
        Assert.Equal((0, (int)GameStem.Guitar), Assert.Single(c.Lead.Stems));
        Assert.Null(c.Rhythm);
        Assert.Null(c.Drums);
        Assert.True(c.End > 2_000_000);
    }

    [Fact]
    public void Splits_a_chord_whose_frets_are_held_for_different_times()
    {
        var c = Write(("ExpertSingle", new[] { "0 = N 0 96", "0 = N 1 384" }));
        Assert.Equal(new[] { new GameChart.FretNote(0, 2, 0, 250_000), new GameChart.FretNote(0, 4, 0, 1_000_000) }, c.Lead!.Notes[Expert]);
    }

    [Fact]
    public void Marks_hopos_and_taps()
    {
        var c = Write(("ExpertSingle", new[] { "0 = N 0 0", "48 = N 1 0", "480 = N 2 0", "480 = N 6 0" }));
        Assert.Equal(new[] { 0, 1, 2 }, c.Lead!.Notes[Expert].Select(n => n.Style));
    }

    [Fact]
    public void Puts_every_difficulty_and_the_bass_where_the_game_expects_them()
    {
        var c = Write(
            ("EasySingle", new[] { "0 = N 0 0" }), ("MediumSingle", new[] { "0 = N 1 0" }),
            ("HardSingle", new[] { "0 = N 2 0" }), ("ExpertSingle", new[] { "0 = N 3 0" }), ("ExpertDoubleBass", new[] { "0 = N 4 0" }));
        Assert.Equal(new[] { 2, 4, 8, 16 }, c.Lead!.Notes.Select(n => Assert.Single(n).Lanes));
        Assert.Equal(32, Assert.Single(c.Rhythm!.Notes[Expert]).Lanes);
        Assert.Equal((0, (int)GameStem.Bass), Assert.Single(c.Rhythm.Stems));
    }

    [Fact]
    public void Writes_star_power_and_sections()
    {
        var c = Write(
            ("Events", new[] { "0 = E \"section Intro\"", "384 = E \"section Verse é\"" }),
            ("ExpertSingle", new[] { "0 = N 0 0", "0 = S 2 192", "768 = N 0 0", "768 = S 2 96" }));
        Assert.Equal(new[] { (0L, 500_000L), (2_000_000L, 2_250_000L) }, c.Lead!.Powers);
        Assert.Equal(new[] { (0L, "Intro"), (1_000_000L, "Verse é") }, c.Sections);
    }

    [Fact]
    public void Writes_a_beat_for_every_beat_and_starts_measures_at_time_signatures()
    {
        var c = Write(new[] { "0 = TS 3", "0 = B 120000", "576 = TS 2" }, 0, null, ("ExpertSingle", new[] { "0 = N 0 0", "1152 = N 0 0" }));
        Assert.Equal(new[] { 0, 1, 1, 0, 1, 0, 1 }, c.Beats.Take(7).Select(b => b.Type));
        Assert.Equal(new[] { 0L, 500_000, 1_000_000, 1_500_000 }, c.Beats.Take(4).Select(b => b.Time));
        Assert.Equal(new[] { (0L, 3, 2), (576L, 2, 2) }, c.Signatures);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(700)]
    [InlineData(35)]
    [InlineData(-300)]
    [InlineData(-1200)]
    public void Keeps_ticks_and_times_together_when_the_song_has_an_offset(double offset)
    {
        var sync = new[] { "0 = TS 4", "0 = B 120000", "384 = B 90000", "768 = B 200000" };
        var c = Write(sync, offset, null, ("ExpertSingle", new[] { "768 = N 0 0", "1536 = N 1 0" }));
        var times = c.Lead!.Notes[Expert].Select(n => n.Time).ToList();

        // 2 beats at 120 and 2 at 90, then 4 more at 200.
        var first = 1_000_000 + 2 * 60_000_000 / 90.0 + offset * 1000;
        Assert.InRange(times[0], first - 5, first + 5);
        Assert.InRange(times[1], first + 1_200_000 - 5, first + 1_200_000 + 5);

        // The tempo change on the first note has to land on it. A tick is about 2.6 ms.
        var change = c.TimeOf(c.Tempos[^1].Tick);
        Assert.InRange(change, times[0] - 3500, times[0] + 3500);
        Assert.Equal(0, c.Tempos[0].Tick);
    }

    [Fact]
    public void Drops_notes_an_offset_moves_before_the_start()
    {
        var c = Write(Tempo120, -600, null, ("ExpertSingle", new[] { "0 = N 0 0", "192 = N 1 0", "384 = N 2 0" }));
        Assert.Equal(new GameChart.FretNote(400_000, 8, 0, 0), Assert.Single(c.Lead!.Notes[Expert]));
    }

    [Fact]
    public void Writes_pro_drums_with_cymbals_dynamics_and_double_kicks()
    {
        var c = Write(("ExpertDrums", new[]
        {
            "0 = N 0 0", "0 = N 1 0", "0 = N 34 0", "192 = N 2 0", "192 = N 66 0", "384 = N 3 0", "384 = N 42 0", "576 = N 32 0", "768 = N 4 0",
        }));
        Assert.Equal(new[]
        {
            new GameChart.DrumHit(0, 1 | 2, 1),
            new GameChart.DrumHit(500_000, 32, 0),
            new GameChart.DrumHit(1_000_000, 8, 64),
            new GameChart.DrumHit(1_500_000, 1, 0),
            new GameChart.DrumHit(2_000_000, 16, 0),
        }, c.Drums!.Hits[Expert]);
        Assert.Equal(1_500_000, Assert.Single(c.Drums.DoubleKicks));
    }

    [Fact]
    public void Moves_five_lane_drums_onto_the_games_pads_and_cymbals()
    {
        var c = Write(Tempo120, 0, new ChartOptions { FiveLaneDrums = true }, ("ExpertDrums", new[]
        {
            "0 = N 2 0", "192 = N 3 0", "384 = N 4 0", "576 = N 5 0", "768 = N 4 0", "768 = N 5 0",
        }));
        Assert.Equal(new[] { 32, 8, 128, 16, 16 | 64 }, c.Drums!.Hits[Expert].Select(h => h.Lanes));
    }

    [Fact]
    public void Leaves_out_parts_the_game_has_no_instrument_for()
    {
        var c = Write(("ExpertKeyboard", new[] { "0 = N 0 0" }), ("ExpertDoubleRhythm", new[] { "0 = N 0 0" }));
        Assert.Null(c.Lead);
        Assert.NotNull(c.Rhythm);
    }

    [Fact]
    public void Leaves_out_what_comes_after_a_gap_too_long_to_store()
    {
        // 921600 ticks is 40 minutes at 120 BPM.
        var c = Write(
            ("Events", new[] { "0 = E \"section A\"", "921600 = E \"section B\"" }),
            ("ExpertSingle", new[] { "0 = N 0 0", "460800 = N 1 0", "921600 = N 2 0", "921600 = S 2 192" }));
        Assert.Equal(3, c.Lead!.Notes[Expert].Count);
        Assert.Empty(c.Lead.Powers);
        Assert.Equal("A", Assert.Single(c.Sections).Name);
    }

    [Fact]
    public void Ignores_a_stray_note_hours_after_the_song()
    {
        var c = Write(("ExpertSingle", new[] { "0 = N 0 0", "192 = N 0 0" }), ("EasySingle", new[] { "2864326400 = N 0 0" }));
        Assert.InRange(c.End, 500_000, 10_000_000);
        Assert.True(c.Beats.Count < 20);
        Assert.Empty(c.Lead!.Notes[0]);
    }
}
