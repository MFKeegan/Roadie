using System.Diagnostics;
using Roadie.Input;
using Roadie.Menus;
using Roadie.Settings;
using Roadie.Tests.Support;

namespace Roadie.Tests;

public class RoadieAppTests
{
    private const string Data = @"C:\Game\UserData\Roadie";
    private const string SongsDir = Data + @"\Songs";
    private const string Ini = "[song]\nname = Name\nartist = Artist\n";

    private readonly MemoryFileSystem _fs = new();
    private readonly ListLog _log = new();
    private readonly RoadieApp _app;

    public RoadieAppTests() => _app = new RoadieApp(_fs, _log, Data);

    private void AddSong(string folder, string ini = Ini)
    {
        _fs.AddFile(folder + @"\song.ini", ini).AddFile(folder + @"\notes.mid").AddFile(folder + @"\song.ogg");
    }

    private void WriteSettings(string text) => _fs.AddFile(Data + @"\settings.ini", text);

    [Fact]
    public void Knows_where_its_folders_are()
    {
        Assert.Equal(SongsDir, _app.SongsDir);
        Assert.Equal(Data + @"\settings.ini", _app.SettingsPath);
    }

    [Fact]
    public void Finds_songs_in_its_own_Songs_folder()
    {
        AddSong(SongsDir + @"\One");
        _app.Rescan();
        var song = Assert.Single(_app.Songs);
        Assert.Equal("One", song.Id);
        Assert.Equal(RoadieApp.BuiltinId, song.Source);
        Assert.Equal(new FolderScan(SongsDir, 1, null), _app.Folders[RoadieApp.BuiltinId]);
        Assert.True(_log.Has("[INFO] " + SongsDir + ": 1 song"));
    }

    [Fact]
    public void Reports_a_missing_Songs_folder()
    {
        _app.Rescan();
        Assert.Empty(_app.Songs);
        Assert.Equal("folder not found", _app.Folders[RoadieApp.BuiltinId].Error);
        Assert.True(_log.Has("[WARN] Can't scan " + SongsDir + ": folder not found"));
    }

    [Fact]
    public void Logs_one_line_when_there_are_no_songs()
    {
        _fs.AddDir(SongsDir);
        _app.Rescan();
        Assert.Equal("[INFO] No songs found. Add a folder in Roadie Settings.", Assert.Single(_log.Lines));
    }

    [Fact]
    public void Counts_duplicates_and_names_them_in_debug_mode_only()
    {
        const string chart = "[Song]\n{\n  Resolution = 192\n}\n[SyncTrack]\n{\n  0 = TS 4\n  0 = B 120000\n}\n[ExpertSingle]\n{\n  192 = N 0 0\n}\n";
        foreach (var name in new[] { "One", "Two" })
        {
            var folder = SongsDir + @"\" + name;
            _fs.AddFile(folder + @"\song.ini", Ini).AddFile(folder + @"\notes.chart", chart).AddFile(folder + @"\song.ogg");
        }

        _fs.AddFile(SongsDir + @"\Bad\song.ogg");
        _app.Rescan();
        Assert.True(_log.Has("[INFO] 1 song ready, 1 duplicate, 1 skipped"));
        Assert.False(_log.Has("duplicate chart"));
        WriteSettings("[general]\ndebug = true\n");
        _app.Rescan();
        Assert.True(_log.Has("[DEBUG] Skipped " + SongsDir + @"\Two: duplicate chart"));
    }

    [Fact]
    public void Creates_the_Songs_folder()
    {
        _app.EnsureSongsDir();
        Assert.True(_fs.DirectoryExists(SongsDir));
    }

    [Fact]
    public void Warns_when_it_cant_create_the_Songs_folder()
    {
        _fs.Failures[SongsDir] = new UnauthorizedAccessException("read-only");
        _app.EnsureSongsDir();
        Assert.True(_log.Has("[WARN] Couldn't create " + SongsDir + ": read-only"));
    }

    [Fact]
    public void Writes_a_default_settings_ini_on_first_run_only()
    {
        _app.EnsureSettingsFile();
        var text = _fs.Text(_app.SettingsPath);
        Assert.Contains("[folders]", text, StringComparison.Ordinal);
        Assert.Contains("rescan = F7", text, StringComparison.Ordinal);

        WriteSettings("[general]\ndebug = true\n");
        _app.EnsureSettingsFile();
        Assert.Equal("[general]\ndebug = true\n", _fs.Text(_app.SettingsPath));
    }

    [Fact]
    public void Leaves_a_half_saved_settings_ini_for_loading_to_recover()
    {
        _fs.AddFile(_app.SettingsPath + ".tmp", "[folders]\n1 = D:\\CH\n");
        _app.EnsureSettingsFile();
        Assert.False(_fs.FileExists(_app.SettingsPath));
    }

    [Fact]
    public void Warns_when_it_cant_create_settings_ini()
    {
        _fs.Failures[_app.SettingsPath] = new IOException("disk full");
        _app.EnsureSettingsFile();
        Assert.True(_log.Has("[WARN] Couldn't create settings.ini: could not save " + _app.SettingsPath + ": disk full"));
    }

    [Fact]
    public void Scans_the_players_folders_with_prefixed_ids()
    {
        AddSong(SongsDir + @"\Song");
        AddSong(@"D:\CH\Song", "[song]\nname = Other\nartist = Band\n");
        AddSong(@"E:\More\Pack\Deep");
        WriteSettings("[folders]\n1 = D:\\CH\n2 = E:\\More\n");
        _app.Rescan();
        Assert.Equal(new[] { "1:Song", "2:Pack/Deep", "Song" }, _app.Songs.Select(s => s.Id).OrderBy(s => s, StringComparer.Ordinal));
        Assert.Equal(new[] { 0, 1, 2 }, _app.Folders.Keys.OrderBy(k => k));
        Assert.Equal(1, _app.Songs.Single(s => s.Id == "1:Song").Source);
        Assert.True(_log.Has(@"[INFO] D:\CH: 1 song"));
    }

    [Fact]
    public void Shows_problems_with_full_paths_for_the_players_folders()
    {
        _fs.AddFile(SongsDir + @"\Bad\song.ogg");
        _fs.AddFile(@"D:\CH\Pack\Broken\song.ogg");
        WriteSettings("[folders]\n1 = D:\\CH\n");
        _app.Rescan();
        Assert.Equal(new[]
        {
            new ScanProblem("Bad", "missing song.ini", 0),
            new ScanProblem(@"D:\CH\Pack\Broken", "missing song.ini", 1),
        }, _app.Problems);
        Assert.True(_log.Has(@"[WARN] Skipped D:\CH\Pack\Broken: missing song.ini"));
    }

    [Fact]
    public void Reports_a_missing_or_unreadable_player_folder_and_keeps_going()
    {
        _fs.AddDir(SongsDir);
        AddSong(@"E:\Ok\Song");
        _fs.AddDir(@"F:\Locked");
        _fs.Failures[@"F:\Locked"] = new UnauthorizedAccessException("Access denied");
        WriteSettings("[folders]\n1 = D:\\Gone\n2 = E:\\Ok\n3 = F:\\Locked\n");
        _app.Rescan();
        Assert.Equal(new FolderScan(@"D:\Gone", 0, "folder not found"), _app.Folders[1]);
        Assert.Equal(new FolderScan(@"F:\Locked", 0, "Access denied"), _app.Folders[3]);
        Assert.Single(_app.Songs);
        Assert.True(_log.Has(@"[WARN] Can't scan D:\Gone: folder not found"));
        Assert.True(_log.Has(@"[WARN] Can't scan F:\Locked: Access denied"));
    }

    [Fact]
    public void Logs_settings_ini_problems()
    {
        WriteSettings("[folders]\n1 = Songs\n");
        _app.Rescan();
        Assert.True(_log.Has(@"[WARN] settings.ini: [folders] 1 = Songs: use a full path, like D:\Songs"));
    }

    [Fact]
    public void Lists_every_song_in_debug_mode_only()
    {
        AddSong(SongsDir + @"\One");
        _app.Rescan();
        Assert.DoesNotContain(_log.Lines, l => l.StartsWith("[DEBUG]", StringComparison.Ordinal));
        WriteSettings("[general]\ndebug = true\n");
        _app.Rescan();
        Assert.True(_log.Has("[DEBUG]   Artist - Name [One]"));
    }

    [Fact]
    public void Picks_up_hand_edits_to_settings_ini_on_rescan()
    {
        AddSong(@"D:\CH\Song");
        _app.Rescan();
        Assert.Empty(_app.Songs);
        WriteSettings("[folders]\n1 = D:\\CH\n");
        _app.Rescan();
        Assert.Single(_app.Songs);
    }

    [Fact]
    public void Sees_added_and_removed_songs_on_rescan()
    {
        AddSong(SongsDir + @"\One");
        _app.Rescan();
        AddSong(SongsDir + @"\Two");
        _app.Rescan();
        Assert.Equal(2, _app.Songs.Count);
        _fs.Delete(SongsDir + @"\One");
        _app.Rescan();
        Assert.Equal("Two", Assert.Single(_app.Songs).Id);
    }

    [Fact]
    public void Saves_settings_creating_its_folder()
    {
        _app.Settings.AddFolder(@"D:\CH", null);
        Assert.Null(_app.SaveSettings());
        Assert.Contains(@"1 = D:\CH", _fs.Text(_app.SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_when_it_cant_create_its_folder_to_save()
    {
        _fs.Failures[Data] = new UnauthorizedAccessException("read-only");
        Assert.Equal(@"could not save " + Data + @"\settings.ini: read-only", _app.SaveSettings());
    }

    [Fact]
    public void Scans_a_thousand_songs_quickly()
    {
        for (var i = 0; i < 1000; i++)
        {
            AddSong($@"D:\Big\Pack {i / 100}\Song {i}");
        }

        WriteSettings("[folders]\n1 = D:\\Big\n");
        var watch = Stopwatch.StartNew();
        _app.Rescan();
        Assert.Equal(1000, _app.Songs.Count);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "took " + watch.Elapsed);
    }
}

public class SettingsMenuTests
{
    private const string Data = @"C:\Game\UserData\Roadie";

    private readonly MemoryFileSystem _fs = new();
    private readonly RoadieApp _app;
    private readonly SettingsMenu _menu;

    public SettingsMenuTests()
    {
        _app = new RoadieApp(_fs, new ListLog(), Data);
        _menu = new SettingsMenu(_app);
    }

    [Fact]
    public void Lists_Roadies_own_folder_first_then_the_players()
    {
        _fs.AddDir(_app.SongsDir).AddDir(@"D:\CH");
        _menu.AddFolder(@"D:\CH");
        _app.Rescan();
        _menu.AddFolder(@"E:\New");
        Assert.Equal(new[]
        {
            new FolderRow(0, _app.SongsDir, true, true, 0, null),
            new FolderRow(1, @"D:\CH", false, true, 0, null),
            new FolderRow(2, @"E:\New", false, false, null, null),
        }, _menu.Folders());
    }

    [Fact]
    public void Shows_a_folder_edited_since_the_last_scan_as_not_scanned()
    {
        _menu.AddFolder(@"D:\CH");
        _app.Rescan();
        Assert.Equal("folder not found", _menu.Folders()[1].Error);
        _menu.EditFolder(1, @"D:\Other");
        Assert.Equal(new FolderRow(1, @"D:\Other", false, false, null, null), _menu.Folders()[1]);
    }

    [Fact]
    public void Adds_a_folder_and_saves_straight_away()
    {
        var r = _menu.AddFolder("\"D:/Clone Hero/Songs/\"");
        Assert.True(r.Ok);
        Assert.Equal(@"Added D:\Clone Hero\Songs. Rescan to load its songs.", r.Message);
        Assert.Equal(new SongFolder(1, @"D:\Clone Hero\Songs"), r.Folder);
        Assert.Contains(@"1 = D:\Clone Hero\Songs", _fs.Text(_app.SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_folder_overlapping_Roadies_own()
    {
        var r = _menu.AddFolder(_app.SongsDir + @"\Pack");
        Assert.False(r.Ok);
        Assert.Contains("Roadie's own Songs folder", r.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Edits_and_removes_folders()
    {
        _menu.AddFolder(@"D:\A");
        Assert.Equal(@"Changed to E:\A. Rescan to load its songs.", _menu.EditFolder(1, @"E:\A").Message);
        Assert.Equal(@"Removed E:\A. Rescan to update the song list.", _menu.RemoveFolder(1).Message);
        Assert.Empty(_app.Settings.Folders);
        Assert.DoesNotContain(@"E:\A", _fs.Text(_app.SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Wont_change_or_remove_Roadies_own_folder()
    {
        Assert.Equal(FolderResult.Failed("Roadie's own Songs folder can't be changed"), _menu.EditFolder(0, @"D:\X"));
        Assert.Equal(FolderResult.Failed("Roadie's own Songs folder can't be removed"), _menu.RemoveFolder(0));
    }

    [Fact]
    public void Reports_bad_input_without_saving()
    {
        Assert.Equal(FolderResult.Failed(@"use a full path, like D:\Songs"), _menu.AddFolder("Songs"));
        Assert.Equal(FolderResult.Failed("no song folder with id 4"), _menu.RemoveFolder(4));
        Assert.False(_fs.FileExists(_app.SettingsPath));
    }

    [Fact]
    public void Keeps_the_old_settings_when_saving_fails()
    {
        _fs.Failures[_app.SettingsPath] = new IOException("disk full");
        var r = _menu.AddFolder(@"D:\CH");
        Assert.False(r.Ok);
        Assert.Equal(@"could not save " + _app.SettingsPath + ": disk full", r.Message);
        Assert.Empty(_app.Settings.Folders);
    }

    [Fact]
    public void Rescans_and_sums_up()
    {
        _fs.AddFile(_app.SongsDir + @"\Good\song.ini", "[song]\nname=N\nartist=A\n").AddFile(_app.SongsDir + @"\Good\notes.mid").AddFile(_app.SongsDir + @"\Good\song.ogg");
        Assert.Equal(new MenuResult(true, "Found 1 song(s)"), _menu.Rescan());
        _fs.AddFile(_app.SongsDir + @"\Bad\song.ogg");
        Assert.Equal(new MenuResult(true, "Found 1 song(s), skipped 1 folder(s) with problems"), _menu.Rescan());
    }

    [Fact]
    public void Survives_a_restart()
    {
        _menu.AddFolder(@"D:\CH");
        var restarted = new RoadieApp(_fs, new ListLog(), Data);
        restarted.Rescan();
        Assert.Equal(new[] { new SongFolder(1, @"D:\CH") }, restarted.Settings.Folders);
    }
}

public class KeybindsMenuTests
{
    private readonly MemoryFileSystem _fs = new();
    private readonly RoadieApp _app;
    private readonly KeybindsMenu _menu;

    public KeybindsMenuTests()
    {
        _app = new RoadieApp(_fs, new ListLog(), @"C:\Game\UserData\Roadie");
        _menu = new KeybindsMenu(_app);
    }

    [Fact]
    public void Lists_every_action_with_its_key()
    {
        var rows = _menu.Keybinds();
        Assert.Equal(2, rows.Count);
        Assert.Equal(new KeybindRow(Keybinds.RescanAlternative, "Rescan songs (alternative)", null, null, Keybinds.Rescan), rows[1]);
        var row = rows[0];
        Assert.Equal(new KeybindRow(Keybinds.Rescan, "Rescan songs", new KeyCombo("F7"), new KeyCombo("F7")), row);
        Assert.True(row.IsDefault);
        Assert.Equal("F7", row.KeyText);
    }

    [Fact]
    public void Sets_a_key_saves_it_and_applies_it_straight_away()
    {
        var r = _menu.Set(Keybinds.Rescan, "ctrl+r");
        Assert.Equal(new MenuResult(true, "Rescan songs is now Ctrl+R"), r);
        Assert.Equal(new KeyCombo("R", Ctrl: true), _app.Settings.Keybinds.Get(Keybinds.Rescan));
        Assert.Contains("rescan = Ctrl+R", _fs.Text(_app.SettingsPath), StringComparison.Ordinal);
        Assert.False(_menu.Keybinds()[0].IsDefault);
    }

    [Fact]
    public void Clears_and_resets_a_key()
    {
        Assert.Equal(new MenuResult(true, "Rescan songs has no key now"), _menu.Clear(Keybinds.Rescan));
        Assert.Equal("None", _menu.Keybinds()[0].KeyText);
        Assert.Equal(new MenuResult(true, "Rescan songs is back to F7"), _menu.Reset(Keybinds.Rescan));
        Assert.Equal(new KeyCombo("F7"), _app.Settings.Keybinds.Get(Keybinds.Rescan));
    }

    [Fact]
    public void Resets_every_key()
    {
        _menu.Set(Keybinds.Rescan, "F9");
        Assert.Equal(new MenuResult(true, "All keybinds are back to their usual keys"), _menu.ResetAll());
        Assert.True(_menu.Keybinds().All(r => r.IsDefault));
    }

    [Fact]
    public void Refuses_bad_keys_reserved_keys_and_unknown_actions()
    {
        Assert.Equal(MenuResult.Failed("'Hyper' isn't Ctrl, Shift or Alt"), _menu.Set(Keybinds.Rescan, "Hyper+R"));
        Assert.Equal(MenuResult.Failed("Alt+F4 closes the game"), _menu.Set(Keybinds.Rescan, "Alt+F4"));
        Assert.Equal(MenuResult.Failed("Roadie has no action called 'fly'"), _menu.Set("fly", "F9"));
        Assert.Equal(MenuResult.Failed("Roadie has no action called 'fly'"), _menu.Clear("fly"));
        Assert.Equal(MenuResult.Failed("Roadie has no action called 'fly'"), _menu.Reset("fly"));
        Assert.False(_fs.FileExists(_app.SettingsPath));
    }

    [Fact]
    public void Keeps_the_old_keys_when_saving_fails()
    {
        _fs.Failures[_app.SettingsPath] = new IOException("disk full");
        Assert.False(_menu.Set(Keybinds.Rescan, "F9").Ok);
        Assert.False(_menu.ResetAll().Ok);
        Assert.Equal(new KeyCombo("F7"), _app.Settings.Keybinds.Get(Keybinds.Rescan));
    }

    [Fact]
    public void Keeps_keys_across_a_restart()
    {
        _menu.Set(Keybinds.Rescan, "F9");
        var restarted = new RoadieApp(_fs, new ListLog(), @"C:\Game\UserData\Roadie");
        restarted.LoadSettings();
        Assert.Equal(new KeyCombo("F9"), restarted.Settings.Keybinds.Get(Keybinds.Rescan));
    }
}
