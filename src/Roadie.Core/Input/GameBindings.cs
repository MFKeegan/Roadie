using System.Text;
using System.Text.Json;

namespace Roadie.Input;

/// <summary>One of the game's keyboard bindings.</summary>
/// <param name="Map">The group of controls it's in: Menu, FiveFretGuitar, ...</param>
/// <param name="Index">Its position among all the action's bindings, which is how Unity
/// overrides it.</param>
/// <param name="Part">Which part of a combined binding it is (like "up"), or empty.</param>
/// <param name="Default">The game's own key for it.</param>
/// <param name="Groups">The control schemes it belongs to.</param>
public sealed record GameBinding(string Map, string Action, int Index, string Part, GameKey Default, IReadOnlyList<string> Groups)
{
    private const string AlternativeSuffix = "/alt";

    /// <summary>How Unity changes the key's input, which an alternative key has to copy.</summary>
    public string Interactions { get; init; } = string.Empty;

    /// <inheritdoc cref="Interactions"/>
    public string Processors { get; init; } = string.Empty;

    /// <summary>How many bindings its action has, for every kind of device.</summary>
    public int ActionBindings { get; init; }

    /// <summary>Part of a combined binding can't have an alternative key of its own.</summary>
    public bool CanHaveAlternative => Part.Length == 0;

    /// <summary>How settings.ini refers to its alternative key.</summary>
    public string AlternativeId => Id + AlternativeSuffix;

    /// <summary>Whether text from settings.ini looks like an <see cref="Id"/> or
    /// <see cref="AlternativeId"/>.</summary>
    public static bool IsId(string id) =>
        (id.EndsWith(AlternativeSuffix, StringComparison.OrdinalIgnoreCase) ? id[..^AlternativeSuffix.Length] : id).Split('/').Length == 3;

    /// <summary>How settings.ini refers to it. It names the usual key rather than the index,
    /// which can move when a game update adds a binding.</summary>
    public string Id => Map + "/" + Action + "/" + Default.Name;
}

/// <summary>Reads the game's controls, as Unity's Input System describes them in JSON
/// (InputActionAsset.ToJson).</summary>
public static class GameBindings
{
    private static readonly Dictionary<string, string> MapNames = new(StringComparer.Ordinal)
    {
        ["Settings"] = "General",
        ["Menu"] = "Menus",
        ["FiveFretGuitar"] = "Guitar",
        ["FourLaneDrums"] = "Drums",
        ["FourLaneGamepad"] = "Gamepad (4 lanes)",
        ["FiveLaneGamepad"] = "Gamepad (5 lanes)",
    };

    /// <summary>Every binding to a keyboard key, in the game's order.</summary>
    /// <exception cref="JsonException">The text isn't an action asset.</exception>
    public static List<GameBinding> Parse(string json)
    {
        var found = new List<GameBinding>();
        using var doc = JsonDocument.Parse(json);
        foreach (var map in Items(doc.RootElement, "maps"))
        {
            var mapName = Text(map, "name");
            if (mapName == "NjConsole")
            {
                continue; // the developers' debug console
            }

            var order = Items(map, "actions").Select(a => Text(a, "name")).ToList();
            var bindings = new List<GameBinding>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var binding in Items(map, "bindings"))
            {
                var action = Text(binding, "action");
                counts.TryGetValue(action, out var index);
                counts[action] = index + 1;
                if (GameKeys.FromPath(Text(binding, "path")) is { } key)
                {
                    var part = binding.TryGetProperty("isPartOfComposite", out var p) && p.ValueKind == JsonValueKind.True
                        ? Text(binding, "name")
                        : string.Empty;
                    bindings.Add(new GameBinding(
                        mapName, action, index, part, key, Text(binding, "groups").Split(';', StringSplitOptions.RemoveEmptyEntries))
                    {
                        Interactions = Text(binding, "interactions"),
                        Processors = Text(binding, "processors"),
                    });
                }
            }

            found.AddRange(bindings.OrderBy(b => order.IndexOf(b.Action)).Select(b => b with { ActionBindings = counts[b.Action] }));
        }

        return found;
    }

    public static string MapLabel(string map) => MapNames.TryGetValue(map, out var name) ? name : Words(map);

    /// <summary>"StrumUp" as "Strum Up", "Lane3Alt" as "Lane 3 Alt".</summary>
    public static string Words(string name)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && (char.IsUpper(name[i]) || (char.IsDigit(name[i]) && !char.IsDigit(name[i - 1]))))
            {
                sb.Append(' ');
            }

            sb.Append(name[i]);
        }

        return sb.ToString();
    }

    private static IEnumerable<JsonElement> Items(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
            : Enumerable.Empty<JsonElement>();

    private static string Text(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : string.Empty;
}
