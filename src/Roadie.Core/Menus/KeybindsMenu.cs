using Roadie.Input;
using Roadie.Settings;

namespace Roadie.Menus;

/// <summary>A row in the keybind list.</summary>
/// <param name="Key">The current key, or null for none.</param>
/// <param name="AlternativeTo">The action this is a second key for, or null.</param>
public sealed record KeybindRow(string Action, string Label, KeyCombo? Key, KeyCombo? Default, string? AlternativeTo = null)
{
    public bool IsDefault => Key == Default;

    /// <summary>The key as the menu shows it.</summary>
    public string KeyText => Key?.ToString() ?? "None";
}

/// <summary>What the in-game "Keybinds" menu does, apart from drawing it. Changes are
/// saved to settings.ini and apply straight away.</summary>
public sealed class KeybindsMenu
{
    private readonly RoadieApp _app;

    public KeybindsMenu(RoadieApp app) => _app = app;

    public List<KeybindRow> Keybinds() =>
        Input.Keybinds.Actions
            .Select(a => new KeybindRow(a.Id, a.Label, _app.Settings.Keybinds.Get(a.Id), a.Default, a.AlternativeTo))
            .ToList();

    /// <summary>Sets a keybind from text like "Ctrl+F7" (what the menu builds from the keys
    /// the player pressed).</summary>
    public MenuResult Set(string action, string? key)
    {
        if (Input.Keybinds.FindAction(action) is not { } a)
        {
            return MenuResult.Failed("Roadie has no action called '" + action + "'");
        }

        var combo = KeyCombo.Parse(key);
        return !combo.Ok
            ? MenuResult.Failed(combo.Error!)
            : Change(a, combo.Unwrap(), a.Label + " is now " + combo.Unwrap());
    }

    /// <summary>Removes an action's key.</summary>
    public MenuResult Clear(string action) =>
        Input.Keybinds.FindAction(action) is { } a
            ? Change(a, null, a.Label + " has no key now")
            : MenuResult.Failed("Roadie has no action called '" + action + "'");

    /// <summary>Puts an action's usual key back.</summary>
    public MenuResult Reset(string action) =>
        Input.Keybinds.FindAction(action) is { } a
            ? Change(a, a.Default, a.Label + " is back to " + (a.Default?.ToString() ?? "no key"))
            : MenuResult.Failed("Roadie has no action called '" + action + "'");

    /// <summary>Puts every usual key back, Roadie's and the game's.</summary>
    public MenuResult ResetAll()
    {
        var copy = _app.Settings.Copy();
        var keybinds = new Keybinds();
        foreach (var a in Input.Keybinds.Actions)
        {
            copy.Keybinds.Set(a.Id, null);
        }

        foreach (var a in Input.Keybinds.Actions)
        {
            copy.Keybinds.Set(a.Id, keybinds.Get(a.Id));
        }

        copy.GameKeys.Clear();
        return Save(copy, "All keybinds are back to their usual keys");
    }

    private MenuResult Change(KeybindAction action, KeyCombo? key, string message)
    {
        var copy = _app.Settings.Copy();
        if (copy.Keybinds.Set(action.Id, key) is { } problem)
        {
            return MenuResult.Failed(problem);
        }

        return Save(copy, message);
    }

    private MenuResult Save(UserSettings copy, string message)
    {
        if (_app.SaveSettings(copy) is { } error)
        {
            return MenuResult.Failed(error);
        }

        _app.Settings = copy;
        return new MenuResult(true, message);
    }
}
