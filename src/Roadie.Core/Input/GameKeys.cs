using System.Globalization;

namespace Roadie.Input;

/// <summary>A key the game's own controls can use.</summary>
/// <param name="Name">What Roadie calls it, in the menu and settings.ini.</param>
/// <param name="Control">Unity's name for it: the game's binding path is
/// <c>&lt;Keyboard&gt;/control</c>.</param>
/// <param name="Scan">Where it is on the keyboard (a scan code), for keys Unity goes by
/// position, so remapping works on layouts like AZERTY; otherwise 0.</param>
/// <param name="VirtualKey">Its Windows virtual-key code (on a US layout when it has a
/// <paramref name="Scan"/>), or 0 if Roadie can't tell it's pressed.</param>
public sealed record GameKey(string Name, string Control, int Scan, int VirtualKey);

/// <summary>Every keyboard key, by Roadie's name and by Unity's. Unlike Roadie's own
/// keybinds, the game's can be a Shift, Ctrl or Alt on its own.</summary>
public static class GameKeys
{
    private const string PathPrefix = "<Keyboard>/";

    public static IReadOnlyList<GameKey> All { get; } = Build();

    public static GameKey? Find(string name)
    {
        var canonical = Keys.Canonical(name) ?? name;
        return All.FirstOrDefault(k => string.Equals(k.Name, canonical, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The key in a Unity binding path like <c>&lt;Keyboard&gt;/leftShift</c>, or
    /// null if it's for something else.</summary>
    public static GameKey? FromPath(string path) =>
        path.StartsWith(PathPrefix, StringComparison.OrdinalIgnoreCase)
            ? All.FirstOrDefault(k => string.Equals(k.Control, path[PathPrefix.Length..], StringComparison.OrdinalIgnoreCase))
            : null;

    public static string Path(GameKey key) => PathPrefix + key.Control;

    private static List<GameKey> Build()
    {
        var keys = new List<GameKey>();
        void Row(int scan, params string[] names)
        {
            foreach (var name in names)
            {
                var control = name.Length == 1 ? name.ToLowerInvariant() : char.ToLowerInvariant(name[0]) + name[1..];
                keys.Add(new GameKey(name, control, scan++, Keys.VirtualKey(name)));
            }
        }

        Row(0x02, "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "Minus", "Equals");
        Row(0x10, "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "LeftBracket", "RightBracket");
        Row(0x1E, "A", "S", "D", "F", "G", "H", "J", "K", "L", "Semicolon", "Quote", "Backquote");
        Row(0x2B, "Backslash", "Z", "X", "C", "V", "B", "N", "M", "Comma", "Period", "Slash");

        void Add(string name, string control, int virtualKey) => keys.Add(new GameKey(name, control, 0, virtualKey));

        for (var i = 1; i <= 12; i++)
        {
            var n = i.ToString(CultureInfo.InvariantCulture);
            Add("F" + n, "f" + n, Keys.VirtualKey("F" + n));
        }

        for (var i = 0; i <= 9; i++)
        {
            var n = "umpad" + i.ToString(CultureInfo.InvariantCulture);
            Add("N" + n, "n" + n, Keys.VirtualKey("N" + n));
        }

        foreach (var name in new[]
        {
            "NumpadMultiply", "NumpadPlus", "NumpadMinus", "NumpadPeriod", "NumpadDivide",
            "Escape", "Space", "Enter", "Tab", "Backspace", "Insert", "Delete", "Home", "End",
            "PageUp", "PageDown", "ScrollLock", "Pause",
        })
        {
            Add(name, char.ToLowerInvariant(name[0]) + name[1..], Keys.VirtualKey(name));
        }

        Add("NumpadEnter", "numpadEnter", 0); // Windows reports it as Enter
        foreach (var arrow in new[] { "Up", "Down", "Left", "Right" })
        {
            Add(arrow, arrow.ToLowerInvariant() + "Arrow", Keys.VirtualKey(arrow));
        }

        Add("CapsLock", "capsLock", 0x14);
        Add("NumLock", "numLock", 0x90);
        Add("LeftShift", "leftShift", 0xA0);
        Add("RightShift", "rightShift", 0xA1);
        Add("LeftCtrl", "leftCtrl", 0xA2);
        Add("RightCtrl", "rightCtrl", 0xA3);
        Add("LeftAlt", "leftAlt", 0xA4);
        Add("RightAlt", "rightAlt", 0xA5);
        return keys;
    }
}
