using Roadie.Input;
using Roadie.Menus;
using Roadie.Tests.Support;
using Roadie.Updates;

namespace Roadie.Tests.Menus;

public class RoadieScreenTests
{
    private const string Data = @"C:\Game\UserData\Roadie";

    private readonly MemoryFileSystem _fs = new();
    private readonly RoadieApp _app;
    private readonly SettingsMenu _settings;
    private readonly GameKeybindsMenu _game;
    private readonly UpdateChecker _updates;
    private readonly RoadieScreen _screen;
    private string _latest = "v1.0.0";

    public RoadieScreenTests()
    {
        _app = new RoadieApp(_fs, new ListLog(), Data);
        _settings = new SettingsMenu(_app);
        _game = new GameKeybindsMenu(_app);
        _updates = new UpdateChecker("1.0.0", _ => new WebReply(200, "{\"tag_name\":\"" + _latest + "\"}"), new ListLog());
        _screen = new RoadieScreen(_settings, new KeybindsMenu(_app), _game, _updates);
        _fs.AddDir(_app.SongsDir);
    }

    private string SettingsFile => _fs.Text(_app.SettingsPath);

    private void Press(params ScreenButton[] buttons)
    {
        foreach (var b in buttons)
        {
            _screen.Handle(b);
        }
    }

    private void OpenOn(ScreenTab tab)
    {
        _screen.Open();
        if (tab == ScreenTab.Keybinds)
        {
            Press(ScreenButton.Right);
        }
    }

    [Fact]
    public void Opens_on_song_folders_with_the_first_row_selected()
    {
        _screen.Open();
        Assert.True(_screen.IsOpen);
        Assert.Equal(ScreenTab.SongFolders, _screen.Tab);
        Assert.Equal(0, _screen.Selected);
        Assert.Null(_screen.Message);
        Assert.Null(_screen.Request);
    }

    [Fact]
    public void Ignores_input_while_closed()
    {
        Assert.False(_screen.Handle(ScreenButton.Down));
        Assert.Equal(0, _screen.Selected);
    }

    [Fact]
    public void Lists_roadies_folder_the_players_folders_then_add_and_rescan()
    {
        _fs.AddDir(@"D:\CH").AddFile(@"D:\CH\Song\song.ini", "[song]\nname = A\nartist = B\n").AddFile(@"D:\CH\Song\notes.mid").AddFile(@"D:\CH\Song\song.ogg");
        _settings.AddFolder(@"D:\CH");
        _settings.AddFolder(@"E:\Gone");
        _app.Rescan();
        _settings.AddFolder(@"F:\New");
        _screen.Open();

        var rows = _screen.Rows;
        Assert.Equal(
            new[] { RowKind.Folder, RowKind.Folder, RowKind.Folder, RowKind.Folder, RowKind.AddFolder, RowKind.Rescan },
            rows.Select(r => r.Kind));
        Assert.Equal(_app.SongsDir + "  (Roadie's Songs folder)", rows[0].Text);
        Assert.Equal("0 songs", rows[0].Detail);
        Assert.Equal(@"D:\CH", rows[1].Text);
        Assert.Equal("1 song", rows[1].Detail);
        Assert.Equal(new ScreenRow(RowKind.Folder, @"E:\Gone", null, "Can't scan: folder not found", true), rows[2]);
        Assert.Equal("Not scanned yet", rows[3].Detail);
        Assert.False(rows[3].Problem);
    }

    [Fact]
    public void Moves_up_and_down_and_wraps_around()
    {
        _screen.Open();
        Press(ScreenButton.Up);
        Assert.Equal(_screen.Rows.Count - 1, _screen.Selected);
        Press(ScreenButton.Down);
        Assert.Equal(0, _screen.Selected);
        Press(ScreenButton.Down, ScreenButton.Down);
        Assert.Equal(2, _screen.Selected);
    }

    [Fact]
    public void Left_and_right_switch_tabs_and_start_at_the_top()
    {
        _screen.Open();
        Press(ScreenButton.Down, ScreenButton.Right);
        Assert.Equal(ScreenTab.Keybinds, _screen.Tab);
        Assert.Equal(0, _screen.Selected);
        Press(ScreenButton.Left);
        Assert.Equal(ScreenTab.SongFolders, _screen.Tab);
        Press(ScreenButton.Left);
        Assert.Equal(ScreenTab.Updates, _screen.Tab);
        Press(ScreenButton.Right);
        Assert.Equal(ScreenTab.SongFolders, _screen.Tab);
        Assert.Equal(new[] { "Song Folders", "Keybinds", "Display", "Updates" }, RoadieScreen.Tabs.Select(RoadieScreen.TabName));
    }

    [Fact]
    public void Back_closes_and_opening_again_starts_fresh()
    {
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Back);
        Assert.False(_screen.IsOpen);
        _screen.Open();
        Assert.Equal(ScreenTab.SongFolders, _screen.Tab);
    }

    [Fact]
    public void Adds_a_folder_from_the_picker_and_selects_it()
    {
        _screen.Open();
        Press(ScreenButton.Down, ScreenButton.Select); // "Add a song folder"
        Assert.Equal(new PickFolderRequest(null, null), _screen.Request);
        Assert.Equal(RoadieScreen.PickingMessage, _screen.Message);

        Assert.False(_screen.Handle(ScreenButton.Down)); // waiting for the picker
        _screen.FolderPicked(@"D:\Clone Hero\Songs");

        Assert.Null(_screen.Request);
        Assert.False(_screen.MessageIsError);
        Assert.Equal(@"Added D:\Clone Hero\Songs. Rescan to load its songs.", _screen.Message);
        Assert.Equal(@"D:\Clone Hero\Songs", _screen.SelectedRow.Text);
        Assert.Contains(@"D:\Clone Hero\Songs", SettingsFile, StringComparison.Ordinal);
    }

    [Fact]
    public void Cancelling_the_picker_changes_nothing()
    {
        _screen.Open();
        Press(ScreenButton.Down, ScreenButton.Select);
        _screen.FolderPicked(null);
        Assert.Null(_screen.Request);
        Assert.Null(_screen.Message);
        Assert.Empty(_app.Settings.Folders);
    }

    [Fact]
    public void Shows_why_a_picked_folder_was_refused()
    {
        _screen.Open();
        Press(ScreenButton.Down, ScreenButton.Select);
        _screen.FolderPicked(_app.SongsDir);
        Assert.True(_screen.MessageIsError);
        Assert.Empty(_app.Settings.Folders);
    }

    [Fact]
    public void Changes_a_folder_starting_the_picker_where_it_is()
    {
        _settings.AddFolder(@"D:\Old");
        _screen.Open();
        Press(ScreenButton.Down, ScreenButton.Select);
        Assert.Equal(new PickFolderRequest(1, @"D:\Old"), _screen.Request);
        _screen.FolderPicked(@"D:\New");
        Assert.Equal(@"D:\New", _app.Settings.Folders.Single().Path);
        Assert.Equal(1, _screen.Selected);
    }

    [Fact]
    public void Roadies_own_folder_cant_be_changed_or_removed()
    {
        _screen.Open();
        Press(ScreenButton.Select);
        Assert.Null(_screen.Request);
        Assert.True(_screen.MessageIsError);
        Assert.StartsWith("Roadie's own Songs folder can't be changed", _screen.Message, StringComparison.Ordinal);

        Press(ScreenButton.Remove);
        Assert.Equal("Roadie's own Songs folder can't be removed", _screen.Message);
        Assert.Equal(2, _screen.Rows.Count - 1); // nothing removed: own folder, add, rescan
    }

    [Fact]
    public void Removing_a_folder_asks_first()
    {
        _settings.AddFolder(@"D:\A");
        _settings.AddFolder(@"D:\B");
        _screen.Open();
        Press(ScreenButton.Down, ScreenButton.Down, ScreenButton.Remove);
        Assert.Equal(@"Remove D:\B from Roadie? Your songs stay where they are.", _screen.Message);
        Assert.Equal(new[] { ScreenButton.Remove, ScreenButton.Back }, _screen.Hints.Select(h => h.Button));

        Assert.False(_screen.Handle(ScreenButton.Down)); // only remove or keep
        Press(ScreenButton.Back);
        Assert.Null(_screen.Message);
        Assert.Equal(2, _app.Settings.Folders.Count);
        Assert.True(_screen.IsOpen);

        Press(ScreenButton.Remove, ScreenButton.Remove);
        Assert.Equal(new[] { @"D:\A" }, _app.Settings.Folders.Select(f => f.Path));
        Assert.DoesNotContain(@"D:\B", SettingsFile, StringComparison.Ordinal);
        Assert.Equal(2, _screen.Selected);
        Assert.Equal(RowKind.AddFolder, _screen.SelectedRow.Kind);
    }

    [Fact]
    public void Select_also_confirms_a_removal()
    {
        _settings.AddFolder(@"D:\A");
        _screen.Open();
        Press(ScreenButton.Down, ScreenButton.Remove, ScreenButton.Select);
        Assert.Empty(_app.Settings.Folders);
    }

    [Fact]
    public void Remove_and_reset_do_nothing_on_rows_without_them()
    {
        _screen.Open();
        Press(ScreenButton.Down);
        Assert.False(_screen.Handle(ScreenButton.Remove));
        Assert.False(_screen.Handle(ScreenButton.Reset));
    }

    [Fact]
    public void Rescans_through_the_mod_and_shows_the_result()
    {
        _screen.Open();
        Press(ScreenButton.Up, ScreenButton.Select);
        Assert.IsType<RescanRequest>(_screen.Request);
        Assert.Equal("Rescanning...", _screen.Message);
        Assert.Empty(_screen.Hints);

        _screen.Rescanned(_settings.Rescan());
        Assert.Null(_screen.Request);
        Assert.Equal("Found 0 song(s)", _screen.Message);
        Assert.Equal("0 songs", _screen.Rows[0].Detail);
    }

    [Fact]
    public void Shows_a_failed_rescan_as_an_error()
    {
        _screen.Open();
        Press(ScreenButton.Up, ScreenButton.Select);
        _screen.Rescanned(MenuResult.Failed("Rescan failed: boom"));
        Assert.True(_screen.MessageIsError);
        Assert.Equal("Rescan failed: boom", _screen.Message);
    }

    [Fact]
    public void Ignores_results_nobody_asked_for()
    {
        _screen.Open();
        _screen.FolderPicked(@"D:\X");
        _screen.KeyCaptured(new KeyCombo("R"));
        _screen.Rescanned(new MenuResult(true, "Found 3 song(s)"));
        Assert.Null(_screen.Message);
        Assert.Empty(_app.Settings.Folders);
        Assert.Equal(new KeyCombo("F7"), _app.Settings.Keybinds.Get(Keybinds.Rescan));
    }

    [Fact]
    public void Lists_keybinds_with_their_keys_then_reset_all()
    {
        OpenOn(ScreenTab.Keybinds);
        Assert.Equal(
            new[]
            {
                new ScreenRow(RowKind.Keybind, "Rescan songs", "F7", null, false, Keybinds.Rescan, Keybinds.RescanAlternative, "None"),
                new ScreenRow(RowKind.ResetKeybinds, "Reset all keybinds", null, null, false),
            },
            _screen.Rows);
    }

    [Fact]
    public void Changes_a_keybind_to_the_next_key_pressed()
    {
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Select);
        Assert.Equal(new CaptureKeyRequest(Keybinds.Rescan, "Rescan songs"), _screen.Request);
        Assert.Equal("Press the new key for Rescan songs (Esc to cancel)", _screen.Message);
        Assert.Equal(new[] { ScreenButton.Back }, _screen.Hints.Select(h => h.Button));

        _screen.KeyCaptured(new KeyCombo("R", Ctrl: true));
        Assert.Equal("Rescan songs is now Ctrl+R", _screen.Message);
        Assert.Equal(new ScreenRow(RowKind.Keybind, "Rescan songs", "Ctrl+R", "Default: F7", false, Keybinds.Rescan, Keybinds.RescanAlternative, "None"), _screen.Rows[0]);
        Assert.Contains("Ctrl+R", SettingsFile, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_key_the_game_or_windows_needs()
    {
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Select);
        _screen.KeyCaptured(new KeyCombo("Enter"));
        Assert.True(_screen.MessageIsError);
        Assert.Equal(new KeyCombo("F7"), _app.Settings.Keybinds.Get(Keybinds.Rescan));
    }

    [Fact]
    public void Cancelling_a_capture_keeps_the_key()
    {
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Select);
        _screen.KeyCaptured(null);
        Assert.Null(_screen.Request);
        Assert.Equal(new KeyCombo("F7"), _app.Settings.Keybinds.Get(Keybinds.Rescan));
    }

    [Fact]
    public void Clears_and_resets_a_keybind()
    {
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Remove);
        Assert.Equal("None", _screen.Rows[0].Value);
        Assert.Equal("Rescan songs has no key now", _screen.Message);
        Press(ScreenButton.Reset);
        Assert.Equal("F7", _screen.Rows[0].Value);
        Assert.Equal("Rescan songs is back to F7", _screen.Message);
    }

    [Fact]
    public void Lists_the_games_keybinds_in_groups_and_skips_the_group_names()
    {
        _game.SetBindings(GameBindings.Parse(GameControlsJson.Default));
        OpenOn(ScreenTab.Keybinds);
        Assert.Equal(new[] { "Roadie", "Menus", "Guitar", "Drums" }, _screen.Rows.Where(r => r.Kind == RowKind.Header).Select(r => r.Text));
        Assert.Equal("Rescan songs", _screen.SelectedRow.Text);
        Press(ScreenButton.Down);
        Assert.Equal("Menu/Green/1", _screen.SelectedRow.Id);
        Press(ScreenButton.Up, ScreenButton.Up);
        Assert.Equal(RowKind.ResetKeybinds, _screen.SelectedRow.Kind);
    }

    [Fact]
    public void Changes_clears_and_resets_one_of_the_games_keybinds()
    {
        _game.SetBindings(GameBindings.Parse(GameControlsJson.Default));
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Down, ScreenButton.Select);
        Assert.Equal(new CaptureKeyRequest("Menu/Green/1", "Green", true), _screen.Request);
        _screen.KeyCaptured(new KeyCombo("G")); // only for Roadie's own
        Assert.NotNull(_screen.Request);
        _screen.GameKeyCaptured("G");
        Assert.Equal("Green is now G", _screen.Message);
        Assert.Equal(("G", "Default: 1"), (_screen.SelectedRow.Value, _screen.SelectedRow.Detail));

        Press(ScreenButton.Remove);
        Assert.Equal("None", _screen.SelectedRow.Value);
        Press(ScreenButton.Reset);
        Assert.Equal(("1", null), (_screen.SelectedRow.Value, _screen.SelectedRow.Detail));

        Press(ScreenButton.Select);
        _screen.GameKeyCaptured(null);
        Assert.Null(_screen.Message);
        _screen.GameKeyCaptured("G"); // nobody asked
        Assert.Equal("1", _screen.SelectedRow.Value);

        _game.Set("Menu/Green/1", "G");
        Press(ScreenButton.Up, ScreenButton.Up, ScreenButton.Select);
        Assert.Empty(_app.Settings.GameKeys);
    }

    [Fact]
    public void Left_and_right_reach_the_alternative_keys_then_the_other_tab()
    {
        _game.SetBindings(GameBindings.Parse(GameControlsJson.Default));
        OpenOn(ScreenTab.Keybinds);
        Assert.False(_screen.OnAlternative);
        Press(ScreenButton.Right);
        Assert.True(_screen.OnAlternative);
        Press(ScreenButton.Select);
        Assert.Equal(new CaptureKeyRequest(Keybinds.RescanAlternative, "Rescan songs (alternative)"), _screen.Request);
        _screen.KeyCaptured(new KeyCombo("F9"));
        Assert.Equal(("F7", "F9"), (_screen.SelectedRow.Value, _screen.SelectedRow.Alternative));

        Press(ScreenButton.Down, ScreenButton.Select); // stays in the column
        Assert.Equal(new CaptureKeyRequest("Menu/Green/1/alt", "Green (alternative)", true), _screen.Request);
        _screen.GameKeyCaptured("G");
        Assert.Equal(("1", "G"), (_screen.SelectedRow.Value, _screen.SelectedRow.Alternative));
        Press(ScreenButton.Remove);
        Assert.Equal(("1", "None"), (_screen.SelectedRow.Value, _screen.SelectedRow.Alternative));

        Press(ScreenButton.Left);
        Assert.False(_screen.OnAlternative);
        Press(ScreenButton.Right, ScreenButton.Right);
        Assert.Equal(ScreenTab.Display, _screen.Tab);
        Assert.False(_screen.OnAlternative);
    }

    [Fact]
    public void Roadies_keys_cant_be_ones_the_game_uses()
    {
        _game.SetBindings(GameBindings.Parse(GameControlsJson.Default));
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Select);
        _screen.KeyCaptured(new KeyCombo("A"));
        Assert.Equal("A is already used for Drums: Red Pad", _screen.Message);
        Press(ScreenButton.Select);
        _screen.KeyCaptured(new KeyCombo("A", Ctrl: true));
        Assert.Equal("Rescan songs is now Ctrl+A", _screen.Message);
    }

    [Fact]
    public void Resets_every_keybind()
    {
        _app.Settings.Keybinds.Set(Keybinds.Rescan, new KeyCombo("R", Alt: true));
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Down, ScreenButton.Select);
        Assert.Equal("All keybinds are back to their usual keys", _screen.Message);
        Assert.Equal("F7", _screen.Rows[0].Value);
    }

    [Fact]
    public void Shows_a_settings_file_that_cant_be_saved()
    {
        _fs.Failures[_app.SettingsPath] = new IOException("disk full");
        OpenOn(ScreenTab.Keybinds);
        Press(ScreenButton.Remove);
        Assert.True(_screen.MessageIsError);
        Assert.Contains("disk full", _screen.Message, StringComparison.Ordinal);
        Assert.Equal("F7", _screen.Rows[0].Value);
    }

    [Fact]
    public void Hints_follow_the_selected_row()
    {
        _settings.AddFolder(@"D:\A");
        _screen.Open();
        string Labels() => string.Join(",", _screen.Hints.Select(h => h.Button + "=" + h.Label));

        Assert.Equal("Left=Switch tab,Back=Back", Labels()); // Roadie's own folder
        Press(ScreenButton.Down);
        Assert.Equal("Select=Change,Remove=Remove,Left=Switch tab,Back=Back", Labels());
        Press(ScreenButton.Down);
        Assert.Equal("Select=Add,Left=Switch tab,Back=Back", Labels());
        Press(ScreenButton.Down);
        Assert.Equal("Select=Rescan,Left=Switch tab,Back=Back", Labels());
        Press(ScreenButton.Right);
        Assert.Equal("Select=Change,Remove=Clear,Reset=Default,Left=Alternative, tab,Back=Back", Labels());
        Press(ScreenButton.Down);
        Assert.Equal("Select=Reset all,Left=Switch tab,Back=Back", Labels());
    }

    [Fact]
    public void Switching_tabs_clears_the_message()
    {
        _screen.Open();
        Press(ScreenButton.Select);
        Assert.NotNull(_screen.Message);
        Press(ScreenButton.Right);
        Assert.Null(_screen.Message);
    }

    [Fact]
    public void Handles_many_folders()
    {
        for (var i = 0; i < 40; i++)
        {
            _settings.AddFolder(@"D:\Songs" + i);
        }

        _screen.Open();
        Assert.Equal(43, _screen.Rows.Count);
        Press(ScreenButton.Up, ScreenButton.Up, ScreenButton.Up);
        Assert.Equal(@"D:\Songs39", _screen.SelectedRow.Text);
    }

    // ---- mouse ----

    [Fact]
    public void Clicking_a_folder_selects_it_and_clicking_it_again_changes_it()
    {
        _settings.AddFolder(@"D:\CH");
        _screen.Open();
        Assert.True(_screen.Click(new RowTarget(1)));
        Assert.Equal(1, _screen.Selected);
        Assert.Null(_screen.Request);
        Assert.True(_screen.Click(new RowTarget(1)));
        Assert.IsType<PickFolderRequest>(_screen.Request);
    }

    [Fact]
    public void Clicking_the_footer_works_on_the_selected_row()
    {
        _settings.AddFolder(@"D:\CH");
        _screen.Open();
        _screen.Click(new RowTarget(1));
        _screen.Click(new ButtonTarget(ScreenButton.Remove));
        Assert.False(_screen.Click(new RowTarget(0))); // still asking
        Assert.Single(_app.Settings.Folders);
        _screen.Click(new ButtonTarget(ScreenButton.Remove));
        Assert.Empty(_app.Settings.Folders);
        _screen.Click(new ButtonTarget(ScreenButton.Back));
        Assert.False(_screen.IsOpen);
        Assert.False(_screen.Click(new RowTarget(0)));
    }

    [Fact]
    public void Clicking_an_action_does_it_straight_away()
    {
        _screen.Open();
        Assert.True(_screen.Click(new RowTarget(2)));
        Assert.IsType<RescanRequest>(_screen.Request);
        Assert.False(_screen.Click(new TabTarget(ScreenTab.Keybinds))); // busy
    }

    [Fact]
    public void Clicking_a_key_waits_for_a_new_one()
    {
        _game.SetBindings(GameBindings.Parse(GameControlsJson.Default));
        _screen.Open();
        Assert.True(_screen.Click(new TabTarget(ScreenTab.Keybinds)));
        Assert.False(_screen.Click(new TabTarget(ScreenTab.Keybinds)));
        Assert.False(_screen.Click(new RowTarget(0))); // a group's name
        var green = _screen.Rows.ToList().FindIndex(r => r.Id == "FiveFretGuitar/Green/1");

        _screen.Click(new RowTarget(green, true));
        Assert.Equal("FiveFretGuitar/Green/1/alt", Assert.IsType<CaptureKeyRequest>(_screen.Request).Action);
        Assert.True(_screen.Click(new ButtonTarget(ScreenButton.Back)));
        Assert.Null(_screen.Request);
        Assert.True(_screen.IsOpen);
        Assert.True(_screen.OnAlternative);

        _screen.Click(new RowTarget(green, false));
        Assert.Equal("FiveFretGuitar/Green/1", Assert.IsType<CaptureKeyRequest>(_screen.Request).Action);
        Assert.True(_screen.CancelCapture());
        Assert.False(_screen.CancelCapture());
    }

    [Fact]
    public void Ignores_a_click_on_a_row_that_is_gone()
    {
        _screen.Open();
        Assert.False(_screen.Click(new RowTarget(50)));
        Assert.Equal(0, _screen.Selected);
    }

    [Fact]
    public void Checks_for_updates_and_offers_the_download()
    {
        _latest = "v1.1.0";
        _screen.Open();
        Press(ScreenButton.Left);
        Assert.Equal(new[] { RowKind.CheckForUpdates, RowKind.AutomaticUpdateCheck }, _screen.Rows.Select(r => r.Kind));
        Assert.Equal("You have Roadie 1.0.0. Not checked yet", _screen.Rows[0].Detail);

        Press(ScreenButton.Select);
        Assert.IsType<CheckForUpdatesRequest>(_screen.Request);
        Assert.False(_screen.Handle(ScreenButton.Down)); // busy
        _screen.UpdatesChecked(_updates.Check());
        Assert.Null(_screen.Request);
        Assert.Equal("Roadie 1.1.0 is out (you have 1.0.0)", _screen.Message);

        Press(ScreenButton.Up);
        Assert.Equal("Get Roadie 1.1.0", _screen.SelectedRow.Text);
        Press(ScreenButton.Select);
        Assert.Equal(new OpenPageRequest(UpdateChecker.DownloadPage), _screen.Request);
        _screen.PageOpened("no browser");
        Assert.True(_screen.MessageIsError);
        Assert.Equal("Couldn't open your browser. Go to " + UpdateChecker.DownloadPage, _screen.Message);
        Press(ScreenButton.Select);
        _screen.PageOpened(null);
        Assert.False(_screen.MessageIsError);
    }

    [Fact]
    public void Says_when_there_is_an_update()
    {
        Assert.Null(_screen.UpdateNotice);
        _latest = "v2.0.0";
        _updates.Check();
        Assert.Equal("Roadie 2.0.0 is out.", _screen.UpdateNotice);
        _screen.Open();
        Assert.Equal("Roadie 2.0.0 is out. See the Updates tab.", _screen.Message);
    }

    [Fact]
    public void Turns_the_fps_counter_on_and_off()
    {
        _screen.Open();
        Assert.True(_screen.Click(new TabTarget(ScreenTab.Display)));
        Assert.Equal(("FPS counter", "Off"), (_screen.SelectedRow.Text, _screen.SelectedRow.Detail));
        Assert.Contains(new ScreenHint(ScreenButton.Select, "Turn on"), _screen.Hints);
        Press(ScreenButton.Select);
        Assert.Equal("On", _screen.SelectedRow.Detail);
        Assert.True(_app.Settings.ShowFps);
        Assert.Equal("FPS counter on", _screen.Message);
        Assert.Contains("show_fps = true\n", SettingsFile, StringComparison.Ordinal);
        Assert.Contains(new ScreenHint(ScreenButton.Select, "Turn off"), _screen.Hints);
        Press(ScreenButton.Select);
        Assert.False(_app.Settings.ShowFps);
        Assert.Contains("show_fps = false\n", SettingsFile, StringComparison.Ordinal);
    }

    [Fact]
    public void The_fps_counter_stays_off_if_settings_cant_be_saved()
    {
        _fs.Failures[_app.SettingsPath] = new IOException("disk full");
        _screen.Open();
        _screen.Click(new TabTarget(ScreenTab.Display));
        Press(ScreenButton.Select);
        Assert.True(_screen.MessageIsError);
        Assert.False(_app.Settings.ShowFps);
    }

    [Fact]
    public void Turns_the_automatic_update_check_off_and_on()
    {
        _screen.Open();
        Press(ScreenButton.Left, ScreenButton.Down);
        Assert.Equal("On", _screen.SelectedRow.Detail);
        Press(ScreenButton.Select);
        Assert.Equal("Off", _screen.SelectedRow.Detail);
        Assert.Contains("check_for_updates = false\n", SettingsFile, StringComparison.Ordinal);
        Press(ScreenButton.Select);
        Assert.Equal("On", _screen.SelectedRow.Detail);
        Assert.Contains("check_for_updates = true\n", SettingsFile, StringComparison.Ordinal);
    }
}
