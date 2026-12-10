namespace Roadie.Library;

/// <summary>The game's audio stems, by the names its song event uses. The values are the
/// game's own numbers for them.</summary>
public enum GameStem : byte
{
    BackingTrack = 0,
    Guitar = 1,
    Bass = 2,
    Rhythm = 3,
    Keys = 4,
    Drums = 5,
    Vocals = 6,
}

/// <summary>Sorts a song's audio files into the game's stems.</summary>
public static class SongStems
{
    private static readonly (string File, GameStem Stem)[] Map =
    {
        ("song", GameStem.BackingTrack),
        ("guitar", GameStem.Guitar),
        ("bass", GameStem.Bass),
        ("rhythm", GameStem.Rhythm),
        ("keys", GameStem.Keys),
        ("drums", GameStem.Drums),
        ("drums_1", GameStem.Drums),
        ("drums_2", GameStem.Drums),
        ("drums_3", GameStem.Drums),
        ("drums_4", GameStem.Drums),
        ("vocals", GameStem.Vocals),
        ("vocals_1", GameStem.Vocals),
        ("vocals_2", GameStem.Vocals),
    };

    /// <summary>The files to play for each stem; more than one is mixed together. Split
    /// drums or vocals are used instead of a whole drums or vocals file, never with it.
    /// The crowd track is left out, and so are .opus files (the game's audio engine can't
    /// open them).</summary>
    public static IReadOnlyDictionary<GameStem, IReadOnlyList<string>> For(IReadOnlyDictionary<string, string> audio)
    {
        var stems = new SortedDictionary<GameStem, IReadOnlyList<string>>();
        foreach (var group in Map.Where(m => audio.TryGetValue(m.File, out var p) && Playable(p)).GroupBy(m => m.Stem))
        {
            var split = group.Where(m => m.File.Contains('_')).ToList();
            stems[group.Key] = (split.Count > 0 ? split : group.ToList()).Select(m => audio[m.File]).ToList();
        }

        return stems;
    }

    /// <summary>The stem the rhythm guitar part is heard on. Without a bass file, the
    /// rhythm file holds the bass.</summary>
    public static GameStem ForRhythm(IReadOnlyDictionary<string, string> audio) =>
        !audio.ContainsKey("bass") && audio.ContainsKey("rhythm") ? GameStem.Rhythm : GameStem.Bass;

    private static bool Playable(string path) => !path.EndsWith(".opus", StringComparison.OrdinalIgnoreCase);
}
