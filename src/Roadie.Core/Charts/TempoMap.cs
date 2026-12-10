namespace Roadie.Charts;

/// <summary>Converts chart ticks to seconds from the start of the chart.</summary>
public sealed class TempoMap
{
    public const double DefaultBpm = 120;

    private readonly Tempo[] _tempos;

    /// <param name="resolution">Ticks per beat (quarter note).</param>
    /// <param name="changes">Tempo changes in any order. Of two changes on the same tick,
    /// the later one in the list wins. Without a change at tick 0 the chart starts at
    /// <see cref="DefaultBpm"/>. Changes with a negative tick or a BPM of 0 or less are ignored.</param>
    public TempoMap(int resolution, IEnumerable<(long Tick, double Bpm)> changes)
    {
        Resolution = resolution;
        var ordered = changes
            .Select((c, i) => (c.Tick, c.Bpm, Index: i))
            .Where(c => c.Bpm > 0 && c.Tick >= 0 && !double.IsNaN(c.Bpm) && !double.IsInfinity(c.Bpm))
            .OrderBy(c => c.Tick)
            .ThenBy(c => c.Index);

        var map = new List<(long Tick, double Bpm)>();
        foreach (var c in ordered)
        {
            if (map.Count > 0 && map[^1].Tick == c.Tick)
            {
                map[^1] = (c.Tick, c.Bpm);
            }
            else
            {
                map.Add((c.Tick, c.Bpm));
            }
        }

        if (map.Count == 0 || map[0].Tick > 0)
        {
            map.Insert(0, (0, DefaultBpm));
        }

        _tempos = new Tempo[map.Count];
        double time = 0;
        for (var i = 0; i < map.Count; i++)
        {
            if (i > 0)
            {
                time += SecondsFor(map[i].Tick - map[i - 1].Tick, map[i - 1].Bpm);
            }

            _tempos[i] = new Tempo(map[i].Tick, map[i].Bpm, time);
        }
    }

    public int Resolution { get; }

    public IReadOnlyList<Tempo> Tempos => _tempos;

    /// <summary>Seconds at <paramref name="tick"/>.</summary>
    public double Time(long tick)
    {
        int lo = 0, hi = _tempos.Length - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (_tempos[mid].Tick <= tick)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        var seg = _tempos[lo];
        return seg.Time + SecondsFor(tick - seg.Tick, seg.Bpm);
    }

    /// <summary>Time signatures with their times, sorted by tick.</summary>
    public IReadOnlyList<TimeSignature> TimeSignatures(IEnumerable<(long Tick, int Numerator, int Denominator)> list) =>
        list.Select(ts => new TimeSignature(ts.Tick, ts.Numerator, ts.Denominator, Time(ts.Tick)))
            .OrderBy(ts => ts.Tick)
            .ToList();

    private double SecondsFor(long ticks, double bpm) => (double)ticks / Resolution * 60 / bpm;
}
