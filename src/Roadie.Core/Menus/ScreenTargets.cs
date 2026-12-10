namespace Roadie.Menus;

/// <summary>Something on the Roadie screen that can be clicked.</summary>
public abstract record ScreenTarget;

public sealed record TabTarget(ScreenTab Tab) : ScreenTarget;

/// <param name="Alternative">Which of a keybind's keys it is, or null for the row itself.</param>
public sealed record RowTarget(int Row, bool? Alternative = null) : ScreenTarget;

/// <summary>A hint in the footer: clicking it presses its button.</summary>
public sealed record ButtonTarget(ScreenButton Button) : ScreenTarget;

/// <summary>Where the clickable things are. The view fills it in as it draws.</summary>
public sealed class ScreenTargets
{
    private readonly List<(float X, float Y, float W, float H, ScreenTarget Target)> _targets = new();

    public void Clear() => _targets.Clear();

    public void Add(float x, float y, float w, float h, ScreenTarget target) => _targets.Add((x, y, w, h, target));

    /// <summary>The topmost target at a point, or null.</summary>
    public ScreenTarget? At(float x, float y)
    {
        var i = _targets.FindLastIndex(t => x >= t.X && x < t.X + t.W && y >= t.Y && y < t.Y + t.H);
        return i < 0 ? null : _targets[i].Target;
    }
}

/// <summary>Which rows of a long list are showing. The list follows the selection when that
/// moves, and otherwise stays where the mouse wheel put it.</summary>
public sealed class ScreenScroll
{
    private (ScreenTab Tab, int Selected)? _last;

    public int First { get; private set; }

    public void By(int rows) => First += rows;

    public void Update(ScreenTab tab, int selected, int count, int visible)
    {
        if (_last?.Tab != tab)
        {
            First = 0;
        }

        if (_last != (tab, selected))
        {
            // One more row on either side, so a group's name shows above its first keybind.
            _last = (tab, selected);
            First = Math.Clamp(First, Math.Min(selected + 2 - visible, selected - 1), selected - 1);
        }

        First = Math.Clamp(First, 0, Math.Max(0, count - visible));
    }
}
