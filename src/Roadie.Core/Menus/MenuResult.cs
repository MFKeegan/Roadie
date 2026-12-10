namespace Roadie.Menus;

/// <summary>What a menu action did, with a short message to show the player.</summary>
public sealed record MenuResult(bool Ok, string Message)
{
    public static MenuResult Failed(string message) => new(false, message);
}
