using System.Globalization;

namespace Roadie.Input;

/// <summary>A key with optional Ctrl, Shift and Alt, written like "Ctrl+F7".</summary>
public readonly record struct KeyCombo(string Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    /// <summary>Windows virtual-key code of <see cref="Key"/>.</summary>
    public int VirtualKey => Keys.VirtualKey(Key);

    public bool HasModifier => Ctrl || Shift || Alt;

    /// <summary>Parses "F7", "ctrl + shift + r", "Alt+PgUp" and so on. Modifiers can come in
    /// any order; the result is written in a standard form by <see cref="ToString"/>.</summary>
    public static Result<KeyCombo> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Result<KeyCombo>.Fail("no key given");
        }

        var parts = text!.Split('+').Select(p => p.Trim()).ToList();

        // "Ctrl++" or "+" means the plus key; it isn't supported, so say so plainly.
        if (parts.Any(p => p.Length == 0))
        {
            return Result<KeyCombo>.Fail("'" + text.Trim() + "' isn't a key Roadie knows");
        }

        bool ctrl = false, shift = false, alt = false;
        for (var i = 0; i < parts.Count - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl" or "control":
                    ctrl = true;
                    break;
                case "shift":
                    shift = true;
                    break;
                case "alt":
                    alt = true;
                    break;
                default:
                    return Result<KeyCombo>.Fail("'" + parts[i] + "' isn't Ctrl, Shift or Alt");
            }
        }

        var key = Keys.Canonical(parts[^1]);
        if (key == null)
        {
            return Keys.IsModifier(parts[^1])
                ? Result<KeyCombo>.Fail("add a key after " + parts[^1] + ", like " + parts[^1] + "+F7")
                : Result<KeyCombo>.Fail("'" + parts[^1] + "' isn't a key Roadie knows");
        }

        return Result<KeyCombo>.Success(new KeyCombo(key, ctrl, shift, alt));
    }

    public override string ToString()
    {
        var prefix = (Ctrl ? "Ctrl+" : string.Empty) + (Shift ? "Shift+" : string.Empty) + (Alt ? "Alt+" : string.Empty);
        return prefix + Key;
    }
}

/// <summary>Key names Roadie understands and their Windows virtual-key codes.</summary>
public static class Keys
{
    private static readonly Dictionary<string, int> Codes = Build();

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Esc"] = "Escape",
        ["Return"] = "Enter",
        ["Del"] = "Delete",
        ["Ins"] = "Insert",
        ["PgUp"] = "PageUp",
        ["PgDn"] = "PageDown",
        ["PageDn"] = "PageDown",
        ["ScrLk"] = "ScrollLock",
        ["Grave"] = "Backquote",
        ["Tilde"] = "Backquote",
        ["`"] = "Backquote",
        ["-"] = "Minus",
        ["="] = "Equals",
        ["["] = "LeftBracket",
        ["]"] = "RightBracket",
        ["\\"] = "Backslash",
        [";"] = "Semicolon",
        ["'"] = "Quote",
        [","] = "Comma",
        ["."] = "Period",
        ["/"] = "Slash",
        ["UpArrow"] = "Up",
        ["DownArrow"] = "Down",
        ["LeftArrow"] = "Left",
        ["RightArrow"] = "Right",
    };

    public static IReadOnlyCollection<string> Names => Codes.Keys;

    /// <summary>The standard spelling of a key name (case-insensitive, aliases allowed), or null.</summary>
    public static string? Canonical(string name)
    {
        if (Aliases.TryGetValue(name, out var alias))
        {
            name = alias;
        }

        return Codes.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
    }

    public static int VirtualKey(string key) => Codes.TryGetValue(key, out var code) ? code : 0;

    public static bool IsModifier(string name) =>
        name.ToLowerInvariant() is "ctrl" or "control" or "shift" or "alt";

    private static Dictionary<string, int> Build()
    {
        var codes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 1; i <= 24; i++)
        {
            codes["F" + i.ToString(CultureInfo.InvariantCulture)] = 0x6F + i; // VK_F1 = 0x70
        }

        for (var c = 'A'; c <= 'Z'; c++)
        {
            codes[c.ToString()] = c;
        }

        for (var d = 0; d <= 9; d++)
        {
            codes[d.ToString(CultureInfo.InvariantCulture)] = '0' + d;
            codes["Numpad" + d.ToString(CultureInfo.InvariantCulture)] = 0x60 + d;
        }

        codes["Backspace"] = 0x08;
        codes["Tab"] = 0x09;
        codes["Enter"] = 0x0D;
        codes["Pause"] = 0x13;
        codes["Escape"] = 0x1B;
        codes["Space"] = 0x20;
        codes["PageUp"] = 0x21;
        codes["PageDown"] = 0x22;
        codes["End"] = 0x23;
        codes["Home"] = 0x24;
        codes["Left"] = 0x25;
        codes["Up"] = 0x26;
        codes["Right"] = 0x27;
        codes["Down"] = 0x28;
        codes["Insert"] = 0x2D;
        codes["Delete"] = 0x2E;
        codes["NumpadMultiply"] = 0x6A;
        codes["NumpadPlus"] = 0x6B;
        codes["NumpadMinus"] = 0x6D;
        codes["NumpadPeriod"] = 0x6E;
        codes["NumpadDivide"] = 0x6F;
        codes["ScrollLock"] = 0x91;
        codes["Semicolon"] = 0xBA;
        codes["Equals"] = 0xBB;
        codes["Comma"] = 0xBC;
        codes["Minus"] = 0xBD;
        codes["Period"] = 0xBE;
        codes["Slash"] = 0xBF;
        codes["Backquote"] = 0xC0;
        codes["LeftBracket"] = 0xDB;
        codes["Backslash"] = 0xDC;
        codes["RightBracket"] = 0xDD;
        codes["Quote"] = 0xDE;
        return codes;
    }
}
