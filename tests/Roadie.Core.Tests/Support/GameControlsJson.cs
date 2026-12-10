using System.Text.Json;

namespace Roadie.Tests.Support;

/// <summary>The game's controls in the shape of Unity's InputActionAsset.ToJson, with the
/// game's default keyboard keys for guitar and drums.</summary>
internal static class GameControlsJson
{
    public static string Default { get; } = Build(
        ("Menu", "Keyboard", new[] { ("Green", "1"), ("Red", "2"), ("Up", "upArrow"), ("Down", "downArrow"), ("Start", "escape tab") }),
        ("FiveFretGuitar", "Keyboard", new[]
        {
            ("Green", "1"), ("Red", "2"), ("Yellow", "3"), ("Blue", "4"), ("Orange", "5"),
            ("StrumUp", "enter"), ("StrumDown", "rightShift rightCtrl"),
            ("Power", "backspace"), ("Whammy", "semicolon slash"),
        }),
        ("FourLaneDrums", "Keyboard", new[]
        {
            ("RedPad", "a j"), ("YellowPad", "s k"), ("BluePad", "d l"), ("GreenPad", "f semicolon"),
            ("YellowCymbal", "w i"), ("BlueCymbal", "e o"), ("GreenCymbal", "q r u p"),
            ("Kick", "g h leftShift rightShift z x c v b n m comma period slash space"),
        }));

    /// <summary>Every action gets a gamepad binding first, so keyboard ones don't start at 0.</summary>
    public static string Build(params (string Map, string Groups, (string Action, string Keys)[] Actions)[] maps) =>
        JsonSerializer.Serialize(new
        {
            name = "Controls",
            maps = maps.Select(m => new
            {
                name = m.Map,
                actions = m.Actions.Select(a => new { name = a.Action, type = "Button" }),
                bindings = m.Actions.SelectMany(a => a.Keys.Split(' ').Select(k => "<Keyboard>/" + k).Prepend("<Gamepad>/buttonSouth")
                    .Select(path => new { name = string.Empty, path, action = a.Action, groups = m.Groups, isComposite = false, isPartOfComposite = false })),
            }),
            controlSchemes = Array.Empty<object>(),
        });
}
