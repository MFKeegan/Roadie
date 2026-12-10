using System.Text;
using Roadie.Tests.Support;

namespace Roadie.Tests;

/// <summary>The one part that touches the disk, checked against a real temp folder,
/// including a full scan so the in-memory file system can't hide a difference.</summary>
public sealed class RealFileSystemTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "roadie-tests-" + Guid.NewGuid().ToString("N"));
    private readonly RealFileSystem _fs = RealFileSystem.Instance;

    public RealFileSystemTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Lists_reads_and_writes()
    {
        var dir = _fs.Combine(_root, "Pack");
        _fs.CreateDirectory(dir);
        var file = _fs.Combine(dir, "song.ini");
        _fs.WriteAllBytesAtomic(file, Encoding.UTF8.GetBytes("one"));
        _fs.WriteAllBytesAtomic(file, Encoding.UTF8.GetBytes("two"));

        Assert.True(_fs.DirectoryExists(dir));
        Assert.False(_fs.DirectoryExists(_fs.Combine(_root, "Nope")));
        Assert.Equal(new[] { dir }, _fs.GetDirectories(_root));
        Assert.Equal(new[] { file }, _fs.GetFiles(dir));
        Assert.Equal("two", Encoding.UTF8.GetString(_fs.ReadAllBytes(file)));
        Assert.Equal("song.ini", _fs.GetFileName(file));
        Assert.False(File.Exists(file + ".tmp"));
    }

    [Fact]
    public void Runs_the_whole_app_against_real_folders()
    {
        var data = Path.Combine(_root, "UserData", "Roadie");
        var song = Path.Combine(data, "Songs", "Pack", "Sörg 歌");
        Directory.CreateDirectory(song);
        File.WriteAllText(Path.Combine(song, "song.ini"), "[song]\nname = Sörg\nartist = Bänd\n");
        File.Copy(Path.Combine(Fixtures.Songs, "Good Song", "notes.mid"), Path.Combine(song, "notes.mid"));
        File.WriteAllBytes(Path.Combine(song, "song.ogg"), []);

        var log = new ListLog();
        var app = new RoadieApp(_fs, log, data);
        app.Settings.Debug = true;
        Assert.Null(app.SaveSettings());
        app.Rescan();

        var found = Assert.Single(app.Songs);
        Assert.Equal("Pack/Sörg 歌", found.Id);
        Assert.Equal("Bänd", found.Artist);
        Assert.True(new Roadie.Songs.SongReader(_fs).LoadChart(found).Ok);
        Assert.True(log.Has("[DEBUG]   Bänd - Sörg [Pack/Sörg 歌]"));
    }

    [Fact]
    public void Null_log_takes_anything()
    {
        var log = NullLog.Instance;
        log.Info("a");
        log.Warn("b");
        log.Error("c");
        log.Debug("d");
        Assert.NotNull(log);
    }
}
