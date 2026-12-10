namespace Roadie.Library;

/// <summary>Adds audio files together, for stems made of several files (drums_1 to drums_4).</summary>
public static class StemMixer
{
    /// <summary>Adds <paramref name="data"/> to <paramref name="target"/>, up to the shorter
    /// one's end. Mono goes to every channel; channels the target doesn't have are left out.</summary>
    public static void Add(Span<short> target, int targetChannels, ReadOnlySpan<short> data, int channels)
    {
        var frames = Math.Min(target.Length / targetChannels, data.Length / channels);
        for (var i = 0; i < frames; i++)
        {
            for (var c = 0; c < targetChannels; c++)
            {
                if (channels == 1 || c < channels)
                {
                    ref var t = ref target[(i * targetChannels) + c];
                    t = (short)Math.Clamp(t + data[(i * channels) + (channels == 1 ? 0 : c)], short.MinValue, short.MaxValue);
                }
            }
        }
    }
}
