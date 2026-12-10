namespace Roadie.Input;

/// <summary>What a key capture is waiting on, or how it ended.</summary>
public enum CaptureState
{
    /// <summary>Waiting for the keys held when the capture started to be let go.</summary>
    WaitingForRelease,

    /// <summary>Waiting for the player to press the new key.</summary>
    Listening,

    /// <summary>A key was pressed: see <see cref="KeyCapture.Key"/>.</summary>
    Done,

    /// <summary>The player pressed Escape.</summary>
    Cancelled,
}

/// <summary>Reads the next key combination the player presses, for the Keybinds menu.
/// Polled once a frame with "is this key down right now?" checks, like
/// <see cref="HotkeyWatcher"/>. Keys held when the capture starts (like the button that
/// started it) are ignored until they're let go.</summary>
public sealed class KeyCapture
{
    private static readonly int[] ModifierKeys = { HotkeyWatcher.VkControl, HotkeyWatcher.VkShift, HotkeyWatcher.VkAlt };
    private static readonly int Escape = Keys.VirtualKey("Escape");

    private readonly Func<int, bool> _isDown;
    private readonly (string Name, int Code)[] _keys;

    /// <param name="isDown">Whether a virtual key is down (GetAsyncKeyState in the game).</param>
    public KeyCapture(Func<int, bool> isDown)
    {
        _isDown = isDown;
        _keys = Keys.Names
            .Select(n => (n, Keys.VirtualKey(n)))
            .Where(k => k.Item2 != 0)
            .OrderBy(k => k.n, StringComparer.Ordinal)
            .ToArray();
    }

    public CaptureState State { get; private set; } = CaptureState.WaitingForRelease;

    /// <summary>The captured key, once <see cref="State"/> is <see cref="CaptureState.Done"/>.</summary>
    public KeyCombo? Key { get; private set; }

    public CaptureState Poll()
    {
        if (State is CaptureState.Done or CaptureState.Cancelled)
        {
            return State;
        }

        if (State == CaptureState.WaitingForRelease)
        {
            if (!AnyDown())
            {
                State = CaptureState.Listening;
            }

            return State;
        }

        if (_isDown(Escape))
        {
            State = CaptureState.Cancelled;
            return State;
        }

        foreach (var (name, code) in _keys)
        {
            if (code != Escape && _isDown(code))
            {
                Key = new KeyCombo(
                    name,
                    Ctrl: _isDown(HotkeyWatcher.VkControl),
                    Shift: _isDown(HotkeyWatcher.VkShift),
                    Alt: _isDown(HotkeyWatcher.VkAlt));
                State = CaptureState.Done;
                break;
            }
        }

        return State;
    }

    private bool AnyDown() =>
        ModifierKeys.Any(_isDown) || _keys.Any(k => _isDown(k.Code));
}
