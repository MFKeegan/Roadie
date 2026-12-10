using Roadie.Charts;

namespace Roadie.Tests.Charts;

internal static class ChartTestHelpers
{
    public const double Tolerance = 1e-9;

    /// <summary>"tick lane+lane type" per chord, like "65 Red Hopo".</summary>
    public static string[] Summary(IEnumerable<Chord> chords) =>
        chords.Select(n => n.Tick + " " + string.Join("+", n.Lanes) + " " + n.Type).ToArray();

    /// <summary>"tick lane flags" per drum note, like "0 Yellow cymbal".</summary>
    public static string[] DrumSummary(Track track) =>
        track.DrumNotes.Select(n =>
        {
            var flags = new List<string>();
            if (n.Cymbal)
            {
                flags.Add("cymbal");
            }

            if (n.Accent)
            {
                flags.Add("accent");
            }

            if (n.Ghost)
            {
                flags.Add("ghost");
            }

            if (n.DoubleKick)
            {
                flags.Add("double_kick");
            }

            return n.Tick + " " + n.Lane + (flags.Count > 0 ? " " + string.Join(",", flags) : string.Empty);
        }).ToArray();

    public static void Close(double expected, double actual) => Assert.Equal(expected, actual, 9);

    public static ParsedChart Ok(Result<ParsedChart> result)
    {
        Assert.True(result.Ok, result.Error);
        return result.Unwrap();
    }
}
