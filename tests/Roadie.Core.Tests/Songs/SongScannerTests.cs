using Roadie.Songs;
using Roadie.Tests.Support;

namespace Roadie.Tests.Songs;

public class SongScannerTests
{
    private const string Root = @"D:\Songs";
    private static readonly string[] SongFiles = { "song.ini", "notes.mid", "song.ogg" };

    private readonly MemoryFileSystem _fs = new MemoryFileSystem().AddDir(Root);

    private void Add(string folder, string[] files, string ini = "[song]\nname = Name\nartist = Artist\n")
    {
        _fs.AddDir(Root + "\\" + folder);
        foreach (var f in files)
        {
            _fs.AddFile(Root + "\\" + folder + "\\" + f, f == "song.ini" ? ini : string.Empty);
        }
    }

    private (List<Song> Songs, List<SongProblem> Problems) Scan() => new SongScanner(_fs).Scan(Root);

    [Fact]
    public void Returns_empty_lists_for_an_empty_folder()
    {
        var (songs, problems) = Scan();
        Assert.Empty(songs);
        Assert.Empty(problems);
    }

    [Fact]
    public void Ignores_loose_files_in_the_songs_folder()
    {
        _fs.AddFile(Root + @"\README.txt", "hi");
        var (songs, problems) = Scan();
        Assert.Empty(songs);
        Assert.Empty(problems);
    }

    [Fact]
    public void Splits_valid_songs_from_problems()
    {
        Add("Good", SongFiles);
        Add("Bad", new[] { "song.ini", "song.ogg" });
        var (songs, problems) = Scan();
        Assert.Equal("Good", Assert.Single(songs).Id);
        Assert.Equal(new[] { new SongProblem("Bad", "missing chart (notes.mid or notes.chart)") }, problems);
    }

    [Fact]
    public void Sorts_songs_by_artist_then_name_ignoring_case()
    {
        Add("s1", SongFiles, "[song]\nartist=beta\nname=Zed\n");
        Add("s2", SongFiles, "[song]\nartist=Alpha\nname=b-side\n");
        Add("s3", SongFiles, "[song]\nartist=alpha\nname=A-side\n");
        Add("s4", SongFiles, "[song]\nartist=Gamma\nname=mid\n");
        Assert.Equal(new[] { "s3", "s2", "s1", "s4" }, Scan().Songs.Select(s => s.Id));
    }

    [Fact]
    public void Orders_songs_with_the_same_artist_and_name_by_id()
    {
        Add("b", SongFiles);
        Add("a", SongFiles);
        Assert.Equal(new[] { "a", "b" }, Scan().Songs.Select(s => s.Id));
    }

    [Fact]
    public void Reports_a_folder_that_throws_instead_of_stopping_the_scan()
    {
        Add("Good", SongFiles);
        Add("Boom", SongFiles);
        _fs.Failures[Root + @"\Boom"] = new InvalidOperationException("kaboom");
        var (songs, problems) = Scan();
        Assert.Single(songs);
        Assert.Equal("Boom", problems[0].Folder);
        Assert.Equal("unexpected error: kaboom", problems[0].Reason);
    }

    [Fact]
    public void Sorts_problems_by_folder_name()
    {
        Add("c", new[] { "song.ogg" });
        Add("a", new[] { "song.ogg" });
        Add("b", new[] { "song.ogg" });
        Assert.Equal(new[] { "a", "b", "c" }, Scan().Problems.Select(p => p.Folder));
    }

    [Fact]
    public void Records_each_songs_folder() => AddAndCheckFolder();

    private void AddAndCheckFolder()
    {
        Add("Good", SongFiles);
        Assert.Equal(Root + @"\Good", Scan().Songs[0].Folder);
    }

    [Fact]
    public void Lets_the_caller_see_a_songs_folder_that_cant_be_listed()
    {
        _fs.Failures[Root] = new UnauthorizedAccessException("denied");
        Assert.Throws<UnauthorizedAccessException>(() => Scan());
    }

    // ---- song packs ----

    [Fact]
    public void Finds_songs_nested_in_pack_folders_with_path_ids()
    {
        _fs.AddFile(Root + @"\Pack\cover.png");
        Add(@"Pack\Tier 1\Song", SongFiles);
        Add(@"Pack\Other", SongFiles);
        Add("Top", SongFiles);
        var (songs, problems) = Scan();
        Assert.Equal(new[] { "Pack/Other", "Pack/Tier 1/Song", "Top" }, songs.Select(s => s.Id).OrderBy(s => s, StringComparer.Ordinal));
        Assert.Empty(problems);
    }

    [Fact]
    public void Treats_a_folder_with_song_files_as_a_song_even_if_it_has_subfolders()
    {
        Add("Song", SongFiles);
        Add(@"Song\Stems", SongFiles);
        Assert.Equal("Song", Assert.Single(Scan().Songs).Id);
    }

    [Fact]
    public void Reports_a_broken_song_inside_a_pack_by_its_path()
    {
        Add(@"Pack\Bad", new[] { "song.ini", "song.ogg" });
        Assert.Equal(new[] { new SongProblem("Pack/Bad", "missing chart (notes.mid or notes.chart)") }, Scan().Problems);
    }

    [Fact]
    public void Skips_folders_with_nothing_song_like_like_artwork_and_videos()
    {
        Add(@"Pack\Highways", new[] { "blue.png", "red.png" });
        Add(@"Pack\Video", new[] { "video.webm" });
        Add("Empty", Array.Empty<string>());
        var (songs, problems) = Scan();
        Assert.Empty(songs);
        Assert.Empty(problems);
    }

    [Fact]
    public void Reports_a_folder_with_audio_but_no_song_ini_or_chart()
    {
        Add(@"Pack\Half", new[] { "guitar.ogg", "cover.png" });
        Assert.Equal(new[] { new SongProblem("Pack/Half", "missing song.ini") }, Scan().Problems);
    }

    [Fact]
    public void Skips_a_pack_folder_that_cant_be_listed()
    {
        Add(@"Pack\Locked\Song", SongFiles);
        Add("Good", SongFiles);
        _fs.Failures[Root + @"\Pack\Locked"] = new UnauthorizedAccessException("denied");
        var (songs, problems) = Scan();
        Assert.Equal("Good", Assert.Single(songs).Id);
        Assert.Equal("Pack/Locked", Assert.Single(problems).Folder);
    }

    [Fact]
    public void Stops_at_MaxDepth_folders_deep()
    {
        var path = string.Join("\\", Enumerable.Range(1, SongScanner.MaxDepth + 1).Select(i => "d" + i));
        Add(path + @"\Song", SongFiles);
        var (songs, problems) = Scan();
        Assert.Empty(songs);
        Assert.Contains("nested too deeply", problems[0].Reason, StringComparison.Ordinal);
        Assert.Equal(SongScanner.MaxDepth - 1, problems[0].Folder.Count(c => c == '/'));
    }

    [Fact]
    public void Finds_a_song_exactly_MaxDepth_folders_deep()
    {
        var path = string.Join("\\", Enumerable.Range(1, SongScanner.MaxDepth - 1).Select(i => "d" + i));
        Add(path + @"\Song", SongFiles);
        Assert.Single(Scan().Songs);
    }

    [Fact]
    public void Goes_as_deep_as_the_docs_promise()
    {
        // docs/song-format.md: "up to 8 folders deep", counting the song's own folder
        Add(@"1\2\3\4\5\6\7\Song", SongFiles);
        Add(@"a\b\c\d\e\f\g\h\Song", SongFiles);
        var (songs, problems) = Scan();
        Assert.Equal("1/2/3/4/5/6/7/Song", Assert.Single(songs).Id);
        Assert.Equal("a/b/c/d/e/f/g/h", Assert.Single(problems).Folder);
    }

    [Fact]
    public void Scans_a_real_folder_with_non_ASCII_names()
    {
        var dir = Directory.CreateTempSubdirectory("roadie-scan-");
        try
        {
            var song = Directory.CreateDirectory(Path.Combine(dir.FullName, "Mötley Crüe - Café 曲"));
            File.WriteAllText(Path.Combine(song.FullName, "song.ini"), "[song]\nname = Café\nartist = Mötley Crüe\n");
            File.WriteAllBytes(Path.Combine(song.FullName, "notes.mid"), Array.Empty<byte>());
            File.WriteAllBytes(Path.Combine(song.FullName, "song.ogg"), Array.Empty<byte>());
            var found = Assert.Single(new SongScanner(RealFileSystem.Instance).Scan(dir.FullName).Songs);
            Assert.Equal("Mötley Crüe - Café 曲", found.Id);
            Assert.Equal("Café", found.Name);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
