using System.Text.Json;
using System.Text.Json.Nodes;

namespace Roadie.Menus;

/// <summary>What presses the Roadie screen's buttons: keyboard keys (read straight from
/// Windows, like keybinds), and the game's own menu controls for guitars, drums and gamepads.
/// The game's menu input handlers can't be patched (they take their input by reference, which
/// Il2CppInterop can't patch without crashing the game), so the screen gets its own copy of
/// the controls and checks them every frame.</summary>
public static class ScreenInput
{
    /// <summary>The game's group of menu controls.</summary>
    public const string MenuMap = "Menu";

    /// <summary>Controls added to the copy for the mouse wheel.</summary>
    public const string ScrollUp = "RoadieScrollUp";
    public const string ScrollDown = "RoadieScrollDown";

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

    /// <summary>The game's menu controls, by their names in <see cref="MenuMap"/>. Up and Down
    /// are a guitar's strum bar.</summary>
    public static IReadOnlyList<(string Action, ScreenButton Button)> ControllerActions { get; } = new[]
    {
        ("Green", ScreenButton.Select),
        ("Red", ScreenButton.Back),
        ("Yellow", ScreenButton.Remove),
        ("Blue", ScreenButton.Reset),
        ("Orange", ScreenButton.Right),
        ("Up", ScreenButton.Up),
        ("Down", ScreenButton.Down),
        ("Left", ScreenButton.Left),
        ("Right", ScreenButton.Right),
    };

    /// <summary>What the footer calls a button, for the device used last.</summary>
    public static string ButtonName(ScreenButton button, bool controller)
    {
        if (controller)
        {
            return button switch
            {
                ScreenButton.Left or ScreenButton.Right => "Orange",
                _ => ControllerActions.First(a => a.Button == button).Action,
            };
        }

        return button switch
        {
            ScreenButton.Left or ScreenButton.Right => "Left/Right",
            _ => KeyboardKeys.First(k => k.Button == button).Key switch
            {
                "Escape" => "Esc",
                "Delete" => "Del",
                var key => key,
            },
        };
    }

    /// <summary>Makes the screen's own controls from the game's (both as Unity's
    /// InputActionAsset JSON): the menu controls in <see cref="ControllerActions"/> without
    /// their keyboard keys, which the screen reads itself, plus the mouse wheel.</summary>
    /// <returns>Null if the game has no menu controls.</returns>
    /// <exception cref="JsonException">The text isn't an action asset.</exception>
    public static string? ControllerJson(string gameControls)
    {
        var root = JsonNode.Parse(gameControls) as JsonObject;
        var menu = (root?["maps"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(m => Text(m, "name") == MenuMap);
        if (menu == null)
        {
            return null;
        }

        var wanted = ControllerActions.Select(a => a.Action).ToHashSet(StringComparer.Ordinal);
        var actions = new JsonArray();
        foreach (var action in Objects(menu, "actions").Where(a => wanted.Contains(Text(a, "name"))))
        {
            actions.Add(Copy(action));
        }

        if (actions.Count == 0)
        {
            return null;
        }

        var bindings = new JsonArray();
        JsonObject? composite = null;
        foreach (var binding in Objects(menu, "bindings").Where(b => wanted.Contains(Text(b, "action"))))
        {
            if (Flag(binding, "isComposite"))
            {
                composite = binding; // only kept once one of its parts is
                continue;
            }

            var path = Text(binding, "path");
            if (path.StartsWith("<Keyboard>", StringComparison.OrdinalIgnoreCase) || path.StartsWith("<Mouse>", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (Flag(binding, "isPartOfComposite") && composite != null)
            {
                bindings.Add(Copy(composite));
                composite = null;
            }

            bindings.Add(Copy(binding));
        }

        foreach (var (name, path) in new[] { (ScrollUp, "<Mouse>/scroll/up"), (ScrollDown, "<Mouse>/scroll/down") })
        {
            actions.Add(new JsonObject { ["name"] = name, ["type"] = "Button" });
            bindings.Add(new JsonObject { ["path"] = path, ["action"] = name });
        }

        return new JsonObject
        {
            ["name"] = "Roadie",
            ["maps"] = new JsonArray(new JsonObject { ["name"] = MenuMap, ["actions"] = actions, ["bindings"] = bindings }),
            ["controlSchemes"] = new JsonArray(),
        }.ToJsonString();
    }

    private static JsonNode? Copy(JsonObject node) => JsonNode.Parse(node.ToJsonString());

    private static IEnumerable<JsonObject> Objects(JsonObject parent, string name) =>
        (parent[name] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>();

    private static string Text(JsonObject parent, string name) =>
        parent[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : string.Empty;

    private static bool Flag(JsonObject parent, string name) => parent[name] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
}
