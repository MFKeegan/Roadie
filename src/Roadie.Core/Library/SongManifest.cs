using System.Text.Json;
using Roadie.Songs;

namespace Roadie.Library;

/// <summary>Describes custom songs the way the game's own song list does, as JSON the game
/// turns into song list entries.</summary>
public static class SongManifest
{
    private const long PreviewMs = 30_000;

    /// <summary>Over a whole song, gaps included, this many is as hard as it gets.</summary>
    private const double HardestNotesPerSecond = 9;

    /// <param name="gameGenres">The genres of the game's own songs. The game forgets them if
    /// they aren't listed again.</param>
    public static string Write(IEnumerable<LibrarySong> songs, IEnumerable<string> gameGenres)
    {
        var genres = new GenreNames(gameGenres);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteNumber("Source", 0);
            json.WriteStartObject("Songs");
            foreach (var s in songs)
            {
                WriteSong(json, s, genres);
            }

            json.WriteEndObject();

            // A song whose genre isn't in here is never shown.
            json.WriteStartObject("Genres");
            foreach (var genre in genres.All)
            {
                json.WriteStartArray(genre);
                json.WriteEndArray();
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteSong(Utf8JsonWriter json, LibrarySong entry, GenreNames genres)
    {
        var (_, song, details) = entry;
        var length = (long)Math.Max(song.LengthMs ?? 0, details.LengthMs);
        json.WriteStartObject(entry.GameId);

        json.WriteStartObject("Song");
        json.WriteString("Name", Plain(song.Name));
        Strings(json, "Artist", Plain(song.Artist));
        json.WriteString("Album", Plain(song.Album ?? ""));
        Strings(json, "Genre", genres.Name(Plain(song.Genre ?? "")));
        json.WriteNumber("Year", song.Year ?? 0);
        json.WriteNumber("SongLength", length);
        json.WriteStartArray("BPM");
        json.WriteNumberValue(Math.Round(details.MinBpm, 2));
        if (details.MaxBpm - details.MinBpm >= 1)
        {
            json.WriteNumberValue(Math.Round(details.MaxBpm, 2));
        }

        json.WriteEndArray();
        json.WriteEndObject();

        json.WriteStartObject("Chart");
        Strings(json, "Author", Plain(song.Charter ?? "") is { Length: > 0 } c ? c : "Unknown");
        var preview = PreviewStart(song, length);
        json.WriteNumber("PreviewStart", preview);
        json.WriteNumber("PreviewEnd", Math.Min(length, preview + PreviewMs));
        json.WriteEndObject();

        var lead = Rating(song, "guitar", details.Lead, length);
        var rhythm = Rating(song, "bass", details.Rhythm, length);
        var drums = Rating(song, "drums", details.Drums, length);
        json.WriteStartObject("Difficulty");
        json.WriteNumber("Band", Math.Max(lead, Math.Max(rhythm, drums)));
        Part(json, "LeadGuitar", details.Lead, lead);
        Part(json, "RhythmGuitar", details.Rhythm, rhythm);
        Part(json, "Drums", details.Drums, drums);
        Part(json, "ProDrums", details.Drums, drums);
        json.WriteEndObject();

        json.WriteEndObject();
    }

    private static uint PreviewStart(Song song, long length)
    {
        // Without one (song.ini uses -1), a third of the way in is usually past the intro.
        var start = song.PreviewStartMs is >= 0 and var p ? p : length / 3.0;
        return (uint)Math.Clamp(start, 0, Math.Max(0, length - 1000));
    }

    /// <summary>From 0 to 7, like the game's: song.ini's difficulty (0 to 6), or a guess from
    /// how many notes there are a second.</summary>
    private static double Rating(Song song, string name, PartDetails part, long lengthMs)
    {
        if (song.Difficulty.TryGetValue(name, out var d) && d >= 0)
        {
            return Math.Round(Math.Min(d, 6) * 7 / 6, 2);
        }

        var notes = Math.Max(Math.Max(part.Easy, part.Medium), Math.Max(part.Hard, part.Expert));
        return lengthMs > 0 ? Math.Round(Math.Min(7, notes * 1000.0 / lengthMs * 7 / HardestNotesPerSecond), 2) : 0;
    }

    /// <summary>The game shows a difficulty as playable when it has a rating.</summary>
    private static void Part(Utf8JsonWriter json, string name, PartDetails part, double rating)
    {
        json.WriteStartObject(name);
        foreach (var (difficulty, notes) in new[] { ("Expert", part.Expert), ("Hard", part.Hard), ("Medium", part.Medium), ("Easy", part.Easy) })
        {
            if (notes > 0)
            {
                json.WriteStartObject(difficulty);
                json.WriteNumber("Rating", rating);
                json.WriteEndObject();
            }
        }

        json.WriteEndObject();
    }

    private static void Strings(Utf8JsonWriter json, string name, string value)
    {
        json.WriteStartArray(name);
        json.WriteStringValue(value);
        json.WriteEndArray();
    }

    /// <summary>Song names can have color tags, like &lt;color=#FF0000&gt;, that the song list
    /// would sort and search by.</summary>
    private static string Plain(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, "</?(color|b|i|size|sup|sub|u|s)\\b[^<>]*>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
}
