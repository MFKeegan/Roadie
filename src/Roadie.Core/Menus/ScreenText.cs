namespace Roadie.Menus;

/// <summary>Text helpers for drawing the Roadie screen.</summary>
public static class ScreenText
{
    private const string Cut = "...";

    /// <summary>Shortens <paramref name="text"/> to at most <paramref name="max"/>
    /// characters by cutting out the middle, which keeps both a path's drive and its last
    /// folder: "D:\Games\...\Clone Hero\Songs". Plain dots, since the game's GUI font may not
    /// have an ellipsis character.</summary>
    public static string Middle(string text, int max)
    {
        if (max < 1)
        {
            return string.Empty;
        }

        if (text.Length <= max)
        {
            return text;
        }

        if (max <= Cut.Length)
        {
            return text[..max];
        }

        var keep = max - Cut.Length;
        var start = (keep + 1) / 2;
        return text[..start] + Cut + text[^(keep - start)..];
    }
}
