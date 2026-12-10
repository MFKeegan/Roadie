using Roadie.Charts;
using static Roadie.Tests.Charts.ChartTestHelpers;

namespace Roadie.Tests.Charts;

public class TempoMapTests
{
    [Fact]
    public void Defaults_to_120_BPM_with_no_tempo_changes()
    {
        var t = new TempoMap(192, Array.Empty<(long, double)>());
        Assert.Equal(0, t.Time(0));
        Close(0.5, t.Time(192));
        Close(0.25, t.Time(96));
    }

    [Fact]
    public void Starts_at_120_BPM_when_the_first_change_is_after_tick_0()
    {
        var t = new TempoMap(100, new[] { (200L, 60.0) });
        Assert.Equal(new Tempo(0, 120, 0), t.Tempos[0]);
        Close(1, t.Time(200));
        Close(2, t.Time(300));
    }

    [Fact]
    public void Adds_up_time_across_tempo_changes()
    {
        var t = new TempoMap(480, new[] { (0L, 120.0), (960L, 60.0), (1440L, 240.0) });
        Close(1, t.Time(960));
        Close(2, t.Time(1440));
        Close(2.25, t.Time(1920));
        Close(2, t.Tempos[2].Time);
    }

    [Fact]
    public void Sorts_changes_and_the_later_of_two_on_one_tick_wins()
    {
        var t = new TempoMap(192, new[] { (192L, 60.0), (0L, 100.0), (0L, 120.0) });
        Assert.Equal(2, t.Tempos.Count);
        Assert.Equal(120, t.Tempos[0].Bpm);
        Close(0.5, t.Time(192));
        Close(1.5, t.Time(384));
    }

    [Fact]
    public void Ignores_zero_negative_and_negative_tick_tempos()
    {
        var t = new TempoMap(192, new[] { (0L, 0.0), (10L, -5.0), (-1L, 90.0), (20L, double.NaN), (30L, double.PositiveInfinity) });
        Assert.Single(t.Tempos);
        Assert.Equal(120, t.Tempos[0].Bpm);
    }

    [Fact]
    public void Finds_the_right_tempo_among_many()
    {
        var t = new TempoMap(192, Enumerable.Range(0, 100).Select(i => ((long)i * 192, 60.0)));
        Close(50, t.Time(192 * 50));
        Close(99.5, t.Time((192 * 99) + 96));
    }

    [Fact]
    public void Times_before_the_chart_starts_are_negative()
    {
        Close(-0.5, new TempoMap(192, Array.Empty<(long, double)>()).Time(-192));
    }

    [Fact]
    public void Times_and_sorts_time_signatures()
    {
        var t = new TempoMap(192, new[] { (0L, 60.0) });
        var ts = t.TimeSignatures(new[] { (768L, 3, 4), (0L, 4, 4) });
        Assert.Equal(new[] { new TimeSignature(0, 4, 4, 0), new TimeSignature(768, 3, 4, 4.0) }, ts);
    }
}
