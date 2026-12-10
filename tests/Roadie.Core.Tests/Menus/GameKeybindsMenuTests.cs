using Roadie.Input;
using Roadie.Menus;
using Roadie.Settings;
using Roadie.Tests.Support;

namespace Roadie.Tests.Menus;

public class GameKeybindsMenuTests
{
    private const string Green = "FiveFretGuitar/Green/1";
    private const string Red = "FiveFretGuitar/Red/2";

    private readonly MemoryFileSystem _fs = new();
    private readonly RoadieApp _app;
    private readonly GameKeybindsMenu _menu;

    public GameKeybindsMenuTests()
    {
        _app = new RoadieApp(_fs, new ListLog(), @"C:\Game\UserData\Roadie");
        _menu = new GameKeybindsMenu(_app);
        _menu.SetBindings(GameBindings.Parse(GameControlsJson.Default));
    }

    private string Key(string id) => _menu.Keybinds().Single(r => r.Id == id).Key;

    [Fact]
    public void Lists_every_key_numbering_an_actions_extra_ones()
    {
        var rows = _menu.Keybinds();
        Assert.Equal(new GameKeybindRow(Green, "Guitar", "Green", "1", "1", Green + "/alt", string.Empty), rows.Single(r => r.Id == Green));
        Assert.Equal(new[] { "Strum Down", "Strum Down 2" }, rows.Where(r => r.Id.Contains("StrumDown", StringComparison.Ordinal)).Select(r => r.Label));
        Assert.Equal(new[] { "Menus", "Guitar", "Drums" }, rows.Select(r => r.Section).Distinct());
    }

    [Fact]
    public void Saves_a_new_key_and_reads_it_back()
    {
        Assert.Equal(new MenuResult(true, "Green is now A"), _menu.Set(Green, "a"));
        Assert.Equal("A", Key(Green));
        Assert.Equal("1", Key("Menu/Green/1")); // other groups keep theirs
        var (settings, problems) = UserSettings.Parse(_fs.Text(_app.SettingsPath));
        Assert.Empty(problems);
        Assert.Equal("A", settings.GameKeys[Green]);
    }

    [Fact]
    public void Swaps_with_a_control_that_already_has_the_key()
    {
        Assert.Equal("Green is now 2. Red is now 1", _menu.Set(Green, "2").Message);
        Assert.Equal(("2", "1"), (Key(Green), Key(Red)));
        Assert.Equal("Green is back to 1. Red is now 2", _menu.Reset(Green).Message);
        Assert.Empty(_app.Settings.GameKeys);
    }

    [Fact]
    public void Clears_a_key_and_keeps_it_cleared()
    {
        Assert.Equal("Green has no key now", _menu.Clear(Green).Message);
        Assert.Equal(string.Empty, Key(Green));
        Assert.Equal(string.Empty, UserSettings.Parse(_fs.Text(_app.SettingsPath)).Settings.GameKeys[Green]);
        Assert.Equal("Green is now 2. Red has no key now", _menu.Set(Green, "2").Message);
    }

    [Fact]
    public void Refuses_roadies_own_keys_unknown_keys_and_unknown_controls()
    {
        Assert.Equal(MenuResult.Failed("F7 is already used for Rescan songs"), _menu.Set(Green, "F7"));
        Assert.False(_menu.Set(Green, "Banana").Ok);
        Assert.False(_menu.Set("No/Such/1", "A").Ok);
        Assert.Empty(_app.Settings.GameKeys);
    }

    [Fact]
    public void Keeps_the_old_key_when_settings_cant_be_saved()
    {
        _fs.Failures[_app.SettingsPath] = new IOException("disk full");
        Assert.False(_menu.Set(Green, "A").Ok);
        Assert.Equal("1", Key(Green));
    }

    [Fact]
    public void Keys_the_game_shares_itself_and_other_schemes_dont_swap()
    {
        _menu.SetBindings(GameBindings.Parse(GameControlsJson.Build(
            ("Menu", "One", new[] { ("Green", "enter"), ("Start", "enter") }))).Concat(GameBindings.Parse(GameControlsJson.Build(
            ("Menu", "Two", new[] { ("Green", "enter"), ("Blue", "b") })))));
        Assert.Equal(3, _menu.Keybinds().Count); // Green's Enter is in both schemes, listed once
        Assert.Equal("Start is now B", _menu.Set("Menu/Start/Enter", "B").Message); // Blue is in the other scheme
        Assert.Equal("Start is back to Enter", _menu.Reset("Menu/Start/Enter").Message);
        Assert.Equal("Enter", Key("Menu/Green/Enter"));
    }

    [Fact]
    public void Alternative_keys_start_empty_and_work_like_any_other()
    {
        var alt = Green + "/alt";
        string Alternative() => _menu.Keybinds().Single(r => r.Id == Green).Alternative;

        Assert.Equal("Green (alternative) is now Q", _menu.Set(alt, "q").Message);
        Assert.Equal(("1", "Q"), (Key(Green), Alternative()));
        Assert.Equal("Guitar: Green", _menu.UsedFor("Q"));
        var (saved, problems) = UserSettings.Parse(_fs.Text(_app.SettingsPath));
        Assert.Empty(problems);
        Assert.Equal("Q", saved.GameKeys[alt]);

        Assert.Equal("Red is now Q. Green (alternative) is now 2", _menu.Set(Red, "Q").Message);
        Assert.Equal("Green (alternative) has no key now", _menu.Reset(alt).Message);
        Assert.Equal("Red is back to 2", _menu.Reset(Red).Message);
        Assert.Empty(_app.Settings.GameKeys);
    }

    [Fact]
    public void Part_of_a_combined_binding_has_no_alternative()
    {
        _menu.SetBindings(new[] { new GameBinding("M", "Move", 1, "up", GameKeys.Find("W")!, Array.Empty<string>()) });
        Assert.Null(_menu.Keybinds().Single().AlternativeId);
        Assert.False(_menu.Set("M/Move/W/alt", "Q").Ok);
    }

    [Fact]
    public void Bad_lines_in_settings_are_reported_and_skipped()
    {
        var (settings, problems) = UserSettings.Parse("[game keybinds]\nnonsense = A\nM/A/1 = Banana\nM/B/2 = rightshift\n");
        Assert.Equal(2, problems.Count);
        Assert.Equal("RightShift", settings.GameKeys.Single().Value);
    }

    [Fact]
    public void Says_what_the_game_uses_a_key_for()
    {
        Assert.Equal("Drums: Red Pad", _menu.UsedFor("A"));
        Assert.Null(_menu.UsedFor("F9"));
    }
}
