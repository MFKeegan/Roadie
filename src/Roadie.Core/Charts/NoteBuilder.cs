namespace Roadie.Charts;

/// <summary>A note as a format reader sees it, before grouping and timing.</summary>
internal readonly record struct LaneNote(long Tick, Lane Lane, long Length);

internal readonly record struct RawDrumNote(long Tick, DrumLane Lane, bool Cymbal, bool Accent, bool Ghost, bool DoubleKick);

/// <summary>A tick range: [Tick, Tick + Length). A zero-length range covers its own tick.</summary>
internal readonly record struct TickRange(long Tick, long Length, bool Double = false);

internal sealed class FretOptions
{
    public FretOptions(TempoMap timing) => Timing = timing;

    public TempoMap Timing { get; }

    public double HopoThreshold { get; init; }

    /// <summary>Sustains this short or shorter become 0.</summary>
    public double? SustainCutoff { get; init; }

    /// <summary>.chart's "forced" flag: toggles strum/HOPO.</summary>
    public ISet<long>? Flip { get; init; }

    /// <summary>.mid's force markers: true = HOPO, false = strum.</summary>
    public IDictionary<long, bool>? Force { get; init; }

    public ISet<long>? Tap { get; init; }

    /// <summary>Ticks whose notes all become one open note.</summary>
    public ISet<long>? OpenTicks { get; init; }
}

/// <summary>Builds the note lists both chart formats share: groups chords, works out
/// strum/HOPO/tap, and times notes and phrases.</summary>
internal static class NoteBuilder
{
    public static readonly Difficulty[] Difficulties = { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert };

    /// <summary>Sorted, de-duplicated ticks of a note list.</summary>
    public static long[] Ticks(IEnumerable<long> ticks) => ticks.Distinct().OrderBy(t => t).ToArray();

    /// <summary>Calls <paramref name="action"/> for each tick in sorted <paramref name="ticks"/>
    /// that falls in any of the ranges.</summary>
    public static void Mark(long[] ticks, IEnumerable<TickRange> ranges, Action<long> action)
    {
        foreach (var r in ranges)
        {
            var stop = r.Tick + Math.Max(r.Length, 1);
            var i = LowerBound(ticks, r.Tick);
            while (i < ticks.Length && ticks[i] < stop)
            {
                action(ticks[i]);
                i++;
            }
        }
    }

    /// <summary>Times phrases, sorted by tick (stable). Negative lengths become 0.</summary>
    public static IReadOnlyList<Phrase> Phrases(IEnumerable<TickRange> list, TempoMap timing) =>
        list.Select(p =>
            {
                var length = Math.Max(p.Length, 0);
                return new Phrase(p.Tick, length, timing.Time(p.Tick), timing.Time(p.Tick + length), p.Double);
            })
            .OrderBy(p => p.Tick)
            .ToList();

    public static IReadOnlyList<Chord> BuildFret(IEnumerable<LaneNote> notes, FretOptions opts)
    {
        var byTick = new Dictionary<long, Dictionary<Lane, long>>();
        foreach (var n in notes)
        {
            if (!byTick.TryGetValue(n.Tick, out var lengths))
            {
                lengths = new Dictionary<Lane, long>();
                byTick[n.Tick] = lengths;
            }

            long length = Math.Max(n.Length, 0);
            if (opts.SustainCutoff is { } cutoff && length <= cutoff)
            {
                length = 0;
            }

            var lane = opts.OpenTicks?.Contains(n.Tick) == true ? Lane.Open : n.Lane;
            lengths[lane] = lengths.TryGetValue(lane, out var existing) ? Math.Max(existing, length) : length;
        }

        var result = new List<Chord>(byTick.Count);
        Dictionary<Lane, long>? prev = null;
        long prevTick = 0;
        foreach (var tick in byTick.Keys.OrderBy(t => t))
        {
            var lengths = byTick[tick];
            var lanes = lengths.Keys.OrderBy(l => l).ToArray();
            var longest = lengths.Values.Max();

            // A single note is a natural HOPO when it comes soon after a note or
            // chord that doesn't include its fret.
            var hopo = lanes.Length == 1 && prev != null && tick - prevTick <= opts.HopoThreshold && !prev.ContainsKey(lanes[0]);
            if (opts.Flip?.Contains(tick) == true)
            {
                hopo = !hopo;
            }

            if (opts.Force != null && opts.Force.TryGetValue(tick, out var forced))
            {
                hopo = forced;
            }

            var type = hopo ? NoteType.Hopo : NoteType.Strum;
            if (opts.Tap?.Contains(tick) == true)
            {
                type = NoteType.Tap;
            }

            result.Add(new Chord(tick, opts.Timing.Time(tick), lanes, lengths, longest, opts.Timing.Time(tick + longest), type));
            prev = lengths;
            prevTick = tick;
        }

        return result;
    }

    /// <summary>Notes on the same tick and lane are merged. Sorted by tick, then lane.</summary>
    public static IReadOnlyList<DrumNote> BuildDrums(IEnumerable<RawDrumNote> notes, TempoMap timing)
    {
        var merged = new Dictionary<(long, DrumLane), RawDrumNote>();
        foreach (var n in notes)
        {
            var key = (n.Tick, n.Lane);
            merged[key] = merged.TryGetValue(key, out var m)
                ? new RawDrumNote(n.Tick, n.Lane, m.Cymbal || n.Cymbal, m.Accent || n.Accent, m.Ghost || n.Ghost, m.DoubleKick || n.DoubleKick)
                : n;
        }

        return merged.Values
            .OrderBy(n => n.Tick)
            .ThenBy(n => n.Lane)
            .Select(n => new DrumNote(n.Tick, timing.Time(n.Tick), n.Lane, n.Cymbal, n.Accent, n.Ghost, n.DoubleKick))
            .ToList();
    }

    /// <summary>Vocal phrases from start/end markers in order. A start also ends the phrase
    /// before it; a phrase still open at the end runs to <paramref name="lastTick"/>.</summary>
    public static List<TickRange> PhrasesFromMarkers(IEnumerable<(long Tick, bool Start)> markers, long lastTick)
    {
        var result = new List<TickRange>();
        long? start = null;
        foreach (var (tick, isStart) in markers)
        {
            if (start is { } s)
            {
                result.Add(new TickRange(s, tick - s));
                start = null;
            }

            if (isStart)
            {
                start = tick;
            }
        }

        if (start is { } open)
        {
            result.Add(new TickRange(open, Math.Max(lastTick - open, 0)));
        }

        return result;
    }

    private static int LowerBound(long[] sorted, long value)
    {
        int lo = 0, hi = sorted.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (sorted[mid] < value)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}
