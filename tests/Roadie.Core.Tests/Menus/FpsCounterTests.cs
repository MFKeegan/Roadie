using Roadie.Menus;

namespace Roadie.Tests.Menus;

public class FpsCounterTests
{
    private readonly FpsCounter _counter = new();
    private double _now = 100;

    private void Run(int fps, double seconds)
    {
        for (var i = 0; i < fps * seconds; i++)
        {
            _counter.Frame(_now);
            _now += 1.0 / fps;
        }
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    [InlineData(1000)]
    public void Shows_the_frame_rate(int fps)
    {
        Run(fps, 2);
        Assert.Equal(fps + " FPS", _counter.Text);
    }

    [Fact]
    public void Follows_a_change_in_frame_rate()
    {
        Run(120, 2);
        Run(40, 2);
        Assert.Equal("40 FPS", _counter.Text);
    }

    [Fact]
    public void Shows_nothing_until_it_knows_and_after_a_reset()
    {
        Run(60, 0.25);
        Assert.Null(_counter.Text);
        Run(60, 1);
        Assert.NotNull(_counter.Text);

        _counter.Reset();
        Assert.Null(_counter.Text);
        _now += 60; // the time it was off doesn't count
        Run(60, 1);
        Assert.Equal("60 FPS", _counter.Text);
    }
}
