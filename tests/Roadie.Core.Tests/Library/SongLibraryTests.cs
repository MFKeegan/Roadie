using System.Text.Json;
using Roadie.Library;
using Roadie.Songs;
using Roadie.Tests.Charts;
using Roadie.Tests.Support;

namespace Roadie.Tests.Library;

public class SongLibraryTests
{
    private const string Cache = @"C:\Data\songs.cache";

    private readonly MemoryFileSystem _fs = new MemoryFileSystem().AddDir(@"C:\Data").AddDir(@"C:\Songs");
    private readonly ListLog _log = new();

    private static string Chart(string track = "ExpertSingle", int note = 0) => ChartReaderTests.ChartText(
        ("Song", new[] { "Resolution = 192" }), ("SyncTrack", new[] { "0 = TS 4", "0 = B 120000", "384 = B 150000" }),
        (track, new[] { "0 = N " + note + " 0", "768 = N 0 0" }));

    private void Add(string name, string chart, string ini = "", string audio = "song.ogg") =>
        _fs.AddFile(@"C:\Songs\" + name + @"\song.ini", "[song]\nname = " + name + "\nartist = Band\n" + ini)
            .AddFile(@"C:\Songs\" + name + @"\notes.chart", chart)
            .AddFile(@"C:\Songs\" + name + @"\" + audio);

    private SongLibrary Build() => SongLibrary.Build(_fs, new SongScanner(_fs).Scan(@"C:\Songs").Item1, Cache, _log);

    private JsonElement Manifest(string name)
    {
        var song = Build().Songs.Single(s => s.Song.Name.Contains(name));
        return JsonDocument.Parse(SongManifest.Write(new[] { song }, Array.Empty<string>())).RootElement.GetProperty("Songs").GetProperty(song.GameId);
    }

    [Fact]
    public void Lists_songs_by_an_id_that_only_depends_on_the_chart()
    {
        Add("One", Chart());
        var id = Assert.Single(Build().Songs).GameId;
        Assert.True(LibrarySong.IsCustom(id));
        _fs.Delete(@"C:\Songs\One");
        Add("Moved", Chart());
        var library = Build();
        Assert.Equal(id, Assert.Single(library.Songs).GameId);
        Assert.Equal("Moved", library.Find(id)!.Song.Name);
        Assert.Null(library.Find("something"));
        Assert.False(LibrarySong.IsCustom(null));
    }

    [Fact]
    public void Says_why_a_song_is_left_out()
    {
        Add("A", Chart());
        Add("B", Chart());
        Add("Keys", Chart("ExpertKeyboard"));
        Add("Opus", Chart(note: 1), audio: "song.opus");
        Add("Broken", "nope");
        var library = Build();
        Assert.Equal("A", Assert.Single(library.Songs).Song.Name);
        var reasons = library.Unplayable.ToDictionary(u => u.Song.Name, u => u.Reason);
        Assert.Equal("same chart as another song", reasons["B"]);
        Assert.Equal("no guitar, bass, rhythm or drums part", reasons["Keys"]);
        Assert.Contains(".opus", reasons["Opus"]);
        Assert.Equal(4, reasons.Count);
    }

    [Fact]
    public void Reads_only_new_and_changed_charts_again()
    {
        Add("One", Chart());
        Add("Two", Chart(note: 1));
        var first = Build();
        var songs = new SongScanner(_fs).Scan(@"C:\Songs").Item1;

        var reads = _fs.Reads;
        var second = SongLibrary.Build(_fs, songs, Cache, _log);
        Assert.Equal(reads + 1, _fs.Reads); // the cache
        Assert.Equal(first.Songs.Select(s => (s.GameId, s.Details)), second.Songs.Select(s => (s.GameId, s.Details)));

        _fs.AddFile(@"C:\Songs\Two\notes.chart", Chart(note: 2));
        reads = _fs.Reads;
        var third = SongLibrary.Build(_fs, songs, Cache, _log);
        Assert.Equal(reads + 2, _fs.Reads);
        Assert.NotEqual(second.Songs[1].GameId, third.Songs[1].GameId);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"Version\":0,\"Songs\":{}}")]
    public void Ignores_a_cache_it_cant_use(string cache)
    {
        _fs.AddFile(Cache, cache);
        Add("One", Chart());
        Assert.Single(Build().Songs);
        Assert.NotEqual(cache, _fs.Text(Cache));
    }

    [Fact]
    public void Works_without_being_able_to_save_the_cache()
    {
        _fs.Failures[Cache] = new IOException("disk full");
        Add("One", Chart());
        Assert.Single(Build().Songs);
        Assert.True(_log.Has("disk full"));
    }

    [Fact]
    public void Describes_a_song_for_the_games_song_list()
    {
        Add("One", Chart(), "album = LP\ngenre = Rock\nyear = 1999\ncharter = <color=#FF0000>Me</color>\nsong_length = 200000\npreview_start_time = 5000\ndiff_guitar = 4\n");
        var s = Manifest("One");
        var song = s.GetProperty("Song");
        Assert.Equal("One", song.GetProperty("Name").GetString());
        Assert.Equal("Band", song.GetProperty("Artist")[0].GetString());
        Assert.Equal("LP", song.GetProperty("Album").GetString());
        Assert.Equal("Rock", song.GetProperty("Genre")[0].GetString());
        Assert.Equal(1999, song.GetProperty("Year").GetInt32());
        Assert.Equal(200000, song.GetProperty("SongLength").GetInt64());
        Assert.Equal(new[] { 120.0, 150.0 }, song.GetProperty("BPM").EnumerateArray().Select(b => b.GetDouble()));
        Assert.Equal("Me", s.GetProperty("Chart").GetProperty("Author")[0].GetString());
        Assert.Equal(5000, s.GetProperty("Chart").GetProperty("PreviewStart").GetInt32());
        Assert.Equal(35000, s.GetProperty("Chart").GetProperty("PreviewEnd").GetInt32());
        var lead = s.GetProperty("Difficulty").GetProperty("LeadGuitar");
        Assert.Equal("Expert", Assert.Single(lead.EnumerateObject()).Name);
        Assert.Equal(4.67, lead.GetProperty("Expert").GetProperty("Rating").GetDouble());
        Assert.Empty(s.GetProperty("Difficulty").GetProperty("Drums").EnumerateObject());
    }

    [Fact]
    public void Fills_in_what_song_ini_leaves_out()
    {
        Add("One", Chart(), "preview_start_time = -1\ndiff_guitar = -1\n");
        var s = Manifest("One");
        Assert.Equal(1800, s.GetProperty("Song").GetProperty("SongLength").GetInt64());
        Assert.Equal(600, s.GetProperty("Chart").GetProperty("PreviewStart").GetInt32());
        Assert.NotEqual("", s.GetProperty("Song").GetProperty("Genre")[0].GetString());
        Assert.InRange(s.GetProperty("Difficulty").GetProperty("LeadGuitar").GetProperty("Expert").GetProperty("Rating").GetDouble(), 0, 7);
    }

    [Fact]
    public void Lists_every_genre_once_because_the_game_hides_songs_without_one()
    {
        Add("A", Chart(note: 0), "genre = hip-hop\n");
        Add("B", Chart(note: 1), "genre = Hip Hop\n");
        Add("C", Chart(note: 2), "genre = ROCK\n");
        Add("D", Chart(note: 3));
        Add("E", Chart(note: 4), "genre = ???\n");
        var root = JsonDocument.Parse(SongManifest.Write(Build().Songs, new[] { "Rock", "Pop" })).RootElement;

        var genres = root.GetProperty("Genres").EnumerateObject().Select(g => g.Name).ToList();
        Assert.Equal(new[] { "Hip-hop", "Other", "Pop", "Rock" }, genres.Order(StringComparer.Ordinal));
        var songs = root.GetProperty("Songs").EnumerateObject().Select(s => s.Value.GetProperty("Song"))
            .ToDictionary(s => s.GetProperty("Name").GetString()!, s => s.GetProperty("Genre")[0].GetString()!);
        Assert.Equal(songs["A"], songs["B"]);
        Assert.Equal("Rock", songs["C"]);
        Assert.Equal("Other", songs["D"]);
        Assert.Equal("Other", songs["E"]);
        Assert.All(songs.Values, g => Assert.Contains(g, genres));
    }

    [Theory]
    [InlineData("Électro", "electro")]
    [InlineData("Nu  Metal", "nu metal")]
    [InlineData("Ｒｏｃｋ", "Rock")]
    [InlineData("Schlager Große", "schlager grosse")]
    public void Genres_that_the_game_would_mix_up_become_one(string first, string second)
    {
        var genres = new GenreNames(Array.Empty<string>());
        Assert.Equal(first, genres.Name(first));
        Assert.Equal(first, genres.Name(second));
        Assert.Single(genres.All);
    }

    [Fact]
    public void Broken_genres_are_other() => Assert.Equal("Other", new GenreNames(new[] { "Other" }).Name("\ud800"));
}

public class SongStemsTests
{
    private static Dictionary<string, string> Audio(params string[] files) =>
        files.ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => f);

    [Fact]
    public void Sorts_files_into_the_games_stems()
    {
        var stems = SongStems.For(Audio("song.ogg", "guitar.mp3", "crowd.ogg", "keys.opus", "drums.ogg", "drums_1.ogg", "drums_2.ogg"));
        Assert.Equal(new[] { GameStem.BackingTrack, GameStem.Guitar, GameStem.Drums }, stems.Keys);
        Assert.Equal(new[] { "drums_1.ogg", "drums_2.ogg" }, stems[GameStem.Drums]);
    }

    [Fact]
    public void Plays_rhythm_guitar_on_the_rhythm_file_when_there_is_no_bass()
    {
        Assert.Equal(GameStem.Rhythm, SongStems.ForRhythm(Audio("song.ogg", "rhythm.ogg")));
        Assert.Equal(GameStem.Bass, SongStems.ForRhythm(Audio("song.ogg", "rhythm.ogg", "bass.ogg")));
        Assert.Equal(GameStem.Bass, SongStems.ForRhythm(Audio("song.ogg")));
    }
}
