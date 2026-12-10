using Roadie.Menus;
using UnityEngine;

namespace Roadie.Ui;

/// <summary>Draws the Roadie screen with Unity's immediate-mode GUI, over the game. Laid
/// out for 1920x1080 and scaled to the game's resolution.</summary>
internal sealed class ScreenView
{
    private const float Width = 1920f;
    private const float Height = 1080f;
    private const float PanelW = 1160f;
    private const float PanelH = 800f;
    private const float RowsH = 500f;

    // Keybind columns, measured from the right edge of the row
    private const float KeyW = 220f;
    private const float AlternativeX = KeyW + 8;
    private const float KeyX = AlternativeX + KeyW + 12;
    private const float DefaultX = KeyX + 230;

    private static readonly Color White = new(1f, 1f, 1f, 1f);
    private static readonly Color Dim = new(0.62f, 0.66f, 0.74f, 1f);
    private static readonly Color Accent = new(0.42f, 0.62f, 1f, 1f);
    private static readonly Color ErrorRed = new(1f, 0.45f, 0.42f, 1f);
    private static readonly Color Good = new(0.6f, 0.9f, 0.65f, 1f);

    private readonly Dictionary<string, Texture2D> _textures = new();
    private readonly Dictionary<(int Size, int Color), GUIStyle> _styles = new();
    private readonly ScreenTargets _targets = new();
    private readonly ScreenScroll _scroll = new();
    private ScreenTarget? _hovered;
    private float _scale;
    private float _left;
    private float _top;

    /// <summary>What's at a point in the window, given from 0 to 1.</summary>
    public ScreenTarget? At((float X, float Y)? mouse) =>
        mouse is { } m && _scale > 0
            ? _targets.At(((m.X * Screen.width) - _left) / _scale, ((m.Y * Screen.height) - _top) / _scale)
            : null;

    public void Scroll(int rows) => _scroll.By(rows);

    /// <param name="hovered">What the mouse is over.</param>
    /// <param name="controller">A guitar or gamepad was used last, so the footer names its buttons.</param>
    public void Draw(RoadieScreen screen, bool rescanning, ScreenTarget? hovered, bool controller)
    {
        Layout();
        _targets.Clear();
        _hovered = hovered;

        Fill(0, 0, Width, Height, "dim", new Color(0f, 0f, 0f, 0.72f));
        var x = (Width - PanelW) / 2;
        var y = (Height - PanelH) / 2;
        Fill(x, y, PanelW, PanelH, "panel", new Color(0.035f, 0.04f, 0.07f, 0.97f));
        Fill(x, y, PanelW, 4, "accent", Accent);
        Fill(x, y + 4, 6, 60, "accent", Accent);

        Text(x + 40, y + 22, PanelW - 80, "ROADIE SETTINGS", 44, White);

        // Tabs
        var tabX = x + 40;
        foreach (var tab in RoadieScreen.Tabs)
        {
            var name = RoadieScreen.TabName(tab).ToUpperInvariant();
            var active = tab == screen.Tab;
            var w = TextWidth(name, 26);
            Text(tabX, y + 96, w + 4, name, 26, active || _hovered == new TabTarget(tab) ? White : Dim);
            _targets.Add(tabX - 12, y + 86, w + 24, 56, new TabTarget(tab));
            if (active)
            {
                Fill(tabX, y + 132, w, 3, "accent", Accent);
            }

            tabX += w + 40;
        }

        // Rows: the keybind list is long, so its rows are shorter
        var rows = screen.Rows;
        var rowH = screen.Tab == ScreenTab.Keybinds ? 50f : 76f;
        var visible = (int)(RowsH / rowH);
        _scroll.Update(screen.Tab, screen.Selected, rows.Count, visible);
        var first = _scroll.First;
        var top = y + 160;
        for (var i = first; i < Math.Min(rows.Count, first + visible); i++)
        {
            DrawRow(x + 40, top + ((i - first) * rowH), PanelW - 80, rowH - 6, rows[i], i, i == screen.Selected, screen.OnAlternative);
        }

        if (rows.Count > visible)
        {
            var barH = visible * rowH;
            Fill(x + PanelW - 26, top, 6, barH, "row", new Color(1f, 1f, 1f, 0.04f));
            Fill(x + PanelW - 26, top + (barH * first / rows.Count), 6, barH * visible / rows.Count, "accent", Accent);
        }

        // Message
        var message = screen.Message;
        if (rescanning)
        {
            message = "Rescanning your song folders...";
        }

        if (message != null)
        {
            var color = screen.MessageIsError ? ErrorRed : (screen.Request == null ? Good : White);
            Text(x + 40, y + PanelH - 112, PanelW - 80, ScreenText.Middle(message, 95), 22, color);
        }

        // Footer
        Fill(x + 40, y + PanelH - 64, PanelW - 80, 1, "line", new Color(1f, 1f, 1f, 0.12f));
        DrawHints(x + 40, y + PanelH - 50, screen, controller);
    }

    private void DrawHints(float x, float y, RoadieScreen screen, bool controller)
    {
        if (screen.Request == null)
        {
            x = DrawHint(x, y, controller ? "[Strum] Move" : "[Up/Down] Move", null);
        }

        foreach (var hint in screen.Hints)
        {
            // Right goes through a keybind's keys before it switches tabs.
            var button = hint.Button == ScreenButton.Left ? ScreenButton.Right : hint.Button;
            x = DrawHint(x, y, "[" + ScreenInput.ButtonName(button, controller) + "] " + hint.Label, new ButtonTarget(button));
        }
    }

    private float DrawHint(float x, float y, string text, ScreenTarget? target)
    {
        var w = TextWidth(text, 20);
        if (target != null)
        {
            _targets.Add(x - 10, y - 8, w + 20, 46, target);
        }

        Text(x, y, w + 4, text, 20, target != null && target == _hovered ? White : Dim);
        return x + w + 26;
    }

    private void DrawRow(float x, float y, float w, float h, ScreenRow row, int index, bool selected, bool onAlternative)
    {
        if (row.Kind == RowKind.Header)
        {
            Text(x, y + h - 32, w, row.Text.ToUpperInvariant(), 20, Accent);
            Text(x + w - AlternativeX + 12, y + h - 30, KeyW, "ALTERNATIVE", 16, Dim);
            return;
        }

        _targets.Add(x, y, w, h, new RowTarget(index));
        if (selected)
        {
            Fill(x, y, w, h, "selected", new Color(0.13f, 0.15f, 0.36f, 1f));
            Fill(x, y, 5, h, "accent", Accent);
        }
        else if (_hovered is RowTarget hovered && hovered.Row == index)
        {
            Fill(x, y, w, h, "hovered", new Color(1f, 1f, 1f, 0.1f));
        }
        else
        {
            Fill(x, y, w, h, "row", new Color(1f, 1f, 1f, 0.04f));
        }

        // A keybind's key goes on the right, with its usual key beside it if it was changed;
        // a folder's song count goes under its path.
        var keybind = row.Value != null;
        var textW = w - 48 - (keybind ? DefaultX : 0f);
        var text = row.Kind == RowKind.AddFolder ? "+  " + row.Text : row.Text;
        var textY = keybind || row.Detail == null ? y + ((h - 32) / 2) : y + 8;
        Text(x + 24, textY, textW, ScreenText.Middle(text, (int)(textW / 13f)), 26, selected ? White : new Color(0.86f, 0.88f, 0.92f, 1f));

        if (keybind)
        {
            DrawKey(x + w - KeyX, y, h, row.Value!, selected && !onAlternative, new RowTarget(index, false));
            if (row.Alternative != null)
            {
                DrawKey(x + w - AlternativeX, y, h, row.Alternative, selected && onAlternative, new RowTarget(index, true));
            }

            if (row.Detail != null)
            {
                Text(x + w - DefaultX, y + ((h - 22) / 2), 220, row.Detail, 18, Dim);
            }
        }
        else if (row.Detail != null)
        {
            Text(x + 24, y + 42, textW, ScreenText.Middle(row.Detail, (int)(textW / 9.5f)), 18, row.Problem ? ErrorRed : Dim);
        }
    }

    private void DrawKey(float x, float y, float h, string key, bool selected, ScreenTarget target)
    {
        _targets.Add(x, y, KeyW, h, target);
        if (selected)
        {
            Fill(x - 2, y + 3, KeyW + 4, h - 6, "accent", Accent);
            Fill(x, y + 5, KeyW, h - 10, "selectedkey", new Color(0.04f, 0.05f, 0.12f, 1f));
        }
        else
        {
            var hovered = target == _hovered;
            Fill(x, y + 5, KeyW, h - 10, hovered ? "hoveredkey" : "key", hovered ? new Color(0.1f, 0.13f, 0.28f, 1f) : new Color(0f, 0f, 0f, 0.45f));
        }

        Text(x + 12, y + ((h - 29) / 2), KeyW - 20, key, 24, key == "None" ? Dim : Accent);
    }

    private void Layout()
    {
        var sw = Screen.width;
        var sh = Screen.height;
        var scale = Math.Min(sw / Width, sh / Height);
        if (Math.Abs(scale - _scale) > 0.001f)
        {
            _styles.Clear(); // font sizes depend on the scale
        }

        _scale = scale;
        _left = (sw - (Width * scale)) / 2;
        _top = (sh - (Height * scale)) / 2;
    }

    private Rect At(float x, float y, float w, float h) =>
        new(_left + (x * _scale), _top + (y * _scale), w * _scale, h * _scale);

    private void Fill(float x, float y, float w, float h, string name, Color color)
    {
        if (!_textures.TryGetValue(name, out var texture) || texture.WasCollected)
        {
            texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            texture.hideFlags = HideFlags.HideAndDontSave;
            _textures[name] = texture;
        }

        GUI.DrawTexture(At(x, y, w, h), texture);
    }

    private void Text(float x, float y, float w, string text, int size, Color color) =>
        GUI.Label(At(x, y, w, size * 1.6f), text, Style(size, color));

    private float TextWidth(string text, int size) => Style(size, White).CalcSize(new GUIContent(text)).x / _scale;

    private GUIStyle Style(int size, Color color)
    {
        var key = (size, ColorKey(color));
        if (!_styles.TryGetValue(key, out var style) || style.WasCollected)
        {
            style = new GUIStyle
            {
                fontSize = Math.Max(8, (int)Math.Round(size * _scale)),
                wordWrap = false,
                richText = false,
            };
            style.normal.textColor = color;
            _styles[key] = style;
        }

        return style;
    }

    private static int ColorKey(Color c) =>
        HashCode.Combine(Math.Round(c.r, 3), Math.Round(c.g, 3), Math.Round(c.b, 3), Math.Round(c.a, 3));
}
