using Roadie.Library;

namespace Roadie.Quickplay;

/// <summary>A custom song's audio files as FMOD sounds, one for each of the game's stems.
/// They're streamed from disk, except for a stem with several files (drums_1 to drums_4):
/// those are decoded and added together first.</summary>
internal sealed class SongSounds : IDisposable
{
    /// <summary>Decoded audio takes about 11 MB a minute, so split stems of a whole album
    /// aren't mixed.</summary>
    private const uint MaxMixedMs = 30 * 60 * 1000;

    private readonly Dictionary<string, IntPtr> _sounds = new(StringComparer.Ordinal);

    /// <summary>The longest file, in milliseconds.</summary>
    public int LengthMs { get; private set; }

    public int Count => _sounds.Count;

    /// <param name="system">FMOD's core system.</param>
    /// <exception cref="InvalidOperationException">No file could be opened.</exception>
    public static SongSounds Open(IntPtr system, IReadOnlyDictionary<GameStem, IReadOnlyList<string>> stems, ILog log)
    {
        var sounds = new SongSounds();
        foreach (var (stem, files) in stems)
        {
            try
            {
                var sound = files.Count == 1 ? OpenFile(system, files[0], Fmod.CreateStream) : OpenMixed(system, files, log);
                sounds._sounds[stem.ToString()] = sound;
                sounds.LengthMs = Math.Max(sounds.LengthMs, (int)Length(sound, Fmod.Milliseconds));
            }
            catch (InvalidOperationException e)
            {
                log.Warn("Playing the song without its " + stem + " audio: " + e.Message);
            }
        }

        return sounds._sounds.Count > 0 ? sounds : throw new InvalidOperationException("none of its audio files can be played");
    }

    /// <summary>The sound for one of the game's stems by name, or zero.</summary>
    public IntPtr Find(string stem) => _sounds.TryGetValue(stem, out var s) ? s : IntPtr.Zero;

    public void Dispose()
    {
        foreach (var sound in _sounds.Values)
        {
            _ = Fmod.ReleaseSound(sound);
        }

        _sounds.Clear();
    }

    private static IntPtr OpenFile(IntPtr system, string path, uint mode)
    {
        Fmod.Check(Fmod.CreateSound(system, Fmod.FileName(path), mode | Fmod.AccurateTime, IntPtr.Zero, out var sound), "opening " + path);
        return sound;
    }

    private static uint Length(IntPtr sound, uint unit)
    {
        Fmod.Check(Fmod.GetLength(sound, out var length, unit), "reading a length");
        return length;
    }

    private static IntPtr OpenMixed(IntPtr system, IReadOnlyList<string> files, ILog log)
    {
        var first = OpenFile(system, files[0], Fmod.CreateStream);
        if (Length(first, Fmod.Milliseconds) > MaxMixedMs)
        {
            log.Warn("Only playing " + files[0] + ", not the files that go with it: the song is too long to mix them");
            return first;
        }

        _ = Fmod.ReleaseSound(first);

        // Decoding is the slow part, so the files are decoded at the same time.
        var decoded = new Decoded?[files.Count];
        Parallel.For(0, files.Count, i =>
        {
            try
            {
                decoded[i] = Decoded.Open(system, files[i]);
            }
            catch (InvalidOperationException e)
            {
                log.Warn("Playing the song without " + files[i] + ": " + e.Message);
            }
        });

        // The others are added to the longest, preferring stereo.
        var sounds = decoded.OfType<Decoded>().OrderByDescending(d => Math.Min(d.Channels, 2)).ThenByDescending(d => d.Frames).ToList();
        if (sounds.Count == 0)
        {
            throw new InvalidOperationException("none of its files can be played");
        }

        foreach (var other in sounds.Skip(1))
        {
            try
            {
                if (other.Frequency != sounds[0].Frequency)
                {
                    log.Warn("Playing the song without " + other.Path + ": its sample rate is different from the others'");
                    continue;
                }

                sounds[0].Add(other);
            }
            catch (InvalidOperationException e)
            {
                log.Warn("Playing the song without " + other.Path + ": " + e.Message);
            }
            finally
            {
                _ = Fmod.ReleaseSound(other.Sound);
            }
        }

        return sounds[0].Sound;
    }

    /// <summary>A file decoded into memory.</summary>
    private sealed record Decoded(IntPtr Sound, string Path, int Channels, int Frequency, uint Bytes)
    {
        public long Frames => Bytes / 2 / Channels;

        public static Decoded Open(IntPtr system, string path)
        {
            var sound = OpenFile(system, path, Fmod.CreateSample);
            try
            {
                Fmod.Check(Fmod.GetFormat(sound, out _, out var format, out var channels, out _), "reading a format");
                Fmod.Check(Fmod.GetDefaults(sound, out var frequency, out _), "reading a frequency");
                return format == Fmod.Pcm16 && channels > 0
                    ? new Decoded(sound, path, channels, (int)frequency, Length(sound, Fmod.Bytes))
                    : throw new InvalidOperationException("its format (" + format + ") can't be mixed");
            }
            catch
            {
                _ = Fmod.ReleaseSound(sound);
                throw;
            }
        }

        public unsafe void Add(Decoded other)
        {
            Fmod.Check(Fmod.Lock(Sound, 0, Bytes, out var to, out var to2, out var toSize, out var toSize2), "mixing");
            try
            {
                Fmod.Check(Fmod.Lock(other.Sound, 0, other.Bytes, out var from, out var from2, out var fromSize, out var fromSize2), "mixing");
                StemMixer.Add(
                    new Span<short>((void*)to, (int)(toSize / 2)), Channels, new ReadOnlySpan<short>((void*)from, (int)(fromSize / 2)), other.Channels);
                _ = Fmod.Unlock(other.Sound, from, from2, fromSize, fromSize2);
            }
            finally
            {
                _ = Fmod.Unlock(Sound, to, to2, toSize, toSize2);
            }
        }
    }
}
