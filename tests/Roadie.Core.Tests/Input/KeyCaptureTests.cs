using Roadie.Input;

namespace Roadie.Tests.Input;

public class KeyCaptureTests
{
    private readonly HashSet<int> _down = new();
    private readonly KeyCapture _capture;

    public KeyCaptureTests() => _capture = new KeyCapture(_down.Contains);

    private void Hold(params string[] keys)
    {
        foreach (var k in keys)
        {
            _down.Add(k switch
            {
                "Ctrl" => HotkeyWatcher.VkControl,
                "Shift" => HotkeyWatcher.VkShift,
                "Alt" => HotkeyWatcher.VkAlt,
                _ => Keys.VirtualKey(k),
            });
        }
    }

    [Fact]
    public void Waits_for_held_keys_to_be_let_go_first()
    {
        Hold("Enter");
        Assert.Equal(CaptureState.WaitingForRelease, _capture.Poll());
        Assert.Equal(CaptureState.WaitingForRelease, _capture.Poll());
        _down.Clear();
        Assert.Equal(CaptureState.Listening, _capture.Poll());
    }

    [Fact]
    public void Captures_the_next_key()
    {
        _capture.Poll();
        Assert.Equal(CaptureState.Listening, _capture.Poll());
        Hold("F8");
        Assert.Equal(CaptureState.Done, _capture.Poll());
        Assert.Equal(new KeyCombo("F8"), _capture.Key);
    }

    [Fact]
    public void Captures_modifiers_held_with_it()
    {
        _capture.Poll();
        Hold("Ctrl", "Shift");
        Assert.Equal(CaptureState.Listening, _capture.Poll()); // modifiers alone aren't a key
        Hold("R");
        Assert.Equal(CaptureState.Done, _capture.Poll());
        Assert.Equal(new KeyCombo("R", Ctrl: true, Shift: true), _capture.Key);
    }

    [Fact]
    public void Alt_counts_too()
    {
        _capture.Poll();
        Hold("Alt", "1");
        _capture.Poll();
        Assert.Equal(new KeyCombo("1", Alt: true), _capture.Key);
    }

    [Fact]
    public void Escape_cancels()
    {
        _capture.Poll();
        Hold("Escape", "R");
        Assert.Equal(CaptureState.Cancelled, _capture.Poll());
        Assert.Null(_capture.Key);
    }

    [Fact]
    public void A_held_modifier_delays_listening()
    {
        Hold("Shift");
        Assert.Equal(CaptureState.WaitingForRelease, _capture.Poll());
    }

    [Fact]
    public void Stays_finished()
    {
        _capture.Poll();
        Hold("F9");
        _capture.Poll();
        _down.Clear();
        Hold("F10");
        Assert.Equal(CaptureState.Done, _capture.Poll());
        Assert.Equal(new KeyCombo("F9"), _capture.Key);
    }

    [Fact]
    public void Can_capture_every_key_roadie_knows()
    {
        foreach (var name in Keys.Names.Where(n => n != "Escape"))
        {
            var down = new HashSet<int>();
            var capture = new KeyCapture(down.Contains);
            capture.Poll();
            down.Add(Keys.VirtualKey(name));
            Assert.Equal(CaptureState.Done, capture.Poll());
            Assert.Equal(name, capture.Key!.Value.Key);
        }
    }
}
