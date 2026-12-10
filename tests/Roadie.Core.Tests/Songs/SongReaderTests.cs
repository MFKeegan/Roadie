using Roadie.Charts;
using Roadie.Songs;
using Roadie.Tests.Support;
using static Roadie.Tests.Support.MidiWriter;

namespace Roadie.Tests.Songs;

public class SongReaderTests
{
    private const string Folder = @"D:\Songs\x";
    private const string Valid = "[song]\nname = Name\nartist = Artist\n";

    private readonly MemoryFileSystem _fs = new();

    /// <summary>A song folder with these files; song.ini gets <paramref name="ini"/>,
    /// notes.chart gets <paramref name="chart"/>, the rest are empty.</summary>
    private Result<Song> Read(string[] files, string? ini = Valid, string? chart = null)
    {
        _fs.AddDir(Folder);
        foreach (var f in files)
        {
            var content = f.Equals("song.ini", StringComparison.OrdinalIgnoreCase) ? ini ?? string.Empty
                : f.Equals("notes.chart", StringComparison.OrdinalIgnoreCase) ? chart ?? string.Empty
                : string.Empty;
            _fs.AddFile(Folder + "\\" + f, content);
        }

        return new SongReader(_fs).Read("x", Folder);
    }

    private Song ReadOk(string[] files, string? ini = Valid, string? chart = null)
    {
        var s = Read(files, ini, chart);
        Assert.True(s.Ok, s.Error);
        return s.Unwrap();
    }

    private static string Ini(string fields) => "[song]\n" + fields.Replace(";", "\n", StringComparison.Ordinal) + "\n";

    [Fact]
    public void Accepts_the_minimal_valid_song()
    {
        var s = ReadOk(new[] { "song.ini", "notes.mid", "song.ogg" });
        Assert.Equal("x", s.Id);
        Assert.Equal(Folder, s.Folder);
        Assert.Equal("Name", s.Name);
        Assert.Equal("Artist", s.Artist);
        Assert.Equal(Folder + @"\notes.mid", s.Chart);
        Assert.Equal(new Dictionary<string, string> { ["song"] = Folder + @"\song.ogg" }, s.Audio);
    }

    [Theory]
    [InlineData("no song.ini", "notes.mid,song.ogg", Valid, "missing song.ini")]
    [InlineData("no [song] section", "song.ini,notes.mid,song.ogg", "[other]\nx=1\n", "song.ini has no [song] section")]
    [InlineData("missing name", "song.ini,notes.mid,song.ogg", "[song]\nartist=A\n", "song.ini is missing name")]
    [InlineData("empty name", "song.ini,notes.mid,song.ogg", "[song]\nname=\nartist=A\n", "song.ini is missing name")]
    [InlineData("missing artist", "song.ini,notes.mid,song.ogg", "[song]\nname=N\n", "song.ini is missing artist")]
    [InlineData("empty artist", "song.ini,notes.mid,song.ogg", "[song]\nname=N\nartist=\n", "song.ini is missing artist")]
    [InlineData("no chart", "song.ini,song.ogg", Valid, "missing chart (notes.mid or notes.chart)")]
    [InlineData("no audio", "song.ini,notes.mid", Valid, "no audio files (e.g. song.ogg, guitar.ogg)")]
    [InlineData("only unknown audio names", "song.ini,notes.mid,preview.ogg,crowd_2.ogg", Valid, "no audio files (e.g. song.ogg, guitar.ogg)")]
    [InlineData("known stem, unsupported extension", "song.ini,notes.mid,song.flac,song.m4a", Valid, "no audio files (e.g. song.ogg, guitar.ogg)")]
    public void Rejects(string what, string files, string ini, string reason)
    {
        var s = Read(files.Split(','), ini);
        Assert.False(s.Ok, what);
        Assert.Equal(reason, s.Error);
    }

    [Fact]
    public void Rejects_an_unreadable_song_ini_passing_the_error_along()
    {
        _fs.Failures[Folder + @"\song.ini"] = new IOException("permission denied");
        Assert.Equal("could not read song.ini: permission denied", Read(new[] { "song.ini", "notes.mid", "song.ogg" }).Error);
    }

    [Fact]
    public void Rejects_an_empty_folder() => Assert.Equal("missing song.ini", Read(Array.Empty<string>()).Error);

    [Fact]
    public void Prefers_notes_mid_over_notes_chart() =>
        Assert.Equal(Folder + @"\notes.mid", ReadOk(new[] { "song.ini", "notes.chart", "notes.mid", "song.ogg" }).Chart);

    [Fact]
    public void Accepts_notes_chart_on_its_own() =>
        Assert.Equal(Folder + @"\notes.chart", ReadOk(new[] { "song.ini", "notes.chart", "song.ogg" }).Chart);

    [Fact]
    public void Matches_file_names_case_insensitively()
    {
        var s = ReadOk(new[] { "SONG.INI", "Notes.MID", "Guitar.OGG" });
        Assert.Equal(Folder + @"\Notes.MID", s.Chart);
        Assert.Equal(Folder + @"\Guitar.OGG", s.Audio["guitar"]);
    }

    [Theory]
    [InlineData("ogg")]
    [InlineData("opus")]
    [InlineData("wav")]
    [InlineData("mp3")]
    public void Accepts_every_supported_audio_extension(string ext) =>
        Assert.Equal(Folder + @"\song." + ext, ReadOk(new[] { "song.ini", "notes.mid", "song." + ext }).Audio["song"]);

    [Fact]
    public void Accepts_every_known_stem()
    {
        var files = new[] { "song.ini", "notes.mid" }.Concat(SongReader.Stems.Select(s => s + ".ogg")).ToArray();
        Assert.Equal(SongReader.Stems.OrderBy(s => s, StringComparer.Ordinal), ReadOk(files).Audio.Keys);
    }

    [Fact]
    public void Ignores_non_audio_files_unknown_stems_and_files_without_an_extension()
    {
        var s = ReadOk(new[] { "song.ini", "notes.mid", "song.ogg", "album.png", "preview.ogg", "notes.txt", "song", ".ogg", "song." });
        Assert.Equal(new[] { "song" }, s.Audio.Keys);
    }

    [Fact]
    public void Reads_optional_details_and_converts_numbers()
    {
        var s = ReadOk(new[] { "song.ini", "notes.mid", "song.ogg" }, Ini(
            "name=N;artist=A;album=Al;genre=Rock;year=1999;charter=C;song_length=183000;preview_start_time=45000;" +
            "diff_guitar=4;diff_bass=2;diff_drums=6;diff_vocals=-1"));
        Assert.Equal("Al", s.Album);
        Assert.Equal("Rock", s.Genre);
        Assert.Equal(1999, s.Year);
        Assert.Equal("C", s.Charter);
        Assert.Equal(183000, s.LengthMs);
        Assert.Equal(45000, s.PreviewStartMs);
        Assert.Equal(new Dictionary<string, double> { ["guitar"] = 4, ["bass"] = 2, ["drums"] = 6, ["vocals"] = -1 }, s.Difficulty);
    }

    [Fact]
    public void Leaves_non_numeric_numbers_unset_instead_of_failing()
    {
        var s = ReadOk(new[] { "song.ini", "notes.mid", "song.ogg" }, Ini("name=N;artist=A;year=nineteen;song_length=;diff_guitar=NaN"));
        Assert.Null(s.Year);
        Assert.Null(s.LengthMs);
        Assert.Empty(s.Difficulty);
    }

    [Fact]
    public void Leaves_a_fractional_year_unset() =>
        Assert.Null(ReadOk(new[] { "song.ini", "notes.mid", "song.ogg" }, Ini("name=N;artist=A;year=1999.5")).Year);

    [Fact]
    public void Falls_back_to_frets_for_the_charter_but_prefers_charter()
    {
        Assert.Equal("F", ReadOk(new[] { "song.ini", "notes.mid", "song.ogg" }, Ini("name=N;artist=A;frets=F")).Charter);
        Assert.Equal("C", ReadOk(new[] { "song.ini", "notes.mid", "song.ogg" }, Ini("name=N;artist=A;charter=C;frets=F")).Charter);
    }

    // ---- details from notes.chart ----

    private const string FromChart = "[Song]\n{\n  Name = \"Chart Name\"\n  Artist = \"Chart Artist\"\n  Album = \"Chart Album\"\n  Year = \", 2020\"\n}\n";

    [Fact]
    public void Reads_details_from_notes_chart_when_theres_no_song_ini()
    {
        var s = ReadOk(new[] { "notes.chart", "song.ogg" }, chart: FromChart);
        Assert.Equal("Chart Name", s.Name);
        Assert.Equal("Chart Artist", s.Artist);
        Assert.Equal(2020, s.Year);
        Assert.Equal(Folder + @"\notes.chart", s.Chart);
    }

    [Fact]
    public void Fills_in_what_song_ini_leaves_out_without_overriding_it()
    {
        var s = ReadOk(new[] { "song.ini", "notes.chart", "song.ogg" }, Ini("name=Ini Name;artist=;album=Ini Album"), FromChart);
        Assert.Equal("Ini Name", s.Name);
        Assert.Equal("Chart Artist", s.Artist);
        Assert.Equal("Ini Album", s.Album);
        Assert.Equal(2020, s.Year);
    }

    [Fact]
    public void Doesnt_read_notes_chart_when_song_ini_has_name_and_artist()
    {
        ReadOk(new[] { "song.ini", "notes.chart", "song.ogg" }, chart: FromChart);
        Assert.Equal(1, _fs.Reads); // song.ini only
    }

    [Fact]
    public void Uses_notes_chart_details_even_when_notes_mid_is_the_chart_played()
    {
        var s = ReadOk(new[] { "notes.mid", "notes.chart", "song.ogg" }, chart: FromChart);
        Assert.Equal("Chart Name", s.Name);
        Assert.Equal(Folder + @"\notes.mid", s.Chart);
    }

    [Fact]
    public void Names_notes_chart_when_it_is_missing_name_or_artist()
    {
        Assert.Equal("notes.chart is missing name", Read(new[] { "notes.chart", "song.ogg" }, chart: "[Song]\n{\nArtist = A\n}").Error);
        _fs.Delete(Folder);
        Assert.Equal("notes.chart is missing artist", Read(new[] { "notes.chart", "song.ogg" }, chart: "[Song]\n{\nName = N\n}").Error);
    }

    [Fact]
    public void Still_blames_song_ini_when_both_lack_a_name() =>
        Assert.Equal("song.ini is missing name", Read(new[] { "song.ini", "notes.chart", "song.ogg" }, Ini("artist=A"), string.Empty).Error);

    [Fact]
    public void Reports_an_unreadable_notes_chart_when_theres_no_song_ini()
    {
        _fs.Failures[Folder + @"\notes.chart"] = new IOException("locked");
        Assert.Equal("missing song.ini, and could not read notes.chart: locked", Read(new[] { "notes.chart", "song.ogg" }).Error);
    }

    [Fact]
    public void Ignores_an_unreadable_notes_chart_when_song_ini_exists()
    {
        _fs.Failures[Folder + @"\notes.chart"] = new UnauthorizedAccessException("locked");
        Assert.Equal("song.ini is missing artist", Read(new[] { "song.ini", "notes.chart", "song.ogg" }, Ini("name=N")).Error);
    }

    [Fact]
    public void Reads_the_checked_in_chart_only_fixture()
    {
        var s = new SongReader(RealFileSystem.Instance).Read("Chart Only", Fixtures.Path("Chart Only")).Unwrap();
        Assert.Equal("Chart Riff", s.Name);
        Assert.Equal("The Fixtures", s.Artist);
        Assert.Equal(2026, s.Year);
        Assert.Equal("rock", s.Genre);
        Assert.Equal(0, s.PreviewStartMs);
    }

    // ---- chart options ----

    private ChartOptions Options(string fields) =>
        ReadOk(new[] { "song.ini", "notes.mid", "song.ogg" }, Ini("name=N;artist=A;" + fields)).ChartOptions;

    [Fact]
    public void Chart_options_are_unset_by_default() => Assert.Equal(new ChartOptions(), Options(string.Empty));

    [Fact]
    public void Reads_song_ini_chart_settings()
    {
        Assert.Equal(new ChartOptions { HopoFrequency = 170, EighthNoteHopo = true, SustainCutoffThreshold = 64, ProDrums = true, FiveLaneDrums = false },
            Options("hopo_frequency=170;eighthnote_hopo=1;sustain_cutoff_threshold=64;pro_drums=True;five_lane_drums=False"));
    }

    [Fact]
    public void Treats_0_minus_1_and_junk_tick_values_as_unset()
    {
        Assert.Equal(new ChartOptions(), Options("hopo_frequency=0;sustain_cutoff_threshold=-1"));
        Assert.Equal(new ChartOptions(), Options("hopo_frequency=fast"));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("1", true)]
    [InlineData("yes", true)]
    [InlineData("on", true)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("no", false)]
    [InlineData("off", false)]
    [InlineData("maybe", false)]
    [InlineData("", null)]
    public void Accepts_the_usual_spellings_of_true_and_false(string value, bool? expected) =>
        Assert.Equal(expected, Options("pro_drums=" + value).ProDrums);

    [Fact]
    public void Reads_delay_as_the_audio_offset() =>
        Assert.Equal(-150, ReadOk(new[] { "song.ini", "notes.mid", "song.ogg" }, Ini("name=N;artist=A;delay=-150")).DelayMs);

    // ---- loading the chart ----

    private static Song SongWithChart(string path, ChartOptions? options = null, double? delay = null) =>
        new() { Chart = path, ChartOptions = options ?? new ChartOptions(), DelayMs = delay };

    private const string OneNote = "[ExpertSingle]\n{\n0 = N 0 0\n}\n";

    [Fact]
    public void LoadChart_parses_notes_chart_as_chart()
    {
        _fs.AddFile(@"D:\s\notes.chart", OneNote);
        var c = new SongReader(_fs).LoadChart(SongWithChart(@"D:\s\notes.chart")).Unwrap();
        Assert.Equal("chart", c.Format);
        Assert.Single(c.Tracks[Instrument.Guitar][Difficulty.Expert].Chords);
    }

    [Fact]
    public void LoadChart_parses_anything_else_as_MIDI()
    {
        _fs.AddFile(@"D:\s\notes.mid", File(480, new Ev[] { new Name(0, "PART BASS"), new Note(0, 96) }));
        var c = new SongReader(_fs).LoadChart(SongWithChart(@"D:\s\notes.mid")).Unwrap();
        Assert.Equal("mid", c.Format);
        Assert.Single(c.Tracks[Instrument.Bass][Difficulty.Expert].Chords);
    }

    [Fact]
    public void LoadChart_passes_the_songs_chart_options_to_the_parser()
    {
        _fs.AddFile(@"D:\s\a.chart", "[ExpertSingle]\n{\n0 = N 0 0\n96 = N 1 0\n}\n");
        var reader = new SongReader(_fs);
        Assert.Equal(NoteType.Strum, reader.LoadChart(SongWithChart(@"D:\s\a.chart")).Unwrap().Tracks[Instrument.Guitar][Difficulty.Expert].Chords[1].Type);
        Assert.Equal(NoteType.Hopo, reader.LoadChart(SongWithChart(@"D:\s\a.chart", new ChartOptions { EighthNoteHopo = true })).Unwrap()
            .Tracks[Instrument.Guitar][Difficulty.Expert].Chords[1].Type);
    }

    [Fact]
    public void LoadChart_uses_song_ini_delay_over_the_charts_Offset()
    {
        _fs.AddFile(@"D:\s\a.chart", "[Song]\n{\nOffset = 1\n}\n" + OneNote);
        var reader = new SongReader(_fs);
        Assert.Equal(1000, reader.LoadChart(SongWithChart(@"D:\s\a.chart")).Unwrap().OffsetMs);
        Assert.Equal(20, reader.LoadChart(SongWithChart(@"D:\s\a.chart", delay: 20)).Unwrap().OffsetMs);
    }

    [Fact]
    public void LoadChart_reports_a_file_it_cant_read()
    {
        _fs.Failures[@"D:\nope\notes.chart"] = new IOException("gone");
        Assert.Equal(@"could not read D:\nope\notes.chart: gone", new SongReader(_fs).LoadChart(SongWithChart(@"D:\nope\notes.chart")).Error);
    }

    [Fact]
    public void LoadChart_reports_a_file_it_cant_parse()
    {
        _fs.AddFile(@"D:\s\notes.mid", "not midi");
        Assert.Equal(@"could not parse D:\s\notes.mid: not a MIDI file", new SongReader(_fs).LoadChart(SongWithChart(@"D:\s\notes.mid")).Error);
    }

    [Fact]
    public void LoadChart_reports_a_chart_with_no_notes()
    {
        _fs.AddFile(@"D:\s\notes.chart", "[Song]\n{\n}\n");
        Assert.Equal(@"chart has no notes: D:\s\notes.chart", new SongReader(_fs).LoadChart(SongWithChart(@"D:\s\notes.chart")).Error);
    }

    [Fact]
    public void Loads_every_checked_in_fixture_song_from_disk()
    {
        var (songs, problems) = new SongScanner(RealFileSystem.Instance).Scan(Fixtures.Songs);
        Assert.Equal(new[] { "Chart Only", "Good Song" }, songs.Select(s => s.Id).OrderBy(s => s, StringComparer.Ordinal));
        Assert.Equal(new[] { "NoChart", "NoIni" }, problems.Select(p => p.Folder));
        var reader = new SongReader(RealFileSystem.Instance);
        var byId = songs.ToDictionary(s => s.Id, s => reader.LoadChart(s).Unwrap());

        var mid = byId["Good Song"];
        Assert.Equal(6, mid.Tracks[Instrument.Guitar][Difficulty.Expert].Chords.Count);
        Assert.Single(mid.Tracks[Instrument.Guitar][Difficulty.Expert].StarPower);
        Assert.Equal(2, mid.Sections.Count);
        Assert.Equal(4, songs.Single(s => s.Id == "Good Song").Difficulty["guitar"]);

        var chart = byId["Chart Only"];
        Assert.Equal("Chart Riff", chart.Metadata.Name);
        var guitar = chart.Tracks[Instrument.Guitar][Difficulty.Expert].Chords;
        Assert.Equal(new[] { NoteType.Strum, NoteType.Strum, NoteType.Hopo, NoteType.Strum, NoteType.Strum, NoteType.Strum, NoteType.Hopo }, guitar.Select(n => n.Type));
        Assert.True(chart.Tracks[Instrument.Drums][Difficulty.Expert].Pro);
        Assert.Equal(2.0, chart.Tempos[1].Time, 9);
        Assert.Equal(2 + (192 / 192.0 * 60 / 140), guitar[6].Time, 9);
    }
}
