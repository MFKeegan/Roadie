using Roadie.Charts;

namespace Roadie.Library;

/// <summary>Which of a song's parts the game can play, and on which of its instruments:
/// lead guitar, rhythm guitar (bass and rhythm charts share it) and drums.</summary>
public static class GameParts
{
    /// <summary>The longest wait between two notes the game's charts can store, in seconds
    /// (about 35 minutes).</summary>
    public const double MaxGap = int.MaxValue / 1_000_000.0;

    public static Instrument? Lead(ParsedChart chart) => First(chart, Instrument.Guitar, Instrument.GuitarCoop);

    public static Instrument? Rhythm(ParsedChart chart) => First(chart, Instrument.Bass, Instrument.Rhythm);

    public static Instrument? Drums(ParsedChart chart) => First(chart, Instrument.Drums);

    /// <summary>When the last note ends, in seconds. A note more than <see cref="MaxGap"/> after
    /// the one before is a mistake in the chart, and so is everything after it.</summary>
    public static double LastNoteEnd(ParsedChart chart)
    {
        var notes = chart.Tracks.Values.SelectMany(d => d.Values)
            .SelectMany(t => t.Chords.Select(c => (c.Time, c.EndTime)).Concat(t.DrumNotes.Select(n => (n.Time, EndTime: n.Time))));
        double last = 0;
        foreach (var (time, end) in notes.OrderBy(n => n.Time))
        {
            if (time - last > MaxGap)
            {
                break;
            }

            last = Math.Max(last, end);
        }

        return last;
    }

    private static Instrument? First(ParsedChart chart, params Instrument[] instruments)
    {
        foreach (var i in instruments)
        {
            if (chart.Tracks.TryGetValue(i, out var diffs) && diffs.Values.Any(t => t.NoteCount > 0))
            {
                return i;
            }
        }

        return null;
    }
}
