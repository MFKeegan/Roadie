using System.Diagnostics;
using Roadie.Menus;
using UnityEngine;

namespace Roadie.Ui;

/// <summary>The FPS counter, in the top left corner of the game.</summary>
internal sealed class FpsOverlay
{
    private readonly FpsCounter _counter = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private GUIStyle? _text;
    private GUIStyle? _shadow;
    private int _height;

    /// <summary>Call once a frame, from OnUpdate: OnGUI runs several times a frame.</summary>
    public void Update(bool on)
    {
        if (on)
        {
            _counter.Frame(_clock.Elapsed.TotalSeconds);
        }
        else
        {
            _counter.Reset();
        }
    }

    public void Draw()
    {
        if (_counter.Text is not { } text)
        {
            return;
        }

        var height = Screen.height;
        var scale = height / 1080f;
        if (_text == null || _shadow == null || _text.WasCollected || _shadow.WasCollected || height != _height)
        {
            _height = height;
            _text = Style(scale, new Color(1f, 1f, 1f, 1f));
            _shadow = Style(scale, new Color(0f, 0f, 0f, 0.8f));
        }

        // The shadow keeps it readable on a bright stage.
        GUI.Label(new Rect(18 * scale, 14 * scale, 200 * scale, 40 * scale), text, _shadow);
        GUI.Label(new Rect(16 * scale, 12 * scale, 200 * scale, 40 * scale), text, _text);
    }

    private static GUIStyle Style(float scale, Color color)
    {
        var style = new GUIStyle { fontSize = Math.Max(10, (int)Math.Round(24 * scale)), wordWrap = false, richText = false };
        style.normal.textColor = color;
        return style;
    }
}
