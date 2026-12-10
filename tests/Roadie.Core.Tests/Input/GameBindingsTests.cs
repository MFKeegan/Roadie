using System.Text.Json;
using Roadie.Input;
using Roadie.Tests.Support;

namespace Roadie.Tests.Input;

public class GameBindingsTests
{
    [Fact]
    public void Reads_the_games_default_keys()
    {
        var bindings = GameBindings.Parse(GameControlsJson.Default);
        string KeysFor(string map, string action) =>
            string.Join(" ", bindings.Where(b => b.Map == map && b.Action == action).Select(b => b.Default.Name));

        Assert.Equal("1", KeysFor("FiveFretGuitar", "Green"));
        Assert.Equal("Enter", KeysFor("FiveFretGuitar", "StrumUp"));
        Assert.Equal("RightShift RightCtrl", KeysFor("FiveFretGuitar", "StrumDown"));
        Assert.Equal("Semicolon Slash", KeysFor("FiveFretGuitar", "Whammy"));
        Assert.Equal("Q R U P", KeysFor("FourLaneDrums", "GreenCymbal"));
        Assert.Equal("G H LeftShift RightShift Z X C V B N M Comma Period Slash Space", KeysFor("FourLaneDrums", "Kick"));
        Assert.Equal("Escape Tab", KeysFor("Menu", "Start"));
    }

    [Fact]
    public void Counts_positions_among_all_the_actions_bindings()
    {
        var strum = GameBindings.Parse(GameControlsJson.Default).Where(b => b.Action == "StrumDown").ToList();
        Assert.Equal(new[] { 1, 2 }, strum.Select(b => b.Index)); // 0 is the gamepad's
        Assert.Equal("FiveFretGuitar/StrumDown/RightCtrl", strum[1].Id);
        Assert.Equal(3, strum[0].ActionBindings);
    }

    [Fact]
    public void Lists_actions_in_the_games_order_whatever_order_the_bindings_are_in()
    {
        const string json = """
            {"maps":[{"name":"M","actions":[{"name":"A"},{"name":"B"}],"bindings":[
              {"path":"<Keyboard>/b","action":"B","groups":""},
              {"path":"2DVector","action":"A","isComposite":true},
              {"name":"up","path":"<Keyboard>/w","action":"A","groups":"X;Y","isPartOfComposite":true},
              {"path":"<Keyboard>/anyKey","action":"A"}]},
              {"name":"NjConsole","actions":[{"name":"T"}],"bindings":[{"path":"<Keyboard>/f1","action":"T"}]}]}
            """;
        var bindings = GameBindings.Parse(json);
        Assert.Equal(new[] { "M/A/W", "M/B/B" }, bindings.Select(b => b.Id));
        Assert.Equal(("up", 1), (bindings[0].Part, bindings[0].Index));
        Assert.Equal(new[] { "X", "Y" }, bindings[0].Groups);
        Assert.Empty(bindings[1].Groups);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"maps\":[{},3,{\"name\":1,\"bindings\":[{},null]}]}")]
    public void Copes_with_json_that_isnt_what_it_expects(string json) => Assert.Empty(GameBindings.Parse(json));

    [Fact]
    public void Bad_json_is_an_error() => Assert.ThrowsAny<JsonException>(() => GameBindings.Parse("nope"));

    [Theory]
    [InlineData("StrumUp", "Strum Up")]
    [InlineData("Lane3Alt", "Lane 3 Alt")]
    [InlineData("Green", "Green")]
    public void Splits_names_into_words(string name, string expected) => Assert.Equal(expected, GameBindings.Words(name));

    [Fact]
    public void Names_groups_for_players()
    {
        Assert.Equal("Guitar", GameBindings.MapLabel("FiveFretGuitar"));
        Assert.Equal("New Mode", GameBindings.MapLabel("NewMode"));
    }

    [Fact]
    public void Every_game_key_has_its_own_name_and_control_and_goes_to_a_path_and_back()
    {
        Assert.Equal(GameKeys.All.Count, GameKeys.All.Select(k => k.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(GameKeys.All.Count, GameKeys.All.Select(k => k.Control).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var key in GameKeys.All)
        {
            Assert.Same(key, GameKeys.FromPath(GameKeys.Path(key)));
            Assert.Same(key, GameKeys.Find(key.Name.ToLowerInvariant()));
            Assert.True(key.VirtualKey != 0 || key.Name == "NumpadEnter", key.Name);
        }
    }

    [Theory]
    [InlineData("A", "a", 0x1E)]
    [InlineData("0", "0", 0x0B)]
    [InlineData("Equals", "equals", 0x0D)]
    [InlineData("RightBracket", "rightBracket", 0x1B)]
    [InlineData("Backquote", "backquote", 0x29)]
    [InlineData("Z", "z", 0x2C)]
    [InlineData("Slash", "slash", 0x35)]
    [InlineData("Up", "upArrow", 0)]
    [InlineData("Numpad5", "numpad5", 0)]
    [InlineData("F12", "f12", 0)]
    public void Knows_unitys_names_and_where_keys_are(string name, string control, int scan)
    {
        var key = GameKeys.Find(name)!;
        Assert.Equal((control, scan), (key.Control, key.Scan));
    }

    [Fact]
    public void Captures_one_key_including_a_shift_on_its_own()
    {
        var down = new HashSet<string> { "Enter" };
        var capture = new GameKeyCapture(k => down.Contains(k.Name));
        Assert.Equal(CaptureState.WaitingForRelease, capture.Poll());
        down.Clear();
        Assert.Equal(CaptureState.Listening, capture.Poll());
        Assert.Equal(CaptureState.Listening, capture.Poll());
        down.Add("LeftShift");
        Assert.Equal(CaptureState.Done, capture.Poll());
        Assert.Equal("LeftShift", capture.Key);
        down.Clear();
        Assert.Equal(CaptureState.Done, capture.Poll());
    }

    [Fact]
    public void Escape_cancels_a_capture()
    {
        var down = new HashSet<string>();
        var capture = new GameKeyCapture(k => down.Contains(k.Name));
        capture.Poll();
        down.Add("Escape");
        Assert.Equal(CaptureState.Cancelled, capture.Poll());
        Assert.Null(capture.Key);
    }
}
