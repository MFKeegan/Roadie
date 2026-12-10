using Roadie.Input;
using Roadie.Settings;

namespace Roadie.Menus;

/// <summary>A row in the list of the game's keybinds.</summary>
/// <param name="Section">The group it's listed under, like "Guitar".</param>
/// <param name="Key">The current key's name, or empty for none.</param>
/// <param name="AlternativeId">What to call its alternative key when changing it, or null if
/// it can't have one.</param>
/// <param name="Alternative">The alternative key's name, or empty for none.</param>
public sealed record GameKeybindRow(
    string Id, string Section, string Label, string Key, string Default, string? AlternativeId, string Alternative);

/// <summary>The game's own keybinds in the Keybinds menu. The game's files aren't touched:
/// changes are kept in settings.ini and applied to the game's controls while it runs.</summary>
public sealed class GameKeybindsMenu
{
    private readonly RoadieApp _app;
    private List<Control> _controls = new();

    public GameKeybindsMenu(RoadieApp app) => _app = app;

    /// <summary>Tells the menu what the game's keyboard bindings are. Until then it has none.</summary>
    public void SetBindings(IEnumerable<GameBinding> bindings)
    {
        var controls = new List<Control>();
        foreach (var b in bindings)
        {
            // The same key for the same action in two control schemes is one row.
            if (controls.Find(c => SameId(c.Binding.Id, b.Id)) is { } same)
            {
                same.Groups.UnionWith(b.Groups);
                continue;
            }

            var label = GameBindings.Words(b.Action) + (b.Part.Length > 0 ? " (" + b.Part + ")" : string.Empty);
            var number = controls.Count(c => c.Binding.Map == b.Map && c.Binding.Action == b.Action && c.Binding.Part == b.Part) + 1;
            controls.Add(new Control(b, new HashSet<string>(b.Groups, StringComparer.Ordinal), number == 1 ? label : label + " " + number));
        }

        _controls = controls;
    }

    public List<GameKeybindRow> Keybinds() =>
        _controls.Select(c => new GameKeybindRow(
            c.Binding.Id,
            GameBindings.MapLabel(c.Binding.Map),
            c.Label,
            KeyOf(_app.Settings, new Slot(c, false)),
            c.Binding.Default.Name,
            c.Binding.CanHaveAlternative ? c.Binding.AlternativeId : null,
            KeyOf(_app.Settings, new Slot(c, true)))).ToList();

    /// <summary>What the game uses a key for, like "Guitar: Green", or null.</summary>
    public string? UsedFor(string key) =>
        Keybinds().Where(r => r.Key == key || r.Alternative == key).Select(r => r.Section + ": " + r.Label).FirstOrDefault();

    /// <summary>Gives a control a new key, or a new alternative key. If another control in the
    /// same group has that key, the two swap.</summary>
    public MenuResult Set(string id, string key) => Change(id, _ => key, " is now ");

    /// <summary>Takes a control's key away.</summary>
    public MenuResult Clear(string id) => Change(id, _ => string.Empty, string.Empty);

    /// <summary>Puts the game's usual key back. Alternatives usually have none.</summary>
    public MenuResult Reset(string id) => Change(id, slot => slot.Default, " is back to ");

    private static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string KeyOf(UserSettings settings, Slot slot) =>
        settings.GameKeys.TryGetValue(slot.Id, out var key) ? key : slot.Default;

    private static void Store(UserSettings settings, Slot slot, string key)
    {
        if (key == slot.Default)
        {
            settings.GameKeys.Remove(slot.Id);
        }
        else
        {
            settings.GameKeys[slot.Id] = key;
        }
    }

    private IEnumerable<Slot> Slots() =>
        _controls.SelectMany(c => c.Binding.CanHaveAlternative
            ? new[] { new Slot(c, false), new Slot(c, true) }
            : new[] { new Slot(c, false) });

    private MenuResult Change(string id, Func<Slot, string> newKey, string did)
    {
        if (Slots().FirstOrDefault(s => SameId(s.Id, id)) is not { } slot)
        {
            return MenuResult.Failed("The game has no control called '" + id + "'");
        }

        var key = newKey(slot);
        var message = slot.Label + " has no key now";
        var copy = _app.Settings.Copy();
        if (key.Length > 0)
        {
            if (GameKeys.Find(key) is not { } known)
            {
                return MenuResult.Failed("'" + key + "' isn't a key Roadie knows");
            }

            key = known.Name;
            message = slot.Label + did + key;
            var roadie = Input.Keybinds.Actions.FirstOrDefault(a => copy.Keybinds.Get(a.Id) is { HasModifier: false } k && k.Key == key);
            if (roadie != null)
            {
                return MenuResult.Failed(key + " is already used for " + roadie.Label);
            }

            var old = KeyOf(copy, slot);
            foreach (var other in Slots().Where(o => Clashes(o, slot, key) && KeyOf(copy, o) == key).ToList())
            {
                Store(copy, other, old);
                message += ". " + other.Label + (old.Length > 0 ? " is now " + old : " has no key now");
            }
        }

        Store(copy, slot, key);
        if (_app.SaveSettings(copy) is { } error)
        {
            return MenuResult.Failed(error);
        }

        _app.Settings = copy;
        return new MenuResult(true, message);
    }

    /// <summary>Whether two controls can't share <paramref name="key"/>: they work at the same
    /// time (same group, same control scheme), and the game doesn't share it itself.</summary>
    private static bool Clashes(Slot a, Slot b, string key) =>
        a.Id != b.Id
        && a.Control.Binding.Map == b.Control.Binding.Map
        && (a.Control.Groups.Count == 0 || b.Control.Groups.Count == 0 || a.Control.Groups.Overlaps(b.Control.Groups))
        && !(a.Default == key && b.Default == key);

    private sealed record Control(GameBinding Binding, HashSet<string> Groups, string Label);

    /// <summary>A control's key, or its alternative key.</summary>
    private sealed record Slot(Control Control, bool Alternative)
    {
        public string Id => Alternative ? Control.Binding.AlternativeId : Control.Binding.Id;

        public string Label => Alternative ? Control.Label + " (alternative)" : Control.Label;

        public string Default => Alternative ? string.Empty : Control.Binding.Default.Name;
    }
}
