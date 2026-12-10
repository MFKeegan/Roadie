namespace Roadie.Input;

/// <summary>Something a Roadie keybind can do.</summary>
/// <param name="AlternativeTo">The action this is a second key for, or null.</param>
public sealed record KeybindAction(string Id, string Label, KeyCombo? Default, string? AlternativeTo = null);

/// <summary>The player's keybinds: one key (or none) per action.</summary>
public sealed class Keybinds
{
    public const string Rescan = "rescan";
    public const string RescanAlternative = "rescan alt";

    /// <summary>Every action, in the order the Keybinds menu lists them.</summary>
    public static readonly IReadOnlyList<KeybindAction> Actions = new[]
    {
        new KeybindAction(Rescan, "Rescan songs", new KeyCombo("F7")),
        new KeybindAction(RescanAlternative, "Rescan songs (alternative)", null, Rescan),
    };

    // Keys the game, Windows or Steam already use. Menu navigation keys are left alone so
    // a keybind never fires while the player moves around a menu.
    private static readonly HashSet<string> ReservedKeys = new(StringComparer.Ordinal)
    {
        "Escape", "Enter", "Space", "Tab", "Backspace", "Up", "Down", "Left", "Right",
    };

    private static readonly Dictionary<KeyCombo, string> ReservedCombos = new()
    {
        [new KeyCombo("F12")] = "Steam takes screenshots with F12",
        [new KeyCombo("F4", Alt: true)] = "Alt+F4 closes the game",
        [new KeyCombo("Tab", Alt: true)] = "Alt+Tab switches windows",
        [new KeyCombo("Enter", Alt: true)] = "Alt+Enter switches full screen",
        [new KeyCombo("Tab", Shift: true)] = "Shift+Tab opens the Steam overlay",
    };

    private readonly Dictionary<string, KeyCombo?> _keys = new(StringComparer.Ordinal);

    public Keybinds()
    {
        foreach (var a in Actions)
        {
            _keys[a.Id] = a.Default;
        }
    }

    public static KeybindAction? FindAction(string id) =>
        Actions.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The action's key, or null when it has none.</summary>
    public KeyCombo? Get(string actionId) => _keys.TryGetValue(actionId, out var key) ? key : null;

    public Keybinds Copy()
    {
        var copy = new Keybinds();
        foreach (var (id, key) in _keys)
        {
            copy._keys[id] = key;
        }

        return copy;
    }

    /// <summary>Why <paramref name="key"/> can't be used for <paramref name="actionId"/>, or null.</summary>
    public string? Problem(string actionId, KeyCombo key)
    {
        if (ReservedCombos.TryGetValue(key, out var why))
        {
            return why;
        }

        if (!key.HasModifier && ReservedKeys.Contains(key.Key))
        {
            return key.Key + " is used to move around the game's menus";
        }

        foreach (var (id, other) in _keys)
        {
            if (id != actionId && other == key)
            {
                return key + " is already used for " + FindAction(id)!.Label;
            }
        }

        return null;
    }

    /// <summary>Sets an action's key (null for none). Returns why it can't, or null.</summary>
    public string? Set(string actionId, KeyCombo? key)
    {
        var action = FindAction(actionId);
        if (action == null)
        {
            return "Roadie has no action called '" + actionId + "'";
        }

        if (key is { } k && Problem(action.Id, k) is { } problem)
        {
            return problem;
        }

        _keys[action.Id] = key;
        return null;
    }
}
