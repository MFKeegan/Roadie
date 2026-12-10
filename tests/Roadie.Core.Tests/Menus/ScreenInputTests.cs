using System.Text.Json;
using Roadie.Input;
using Roadie.Menus;
using Roadie.Tests.Support;

namespace Roadie.Tests.Menus;

public class ScreenInputTests
{
    [Fact]
    public void Every_button_has_one_key_the_mod_can_read()
    {
        foreach (var button in Enum.GetValues<ScreenButton>())
        {
            Assert.NotEqual(0, Keys.VirtualKey(ScreenInput.KeyboardKeys.Single(k => k.Button == button).Key));
        }
    }

    [Fact]
    public void Every_button_can_be_pressed_on_a_guitar() =>
        Assert.All(Enum.GetValues<ScreenButton>(), b => Assert.Contains(ScreenInput.ControllerActions, a => a.Button == b));

    [Theory]
    [InlineData(ScreenButton.Select, "Enter", "Green")]
    [InlineData(ScreenButton.Back, "Esc", "Red")]
    [InlineData(ScreenButton.Remove, "Del", "Yellow")]
    [InlineData(ScreenButton.Reset, "Backspace", "Blue")]
    [InlineData(ScreenButton.Right, "Left/Right", "Orange")]
    public void Names_buttons_for_the_footer(ScreenButton button, string keyboard, string controller)
    {
        Assert.Equal(keyboard, ScreenInput.ButtonName(button, false));
        Assert.Equal(controller, ScreenInput.ButtonName(button, true));
    }

    [Fact]
    public void Copies_the_games_menu_controls_without_the_keyboard()
    {
        var json = ScreenInput.ControllerJson(GameControlsJson.Default)!;
        Assert.Empty(GameBindings.Parse(json));
        using var doc = JsonDocument.Parse(json);
        var map = Assert.Single(doc.RootElement.GetProperty("maps").EnumerateArray());
        Assert.Equal(ScreenInput.MenuMap, map.GetProperty("name").GetString());
        Assert.Equal(
            new[] { "Green", "Red", "Up", "Down", ScreenInput.ScrollUp, ScreenInput.ScrollDown },
            map.GetProperty("actions").EnumerateArray().Select(a => a.GetProperty("name").GetString()));
        Assert.Equal(4, map.GetProperty("bindings").EnumerateArray().Count(b => b.GetProperty("path").GetString() == "<Gamepad>/buttonSouth"));
    }

    [Fact]
    public void Keeps_a_combined_binding_only_if_a_controller_uses_it()
    {
        const string json = """
            {"maps":[{"name":"Menu","actions":[{"name":"Up"}],"bindings":[
            {"name":"keys","path":"1DAxis","action":"Up","isComposite":true},
            {"name":"positive","path":"<Keyboard>/w","action":"Up","isPartOfComposite":true},
            {"name":"stick","path":"1DAxis","action":"Up","isComposite":true},
            {"name":"positive","path":"<Gamepad>/leftStick/up","action":"Up","isPartOfComposite":true}]}]}
            """;
        var copy = ScreenInput.ControllerJson(json)!;
        Assert.Contains("\"stick\"", copy);
        Assert.DoesNotContain("\"keys\"", copy);
    }

    [Fact]
    public void Has_no_controller_buttons_when_the_game_has_no_menu_controls() =>
        Assert.Null(ScreenInput.ControllerJson("""{"maps":[{"name":"Other"}]}"""));

    [Fact]
    public void Finds_the_topmost_thing_under_the_mouse()
    {
        var targets = new ScreenTargets();
        targets.Add(0, 0, 100, 20, new RowTarget(3));
        targets.Add(50, 0, 20, 20, new RowTarget(3, true));
        Assert.Equal(new RowTarget(3), targets.At(10, 10));
        Assert.Equal(new RowTarget(3, true), targets.At(55, 10));
        Assert.Null(targets.At(100, 10));
        targets.Clear();
        Assert.Null(targets.At(10, 10));
    }

    [Fact]
    public void Scrolls_with_the_selection_and_the_wheel()
    {
        var scroll = new ScreenScroll();
        int First(int selected, ScreenTab tab = ScreenTab.Keybinds)
        {
            scroll.Update(tab, selected, 30, 10);
            return scroll.First;
        }

        Assert.Equal(0, First(1));
        Assert.Equal(0, First(8));
        Assert.Equal(1, First(9));
        Assert.Equal(20, First(29));
        Assert.Equal(20, First(25));
        Assert.Equal(4, First(5));
        scroll.By(8);
        Assert.Equal(12, First(5)); // stays where the wheel put it
        scroll.By(100);
        Assert.Equal(20, First(5));
        Assert.Equal(5, First(6)); // the selection moved: back to it
        Assert.Equal(0, First(0, ScreenTab.SongFolders));
    }
}
