using System.Text;
using Roadie.Input;
using Roadie.Settings;
using Roadie.Tests.Support;

namespace Roadie.Tests.Settings;

public class PathRulesTests
{
    [Theory]
    [InlineData(@"D:\Songs", @"D:\Songs")]
    [InlineData(@"  D:\Songs  ", @"D:\Songs")]
    [InlineData(@"""D:\Clone Hero\Songs""", @"D:\Clone Hero\Songs")]
    [InlineData(@""" D:\Songs """, @"D:\Songs")]
    [InlineData("D:/Clone Hero/Songs/", @"D:\Clone Hero\Songs")]
    [InlineData(@"D:\Songs\\Pack\", @"D:\Songs\Pack")]
    [InlineData(@"d:\songs", @"D:\songs")]
    [InlineData(@"D:\", @"D:\")]
    [InlineData("D:", @"D:\")]
    [InlineData("D:/", @"D:\")]
    [InlineData(@"\\nas\music\Songs\", @"\\nas\music\Songs")]
    [InlineData("//nas/music", @"\\nas\music")]
    [InlineData(@"D:\Mötley Crüe 曲", @"D:\Mötley Crüe 曲")]
    [InlineData(@"D:\Songs \ ", @"D:\Songs")] // regression from the Lua fuzzer: normalizing twice gave a different path
    [InlineData(@"D:\ \", @"D:\")]
    public void Cleans_up(string input, string expected) => Assert.Equal(expected, PathRules.Normalize(input).Unwrap());

    [Theory]
    [InlineData("", "path is empty")]
    [InlineData("   ", "path is empty")]
    [InlineData(@"""""", "path is empty")]
    [InlineData(null, "path is empty")]
    [InlineData("Songs", "use a full path")]
    [InlineData(@"\Songs", "use a full path")]
    [InlineData(@"..\Songs", "use a full path")]
    [InlineData(@"\\nas", "use a full path")]
    [InlineData(@"D:\Songs?", "characters Windows doesn't allow")]
    [InlineData(@"D:\a|b", "characters Windows doesn't allow")]
    [InlineData(@"D:\a""b", "characters Windows doesn't allow")]
    [InlineData("D:\\a\nb", "characters Windows doesn't allow")]
    [InlineData(@"D:\a:b", "characters Windows doesn't allow")]
    public void Rejects(string? input, string error) => Assert.Contains(error, PathRules.Normalize(input).Error, StringComparison.Ordinal);

    [Fact]
    public void Contains_is_true_for_the_same_folder_ignoring_case() => Assert.True(PathRules.Contains(@"D:\Songs", @"d:\SONGS"));

    [Fact]
    public void Contains_is_true_for_a_folder_inside()
    {
        Assert.True(PathRules.Contains(@"D:\Songs", @"D:\Songs\Pack"));
        Assert.True(PathRules.Contains(@"D:\", @"D:\Songs"));
    }

    [Fact]
    public void Contains_is_false_for_a_sibling_that_shares_a_prefix() => Assert.False(PathRules.Contains(@"D:\Songs", @"D:\Songs2"));

    [Fact]
    public void Contains_is_false_for_the_outer_folder() => Assert.False(PathRules.Contains(@"D:\Songs\Pack", @"D:\Songs"));
}

public class UserSettingsTests
{
    private const string Reserved = @"C:\Game\UserData\Roadie\Songs";

    private readonly UserSettings _s = new();

    [Fact]
    public void Adds_folders_with_increasing_ids()
    {
        Assert.Equal(new SongFolder(1, @"D:\A"), _s.AddFolder(@"D:\A", null).Unwrap());
        Assert.Equal(2, _s.AddFolder(@"D:\B", null).Unwrap().Id);
        Assert.Equal(new[] { new SongFolder(1, @"D:\A"), new SongFolder(2, @"D:\B") }, _s.Folders);
    }

    [Fact]
    public void Never_reuses_the_id_of_a_removed_folder_still_above_the_others()
    {
        _s.AddFolder(@"D:\A", null);
        _s.AddFolder(@"D:\B", null);
        _s.RemoveFolder(1);
        Assert.Equal(3, _s.AddFolder(@"D:\C", null).Unwrap().Id);
    }

    [Fact]
    public void Rejects_a_bad_path_when_adding()
    {
        Assert.Contains("full path", _s.AddFolder("Songs", null).Error, StringComparison.Ordinal);
        Assert.Empty(_s.Folders);
    }

    [Fact]
    public void Rejects_the_same_folder_twice_ignoring_case_and_slashes()
    {
        _s.AddFolder(@"D:\Songs", null);
        Assert.Equal("that folder is already added", _s.AddFolder("\"d:/songs/\"", null).Error);
    }

    [Fact]
    public void Rejects_a_folder_inside_or_around_one_already_added()
    {
        _s.AddFolder(@"D:\Songs", null);
        Assert.Equal(@"that folder is inside D:\Songs, which is already added", _s.AddFolder(@"D:\Songs\Pack", null).Error);
        Assert.Equal(@"that folder contains D:\Songs, which is already added", _s.AddFolder(@"D:\", null).Error);
    }

    [Fact]
    public void Rejects_a_folder_overlapping_Roadies_own_Songs_folder()
    {
        Assert.Contains("Roadie's own Songs folder", _s.AddFolder(Reserved, Reserved).Error, StringComparison.Ordinal);
        Assert.Contains("Roadie's own Songs folder", _s.AddFolder(Reserved + @"\Pack", Reserved).Error, StringComparison.Ordinal);
        Assert.Contains("Roadie's own Songs folder", _s.AddFolder(@"C:\Game", Reserved).Error, StringComparison.Ordinal);
        Assert.Equal(1, _s.AddFolder(@"D:\Songs", Reserved).Unwrap().Id);
    }

    [Fact]
    public void Edits_a_folders_path_and_keeps_its_id()
    {
        _s.AddFolder(@"D:\A", null);
        Assert.Equal(new SongFolder(1, @"E:\A"), _s.EditFolder(1, @"E:\A", null).Unwrap());
        Assert.Equal(new[] { new SongFolder(1, @"E:\A") }, _s.Folders);
    }

    [Fact]
    public void Lets_a_folder_be_edited_to_its_own_path_written_differently()
    {
        _s.AddFolder(@"D:\A", null);
        Assert.Equal(@"D:\A", _s.EditFolder(1, @"d:\A\", null).Unwrap().Path);
    }

    [Fact]
    public void Rejects_editing_into_a_clash_or_a_bad_path_or_a_missing_folder()
    {
        _s.AddFolder(@"D:\A", null);
        _s.AddFolder(@"D:\B", null);
        Assert.Equal("that folder is already added", _s.EditFolder(2, @"D:\A", null).Error);
        Assert.Contains("full path", _s.EditFolder(2, "B", null).Error, StringComparison.Ordinal);
        Assert.Equal("no song folder with id 9", _s.EditFolder(9, @"D:\C", null).Error);
        Assert.Equal(@"D:\B", _s.FindFolder(2)!.Path);
    }

    [Fact]
    public void Removes_a_folder_by_id()
    {
        _s.AddFolder(@"D:\A", null);
        Assert.Equal(new SongFolder(1, @"D:\A"), _s.RemoveFolder(1).Unwrap());
        Assert.Empty(_s.Folders);
        Assert.Equal("no song folder with id 1", _s.RemoveFolder(1).Error);
        Assert.Null(_s.FindFolder(1));
    }

    [Fact]
    public void Copies_are_independent()
    {
        _s.AddFolder(@"D:\A", null);
        var copy = _s.Copy();
        copy.AddFolder(@"D:\B", null);
        copy.Keybinds.Set(Keybinds.Rescan, new KeyCombo("F8"));
        copy.Debug = true;
        Assert.Single(_s.Folders);
        Assert.Equal(new KeyCombo("F7"), _s.Keybinds.Get(Keybinds.Rescan));
        Assert.False(_s.Debug);
    }

    // ---- reading and writing settings.ini ----

    [Fact]
    public void Parses_folders_in_id_order()
    {
        var (s, problems) = UserSettings.Parse("[folders]\n2 = E:\\More\n1 = D:\\Songs\n");
        Assert.Equal(new[] { new SongFolder(1, @"D:\Songs"), new SongFolder(2, @"E:\More") }, s.Folders);
        Assert.Empty(problems);
    }

    [Fact]
    public void An_empty_file_gives_the_defaults()
    {
        var (s, problems) = UserSettings.Parse(string.Empty);
        Assert.Empty(s.Folders);
        Assert.Equal(new KeyCombo("F7"), s.Keybinds.Get(Keybinds.Rescan));
        Assert.False(s.Debug);
        Assert.Empty(problems);
    }

    [Fact]
    public void Skips_bad_folder_lines_and_keeps_the_rest()
    {
        var (s, problems) = UserSettings.Parse("[folders]\nx = D:\\X\n0 = D:\\Zero\n1 = Songs\n2 = D:\\Good\n3 = d:\\good\\pack\n");
        Assert.Equal(new[] { new SongFolder(2, @"D:\Good") }, s.Folders);
        Assert.Equal(new[]
        {
            "[folders] '0' is not a folder id (use 1, 2, 3, ...)",
            "[folders] 'x' is not a folder id (use 1, 2, 3, ...)",
            @"[folders] 1 = Songs: use a full path, like D:\Songs",
            @"[folders] 3 = d:\good\pack: that folder is inside D:\Good, which is already added",
        }, problems);
    }

    [Fact]
    public void Reads_keybinds_and_debug()
    {
        var (s, problems) = UserSettings.Parse("[keybinds]\nrescan = ctrl+shift+r\n[general]\ndebug = TRUE\n");
        Assert.Equal(new KeyCombo("R", Ctrl: true, Shift: true), s.Keybinds.Get(Keybinds.Rescan));
        Assert.True(s.Debug);
        Assert.Empty(problems);
    }

    [Fact]
    public void Checks_for_updates_unless_told_not_to()
    {
        Assert.True(UserSettings.Parse("[general]\ndebug = true\n").Settings.CheckForUpdates);
        var off = UserSettings.Parse("[general]\ncheck_for_updates = no\n").Settings;
        Assert.False(off.CheckForUpdates);
        Assert.False(off.Copy().CheckForUpdates);
        Assert.False(UserSettings.Parse(off.Serialize()).Settings.CheckForUpdates);
    }

    [Fact]
    public void Shows_the_fps_counter_only_when_told_to()
    {
        Assert.False(UserSettings.Parse("[general]\ndebug = true\n").Settings.ShowFps);
        var on = UserSettings.Parse("[general]\nshow_fps = on\n").Settings;
        Assert.True(on.ShowFps);
        Assert.True(on.Copy().ShowFps);
        Assert.True(UserSettings.Parse(on.Serialize()).Settings.ShowFps);
    }

    [Fact]
    public void An_empty_keybind_means_no_key()
    {
        var (s, problems) = UserSettings.Parse("[keybinds]\nrescan =\n");
        Assert.Null(s.Keybinds.Get(Keybinds.Rescan));
        Assert.Empty(problems);
    }

    [Fact]
    public void A_bad_keybind_is_reported_and_left_without_a_key()
    {
        var (s, problems) = UserSettings.Parse("[keybinds]\nrescan = Hyper+Q\njump = F2\n");
        Assert.Null(s.Keybinds.Get(Keybinds.Rescan));
        Assert.Equal(new[]
        {
            "[keybinds] 'jump' is not something Roadie has a key for",
            "[keybinds] rescan = Hyper+Q: 'Hyper' isn't Ctrl, Shift or Alt; using no key",
        }, problems);
    }

    [Fact]
    public void A_reserved_keybind_is_reported()
    {
        var (s, problems) = UserSettings.Parse("[keybinds]\nrescan = Escape\n");
        Assert.Null(s.Keybinds.Get(Keybinds.Rescan));
        Assert.Equal("[keybinds] rescan = Escape: Escape is used to move around the game's menus; using no key", Assert.Single(problems));
    }

    [Fact]
    public void Serializes_everything_with_a_header_and_reads_it_back()
    {
        _s.AddFolder(@"D:\Songs", null);
        _s.AddFolder(@"\\nas\music", null);
        _s.Keybinds.Set(Keybinds.Rescan, new KeyCombo("F5", Alt: true));
        _s.Debug = true;
        var text = _s.Serialize();
        Assert.StartsWith("; Roadie settings.", text, StringComparison.Ordinal);
        Assert.Contains("[folders]\n1 = D:\\Songs\n2 = \\\\nas\\music\n", text, StringComparison.Ordinal);
        Assert.Contains("[keybinds]\nrescan = Alt+F5\n", text, StringComparison.Ordinal);
        Assert.Contains("[general]\ndebug = true\n", text, StringComparison.Ordinal);

        var (back, problems) = UserSettings.Parse(text);
        Assert.Equal(_s.Folders, back.Folders);
        Assert.Equal(new KeyCombo("F5", Alt: true), back.Keybinds.Get(Keybinds.Rescan));
        Assert.True(back.Debug);
        Assert.Empty(problems);
    }

    [Fact]
    public void Serializes_a_missing_key_as_empty()
    {
        _s.Keybinds.Set(Keybinds.Rescan, null);
        Assert.Contains("rescan = \n", _s.Serialize(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_treats_a_missing_file_as_no_settings()
    {
        var (s, problems) = UserSettings.Load(new MemoryFileSystem(), @"D:\Roadie\settings.ini");
        Assert.Empty(s.Folders);
        Assert.Empty(problems);
    }

    [Fact]
    public void Load_falls_back_to_the_tmp_file_left_by_an_interrupted_save()
    {
        var fs = new MemoryFileSystem().AddFile(@"D:\Roadie\settings.ini.tmp", "[folders]\n1 = D:\\Songs\n");
        Assert.Single(UserSettings.Load(fs, @"D:\Roadie\settings.ini").Settings.Folders);
    }

    [Fact]
    public void Load_reads_UTF16_files()
    {
        var data = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes("[folders]\r\n1 = D:\\Mötley\r\n")).ToArray();
        var fs = new MemoryFileSystem().AddFile(@"D:\Roadie\settings.ini", data);
        Assert.Equal(@"D:\Mötley", UserSettings.Load(fs, @"D:\Roadie\settings.ini").Settings.Folders[0].Path);
    }

    [Fact]
    public void Load_reports_a_file_it_cant_read()
    {
        var fs = new MemoryFileSystem();
        fs.Failures[@"D:\Roadie\settings.ini"] = new UnauthorizedAccessException("denied");
        var (s, problems) = UserSettings.Load(fs, @"D:\Roadie\settings.ini");
        Assert.Empty(s.Folders);
        Assert.Equal(@"could not read D:\Roadie\settings.ini: denied", Assert.Single(problems));
    }

    [Fact]
    public void Save_writes_the_file_and_reports_failures()
    {
        var fs = new MemoryFileSystem().AddDir(@"D:\Roadie");
        _s.AddFolder(@"D:\Songs", null);
        Assert.Null(_s.Save(fs, @"D:\Roadie\settings.ini"));
        Assert.Equal(_s.Serialize(), fs.Text(@"D:\Roadie\settings.ini"));

        fs.Failures[@"D:\Roadie\settings.ini"] = new IOException("disk full");
        Assert.Equal(@"could not save D:\Roadie\settings.ini: disk full", _s.Save(fs, @"D:\Roadie\settings.ini"));
    }

    [Fact]
    public void Save_replaces_an_existing_file_on_a_real_disk()
    {
        var dir = Directory.CreateTempSubdirectory("roadie-settings-");
        try
        {
            var path = Path.Combine(dir.FullName, UserSettings.FileName);
            File.WriteAllText(path, "old");
            _s.AddFolder(@"D:\Songs", null);
            Assert.Null(_s.Save(RealFileSystem.Instance, path));
            Assert.Equal(_s.Serialize(), File.ReadAllText(path));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
