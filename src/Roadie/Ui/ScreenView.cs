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
    private const float RowH = 76f;
    private const int VisibleRows = 6;

    private static readonly Color White = new(1f, 1f, 1f, 1f);
    private static readonly Color Dim = new(0.62f, 0.66f, 0.74f, 1f);
    private static readonly Color Accent = new(0.42f, 0.62f, 1f, 1f);
    private static readonly Color ErrorRed = new(1f, 0.45f, 0.42f, 1f);
    private static readonly Color Good = new(0.6f, 0.9f, 0.65f, 1f);

    private readonly Dictionary<string, Texture2D> _textures = new();
    private readonly Dictionary<(int Size, int Color), GUIStyle> _styles = new();
    private float _scale;
    private float _left;
    private float _top;

    public void Draw(RoadieScreen screen, bool rescanning)
    {
        Layout();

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
            var w = (name.Length * 15f) + 24;
            Text(tabX, y + 96, w, name, 26, active ? White : Dim);
            if (active)
            {
                Fill(tabX, y + 132, w - 24, 3, "accent", Accent);
            }

            tabX += w + 28;
        }

        // Rows
        var rows = screen.Rows;
        var first = Math.Clamp(screen.Selected - (VisibleRows / 2), 0, Math.Max(0, rows.Count - VisibleRows));
        var rowY = y + 160;
        var rowW = PanelW - 80;
        for (var i = first; i < Math.Min(rows.Count, first + VisibleRows); i++)
        {
            DrawRow(x + 40, rowY, rowW, rows[i], i == screen.Selected);
            rowY += RowH;
        }

        if (first > 0)
        {
            Text(x + PanelW - 200, y + 136, 160, "(more above)", 18, Dim);
        }

        if (first + VisibleRows < rows.Count)
        {
            Text(x + PanelW - 200, y + 160 + (VisibleRows * RowH) - 4, 160, "(more below)", 18, Dim);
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
        Text(x + 40, y + PanelH - 50, PanelW - 80, Hints(screen), 20, Dim);
    }

    private static string Hints(RoadieScreen screen)
    {
        var parts = new List<string>();
        if (screen.Request == null)
        {
            parts.Add("[Up/Down] Move");
        }

        foreach (var hint in screen.Hints)
        {
            parts.Add(hint.Button switch
            {
                ScreenButton.Left or ScreenButton.Right => "[Left/Right] " + hint.Label,
                _ => "[" + ScreenInput.KeyName(hint.Button) + " / " + ScreenInput.GameName(hint.Button) + "] " + hint.Label,
            });
        }

        return string.Join("    ", parts);
    }

    private void DrawRow(float x, float y, float w, ScreenRow row, bool selected)
    {
        var h = RowH - 8;
        if (selected)
        {
            Fill(x, y, w, h, "selected", new Color(0.13f, 0.15f, 0.36f, 1f));
            Fill(x, y, 5, h, "accent", Accent);
        }
        else
        {
            Fill(x, y, w, h, "row", new Color(1f, 1f, 1f, 0.04f));
        }

        var valueW = row.Value == null ? 0f : 260f;
        var textChars = (int)((w - 48 - valueW) / 13f);
        var text = row.Kind == RowKind.AddFolder ? "+  " + row.Text : row.Text;

        Text(x + 24, y + 8, w - 48 - valueW, ScreenText.Middle(text, textChars), 26, selected ? White : new Color(0.86f, 0.88f, 0.92f, 1f));
        if (row.Detail != null)
        {
            Text(x + 24, y + 40, w - 48 - valueW, ScreenText.Middle(row.Detail, (int)((w - 48 - valueW) / 9.5f)), 18, row.Problem ? ErrorRed : Dim);
        }

        if (row.Value != null)
        {
            Fill(x + w - valueW - 16, y + 12, valueW, h - 24, "key", new Color(0f, 0f, 0f, 0.45f));
            Text(x + w - valueW, y + 18, valueW - 32, row.Value, 26, row.Value == "None" ? Dim : Accent);
        }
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

    private void Text(float x, float y, float w, string text, int size, Color color)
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

        GUI.Label(At(x, y, w, size * 1.6f), text, style);
    }

    private static int ColorKey(Color c) =>
        HashCode.Combine(Math.Round(c.r, 3), Math.Round(c.g, 3), Math.Round(c.b, 3), Math.Round(c.a, 3));
}
