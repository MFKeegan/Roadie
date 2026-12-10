namespace Roadie.Menus;

/// <summary>Where a button press came from. The mod reads the game's own menu input
/// (whatever the player has bound: guitar, gamepad, keyboard) and also a few keyboard keys
/// straight from Windows (Enter, Esc, arrows, Delete), since not every keyboard key reaches
/// the game's menus.</summary>
public enum InputSource
{
    Game,
    Keyboard,
}

/// <summary>Turns input into <see cref="ScreenButton"/> presses, once each. The same key
/// often arrives both ways (Enter is the game's "green" too), so a press is dropped when
/// the other source reported the same button just before.</summary>
public sealed class ScreenInput
{
    /// <summary>How long one key press can take to arrive through both sources.</summary>
    public const double SameMomentSeconds = 0.2;

    private readonly Dictionary<ScreenButton, (InputSource Source, double Time)> _last = new();
    private (string Action, double Time)? _lastGameInput;

    /// <summary>The button for one of the game's menu inputs, or null when the screen
    /// doesn't use it. <paramref name="action"/> and <paramref name="state"/> are the
    /// names of the game's MenuAction and MenuInputState values.</summary>
    public static ScreenButton? FromGame(string action, string state)
    {
        var press = state == "Press";
        var repeat = state == "Repeat";
        return action switch
        {
            "Up" or "JumpUp" when press || repeat => ScreenButton.Up,
            "Down" or "JumpDown" when press || repeat => ScreenButton.Down,
            "Left" when press => ScreenButton.Left,
            "Right" when press => ScreenButton.Right,
            "Green" when press => ScreenButton.Select,
            "Red" when press => ScreenButton.Back,
            "Yellow" when press => ScreenButton.Remove,
            "Blue" when press => ScreenButton.Reset,
            _ => null,
        };
    }

    /// <summary>The keyboard keys read straight from Windows, and their buttons.</summary>
    public static IReadOnlyList<(string Key, ScreenButton Button)> KeyboardKeys { get; } = new[]
    {
        ("Up", ScreenButton.Up),
        ("Down", ScreenButton.Down),
        ("Left", ScreenButton.Left),
        ("Right", ScreenButton.Right),
        ("Enter", ScreenButton.Select),
        ("Escape", ScreenButton.Back),
        ("Delete", ScreenButton.Remove),
        ("Backspace", ScreenButton.Reset),
    };

    /// <summary>The keyboard key shown in the footer for a button.</summary>
    public static string KeyName(ScreenButton button) =>
        KeyboardKeys.First(k => k.Button == button).Key switch
        {
            "Escape" => "Esc",
            "Delete" => "Del",
            var key => key,
        };

    /// <summary>The game's name for a button, shown in the footer next to the key.</summary>
    public static string GameName(ScreenButton button) => button switch
    {
        ScreenButton.Select => "Green",
        ScreenButton.Back => "Red",
        ScreenButton.Remove => "Yellow",
        ScreenButton.Reset => "Blue",
        _ => button.ToString(),
    };

    /// <summary>One of the game's menu inputs. The game can hand the same input to more
    /// than one handler: <paramref name="time"/> (the input's own timestamp) tells repeats
    /// apart.</summary>
    public ScreenButton? Game(string action, string state, double time, double now)
    {
        if (_lastGameInput is { } last && last.Action == action + "/" + state && last.Time.Equals(time))
        {
            return null;
        }

        _lastGameInput = (action + "/" + state, time);
        return FromGame(action, state) is { } button && Accept(button, InputSource.Game, now) ? button : null;
    }

    /// <summary>A keyboard key read from Windows went down.</summary>
    public ScreenButton? Keyboard(ScreenButton button, double now) =>
        Accept(button, InputSource.Keyboard, now) ? button : null;

    private bool Accept(ScreenButton button, InputSource source, double now)
    {
        if (_last.TryGetValue(button, out var last) && last.Source != source && now - last.Time < SameMomentSeconds)
        {
            return false;
        }

        _last[button] = (source, now);
        return true;
    }
}
