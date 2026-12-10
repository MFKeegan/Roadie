using System.Text.RegularExpressions;

namespace Roadie.Settings;

/// <summary>Checks and cleans up song folder paths typed or pasted by the player.</summary>
public static class PathRules
{
    private static readonly Regex DriveOnly = new(@"^[A-Za-z]:$", RegexOptions.CultureInvariant);
    private static readonly Regex DrivePath = new(@"^[A-Za-z]:\\", RegexOptions.CultureInvariant);
    private static readonly Regex UncShare = new(@"^\\\\[^\\]+\\[^\\]+", RegexOptions.CultureInvariant);
    private static readonly Regex Backslashes = new(@"\\+", RegexOptions.CultureInvariant);
    private static readonly Regex TrailingJunk = new(@"[\s\\]+$", RegexOptions.CultureInvariant);

    private const string BadCharacters = "path has characters Windows doesn't allow in folder names";

    /// <summary>Trims the path, drops the quotes Explorer's "Copy as path" adds, uses
    /// backslashes, and drops a trailing backslash except on a drive root. Needs a full
    /// path: a drive (D:\Songs) or a network share (\\server\share).</summary>
    public static Result<string> Normalize(string? path)
    {
        if (path == null)
        {
            return Result<string>.Fail("path is empty");
        }

        path = path.Trim();
        if (path.Length >= 2 && path[0] == '"' && path[^1] == '"')
        {
            path = path[1..^1].Trim();
        }

        if (path.Length == 0)
        {
            return Result<string>.Fail("path is empty");
        }

        if (path.Any(c => char.IsControl(c) || c is '"' or '<' or '>' or '|' or '?' or '*'))
        {
            return Result<string>.Fail(BadCharacters);
        }

        path = path.Replace('/', '\\');
        var unc = path.StartsWith(@"\\", StringComparison.Ordinal);
        path = Backslashes.Replace(path, @"\");
        if (unc)
        {
            path = @"\" + path;
        }

        // Windows drops trailing spaces from folder names, so "D:\Songs \ " is D:\Songs
        path = TrailingJunk.Replace(path, string.Empty);
        if (DriveOnly.IsMatch(path))
        {
            path += @"\";
        }

        if (DrivePath.IsMatch(path))
        {
            path = char.ToUpperInvariant(path[0]) + path[1..];
        }
        else if (!(unc && UncShare.IsMatch(path)))
        {
            return Result<string>.Fail(@"use a full path, like D:\Songs");
        }

        if (path.IndexOf(':', 2) >= 0)
        {
            return Result<string>.Fail(BadCharacters);
        }

        return Result<string>.Success(path);
    }

    /// <summary>True when <paramref name="inner"/> is <paramref name="outer"/> or a folder
    /// inside it. Both should already be normalized.</summary>
    public static bool Contains(string outer, string inner)
    {
        if (string.Equals(outer, inner, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!outer.EndsWith('\\'))
        {
            outer += @"\";
        }

        return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase);
    }
}
