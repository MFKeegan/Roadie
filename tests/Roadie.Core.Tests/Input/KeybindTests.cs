using Roadie.Input;

namespace Roadie.Tests.Input;

public class KeyComboTests
{
    [Theory]
    [InlineData("F7", "F7")]
    [InlineData("f7", "F7")]
    [InlineData(" ctrl + shift + r ", "Ctrl+Shift+R")]
    [InlineData("Shift+Ctrl+R", "Ctrl+Shift+R")]
    [InlineData("control+alt+pgup", "Ctrl+Alt+PageUp")]
    [InlineData("Alt+Esc", "Alt+Escape")]
    [InlineData("numpad5", "Numpad5")]
    [InlineData("7", "7")]
    [InlineData("Ctrl+`", "Ctrl+Backquote")]
    [InlineData("F24", "F24")]
    public void Parses_and_writes_a_standard_form(string text, string expected) =>
        Assert.Equal(expected, KeyCombo.Parse(text).Unwrap().ToString());

    [Theory]
    [InlineData("", "no key given")]
    [InlineData("   ", "no key given")]
    [InlineData(null, "no key given")]
    [InlineData("F25", "'F25' isn't a key Roadie knows")]
    [InlineData("Ctrl+", "'Ctrl+' isn't a key Roadie knows")]
    [InlineData("+", "'+' isn't a key Roadie knows")]
    [InlineData("Hyper+Q", "'Hyper' isn't Ctrl, Shift or Alt")]
    [InlineData("Ctrl+F7+X", "'F7' isn't Ctrl, Shift or Alt")]
    [InlineData("Ctrl", "add a key after Ctrl, like Ctrl+F7")]
    [InlineData("Shift+Alt", "add a key after Alt, like Alt+F7")]
    public void Rejects(string? text, string error) => Assert.Equal(error, KeyCombo.Parse(text).Error);

    [Theory]
    [InlineData("F1", 0x70)]
    [InlineData("F7", 0x76)]
    [InlineData("F24", 0x87)]
    [InlineData("A", 0x41)]
    [InlineData("0", 0x30)]
    [InlineData("Numpad0", 0x60)]
    [InlineData("Escape", 0x1B)]
    [InlineData("Backquote", 0xC0)]
    public void Knows_each_keys_Windows_virtual_key_code(string key, int code) =>
        Assert.Equal(code, KeyCombo.Parse(key).Unwrap().VirtualKey);

    [Fact]
    public void Every_key_name_has_a_code_and_parses_to_itself()
    {
        foreach (var name in Keys.Names)
        {
            Assert.NotEqual(0, Keys.VirtualKey(name));
            Assert.Equal(name, KeyCombo.Parse(name).Unwrap().Key);
        }

        Assert.Equal(0, Keys.VirtualKey("Nope"));
    }
}

public class KeybindsTests
{
    [Fact]
    public void Starts_with_every_actions_usual_key()
    {
        var k = new Keybinds();
        foreach (var a in Keybinds.Actions)
        {
            Assert.Equal(a.Default, k.Get(a.Id));
        }
    }

    [Fact]
    public void Action_ids_are_unique_and_lowercase_with_unique_usual_keys()
    {
        Assert.Equal(Keybinds.Actions.Count, Keybinds.Actions.Select(a => a.Id).Distinct().Count());
        Assert.All(Keybinds.Actions, a => Assert.Equal(a.Id.ToLowerInvariant(), a.Id));
        var defaults = Keybinds.Actions.Where(a => a.Default != null).Select(a => a.Default).ToList();
        Assert.Equal(defaults.Count, defaults.Distinct().Count());
        Assert.All(Keybinds.Actions, a => Assert.Null(a.Default is { } d ? new Keybinds().Problem(a.Id, d) : null));
    }

    [Fact]
    public void Sets_and_clears_a_key()
    {
        var k = new Keybinds();
        Assert.Null(k.Set("RESCAN", new KeyCombo("F8")));
        Assert.Equal(new KeyCombo("F8"), k.Get(Keybinds.Rescan));
        Assert.Null(k.Set(Keybinds.Rescan, null));
        Assert.Null(k.Get(Keybinds.Rescan));
    }

    [Fact]
    public void Refuses_an_unknown_action() =>
        Assert.Equal("Roadie has no action called 'fly'", new Keybinds().Set("fly", new KeyCombo("F8")));

    [Theory]
    [InlineData("Escape", "Escape is used to move around the game's menus")]
    [InlineData("Enter", "Enter is used to move around the game's menus")]
    [InlineData("Up", "Up is used to move around the game's menus")]
    [InlineData("F12", "Steam takes screenshots with F12")]
    [InlineData("Alt+F4", "Alt+F4 closes the game")]
    [InlineData("Alt+Tab", "Alt+Tab switches windows")]
    [InlineData("Alt+Enter", "Alt+Enter switches full screen")]
    [InlineData("Shift+Tab", "Shift+Tab opens the Steam overlay")]
    public void Refuses_keys_the_game_Windows_or_Steam_use(string key, string why)
    {
        var k = new Keybinds();
        Assert.Equal(why, k.Set(Keybinds.Rescan, KeyCombo.Parse(key).Unwrap()));
        Assert.Equal(new KeyCombo("F7"), k.Get(Keybinds.Rescan));
    }

    [Fact]
    public void Allows_a_menu_key_with_a_modifier() =>
        Assert.Null(new Keybinds().Set(Keybinds.Rescan, new KeyCombo("Up", Ctrl: true)));

    [Fact]
    public void Copies_are_independent()
    {
        var k = new Keybinds();
        var copy = k.Copy();
        copy.Set(Keybinds.Rescan, null);
        Assert.Equal(new KeyCombo("F7"), k.Get(Keybinds.Rescan));
    }

    [Fact]
    public void Unknown_actions_have_no_key() => Assert.Null(new Keybinds().Get("fly"));
}

public class HotkeyWatcherTests
{
    private readonly HashSet<int> _down = new();
    private readonly Keybinds _keys = new();
    private readonly HotkeyWatcher _watcher;

    public HotkeyWatcherTests() => _watcher = new HotkeyWatcher(vk => _down.Contains(vk));

    private const int F7 = 0x76;

    [Fact]
    public void Fires_once_per_press()
    {
        Assert.Empty(_watcher.Poll(_keys));
        _down.Add(F7);
        Assert.Equal(new[] { Keybinds.Rescan }, _watcher.Poll(_keys));
        Assert.Empty(_watcher.Poll(_keys)); // still held
        _down.Remove(F7);
        Assert.Empty(_watcher.Poll(_keys));
        _down.Add(F7);
        Assert.Equal(new[] { Keybinds.Rescan }, _watcher.Poll(_keys));
    }

    [Fact]
    public void Needs_exactly_the_keybinds_modifiers()
    {
        _down.Add(F7);
        _down.Add(HotkeyWatcher.VkControl);
        Assert.Empty(_watcher.Poll(_keys)); // Ctrl+F7 isn't F7

        _keys.Set(Keybinds.Rescan, new KeyCombo("F7", Ctrl: true));
        Assert.Equal(new[] { Keybinds.Rescan }, _watcher.Poll(_keys));
        _down.Add(HotkeyWatcher.VkShift);
        _down.Remove(F7);
        _watcher.Poll(_keys);
        _down.Add(F7);
        Assert.Empty(_watcher.Poll(_keys)); // Ctrl+Shift+F7 isn't Ctrl+F7
        _down.Add(HotkeyWatcher.VkAlt);
        Assert.Empty(_watcher.Poll(_keys));
    }

    [Fact]
    public void Ignores_keys_while_the_game_isnt_focused()
    {
        _down.Add(F7);
        Assert.Empty(_watcher.Poll(_keys, focused: false));
        Assert.Equal(new[] { Keybinds.Rescan }, _watcher.Poll(_keys, focused: true));
    }

    [Fact]
    public void Does_nothing_for_an_action_without_a_key()
    {
        _keys.Set(Keybinds.Rescan, null);
        _down.Add(F7);
        Assert.Empty(_watcher.Poll(_keys));
    }
}
