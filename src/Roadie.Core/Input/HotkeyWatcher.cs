namespace Roadie.Input;

/// <summary>Turns "is this key down right now?" checks, made once a frame, into one
/// press per keybind. A keybind fires when its key goes down while exactly its
/// modifiers are held, and fires again only after the key is let go.</summary>
public sealed class HotkeyWatcher
{
    public const int VkShift = 0x10;
    public const int VkControl = 0x11;
    public const int VkAlt = 0x12;

    private readonly Func<int, bool> _isDown;
    private readonly HashSet<string> _held = new(StringComparer.Ordinal);

    /// <param name="isDown">Whether a virtual key is down (GetAsyncKeyState in the game).</param>
    public HotkeyWatcher(Func<int, bool> isDown) => _isDown = isDown;

    /// <summary>Checks every keybind; returns the actions pressed since the last call.</summary>
    public List<string> Poll(Keybinds keybinds, bool focused = true)
    {
        var pressed = new List<string>();
        foreach (var action in Keybinds.Actions)
        {
            var down = focused && keybinds.Get(action.Id) is { } key && IsDown(key);
            if (down && _held.Add(action.Id))
            {
                pressed.Add(action.Id);
            }
            else if (!down)
            {
                _held.Remove(action.Id);
            }
        }

        return pressed;
    }

    private bool IsDown(KeyCombo key) =>
        key.VirtualKey != 0
        && _isDown(key.VirtualKey)
        && _isDown(VkControl) == key.Ctrl
        && _isDown(VkShift) == key.Shift
        && _isDown(VkAlt) == key.Alt;
}
