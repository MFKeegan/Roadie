using Roadie.Input;
using Roadie.Menus;

namespace Roadie.Tests.Menus;

public class ScreenInputTests
{
    [Theory]
    [InlineData("Up", "Press", ScreenButton.Up)]
    [InlineData("Up", "Repeat", ScreenButton.Up)]
    [InlineData("JumpUp", "Press", ScreenButton.Up)]
    [InlineData("Down", "Repeat", ScreenButton.Down)]
    [InlineData("JumpDown", "Press", ScreenButton.Down)]
    [InlineData("Left", "Press", ScreenButton.Left)]
    [InlineData("Right", "Press", ScreenButton.Right)]
    [InlineData("Green", "Press", ScreenButton.Select)]
    [InlineData("Red", "Press", ScreenButton.Back)]
    [InlineData("Yellow", "Press", ScreenButton.Remove)]
    [InlineData("Blue", "Press", ScreenButton.Reset)]
    public void Maps_the_games_menu_actions(string action, string state, ScreenButton expected) =>
        Assert.Equal(expected, ScreenInput.FromGame(action, state));

    [Theory]
    [InlineData("Green", "Release")]
    [InlineData("Green", "Hold")]
    [InlineData("Green", "Repeat")] // holding a fret doesn't press it again and again
    [InlineData("Left", "Repeat")]
    [InlineData("Up", "Release")]
    [InlineData("Orange", "Press")]
    [InlineData("Start", "Press")]
    [InlineData("Select", "Press")]
    [InlineData("JumpStart", "Press")]
    [InlineData("", "")]
    public void Ignores_the_rest(string action, string state) =>
        Assert.Null(ScreenInput.FromGame(action, state));

    [Fact]
    public void Takes_an_input_handed_to_two_handlers_once()
    {
        var input = new ScreenInput();
        Assert.Equal(ScreenButton.Down, input.Game("Down", "Press", 12.5, 1.0));
        Assert.Null(input.Game("Down", "Press", 12.5, 1.0));
        Assert.Equal(ScreenButton.Down, input.Game("Down", "Repeat", 12.9, 1.4));
        Assert.Equal(ScreenButton.Down, input.Game("Down", "Press", 13.5, 2.0));
    }

    [Fact]
    public void Takes_a_key_that_arrives_both_ways_once()
    {
        var input = new ScreenInput();
        Assert.Equal(ScreenButton.Select, input.Keyboard(ScreenButton.Select, 5.0));
        Assert.Null(input.Game("Green", "Press", 99, 5.05));
        Assert.Equal(ScreenButton.Back, input.Game("Red", "Press", 100, 5.1));
        Assert.Null(input.Keyboard(ScreenButton.Back, 5.15));
    }

    [Fact]
    public void Takes_quick_presses_from_the_same_source()
    {
        var input = new ScreenInput();
        Assert.Equal(ScreenButton.Down, input.Keyboard(ScreenButton.Down, 1.0));
        Assert.Equal(ScreenButton.Down, input.Keyboard(ScreenButton.Down, 1.05));
        Assert.Equal(ScreenButton.Select, input.Game("Green", "Press", 1, 1.1));
        Assert.Equal(ScreenButton.Select, input.Game("Green", "Press", 2, 1.15));
    }

    [Fact]
    public void Takes_the_other_source_again_once_the_moment_has_passed()
    {
        var input = new ScreenInput();
        input.Keyboard(ScreenButton.Select, 1.0);
        Assert.Equal(ScreenButton.Select, input.Game("Green", "Press", 7, 1.01 + ScreenInput.SameMomentSeconds));
    }

    [Fact]
    public void Every_button_has_a_keyboard_key_the_mod_knows()
    {
        foreach (var button in Enum.GetValues<ScreenButton>())
        {
            var key = ScreenInput.KeyboardKeys.Single(k => k.Button == button).Key;
            Assert.NotEqual(0, Keys.VirtualKey(key));
        }

        Assert.Equal("Esc", ScreenInput.KeyName(ScreenButton.Back));
        Assert.Equal("Del", ScreenInput.KeyName(ScreenButton.Remove));
        Assert.Equal("Enter", ScreenInput.KeyName(ScreenButton.Select));
        Assert.Equal("Green", ScreenInput.GameName(ScreenButton.Select));
        Assert.Equal("Red", ScreenInput.GameName(ScreenButton.Back));
        Assert.Equal("Yellow", ScreenInput.GameName(ScreenButton.Remove));
        Assert.Equal("Blue", ScreenInput.GameName(ScreenButton.Reset));
        Assert.Equal("Up", ScreenInput.GameName(ScreenButton.Up));
    }
}
