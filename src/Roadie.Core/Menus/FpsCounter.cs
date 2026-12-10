using System.Globalization;

namespace Roadie.Menus;

/// <summary>Works out the frame rate: the average over each half second, so the number can
/// be read.</summary>
public sealed class FpsCounter
{
    private const double Period = 0.5;

    private double? _start;
    private int _frames;

    /// <summary>Like "60 FPS", or null until there's enough to go on.</summary>
    public string? Text { get; private set; }

    /// <summary>Call once a frame.</summary>
    /// <param name="now">Seconds, from any clock that only goes forward.</param>
    public void Frame(double now)
    {
        if (_start is not { } start)
        {
            _start = now;
            return;
        }

        _frames++;
        var elapsed = now - start;
        if (elapsed >= Period)
        {
            Text = Math.Round(_frames / elapsed).ToString(CultureInfo.InvariantCulture) + " FPS";
            _start = now;
            _frames = 0;
        }
    }

    /// <summary>Starts over, for when the counter is turned off.</summary>
    public void Reset()
    {
        _start = null;
        _frames = 0;
        Text = null;
    }
}
