using System.Globalization;

namespace Roadie.Updates;

/// <summary>A Roadie version, like 1.2.0 or 1.2.0-beta.1, ordered the way semantic
/// versioning does: 1.2.0-beta.1 comes before 1.2.0.</summary>
public sealed record ReleaseVersion(int Major, int Minor, int Patch, string Label)
{
    /// <summary>Builds that aren't from a release are 0.0.0-dev.</summary>
    public bool IsDevelopment => Major == 0 && Minor == 0 && Patch == 0;

    /// <summary>Reads a version or a release's tag (v1.2.0). Null if it isn't one.</summary>
    public static ReleaseVersion? Parse(string? text)
    {
        var t = (text ?? string.Empty).Trim();
        if (t.StartsWith('v') || t.StartsWith('V'))
        {
            t = t[1..];
        }

        t = t.Split('+')[0]; // build details don't count
        var dash = t.IndexOf('-', StringComparison.Ordinal);
        var label = dash < 0 ? string.Empty : t[(dash + 1)..];
        var parts = (dash < 0 ? t : t[..dash]).Split('.');
        if (parts.Length != 3
            || label.Length > 40
            || (dash >= 0 && label.Split('.').Any(p => p.Length == 0))
            || !label.All(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '.' or '-'))
        {
            return null;
        }

        var numbers = new int[3];
        for (var i = 0; i < 3; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return null;
            }
        }

        return new ReleaseVersion(numbers[0], numbers[1], numbers[2], label);
    }

    public bool IsNewerThan(ReleaseVersion other)
    {
        var c = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (c != 0 || Label == other.Label)
        {
            return c > 0;
        }

        if (Label.Length == 0 || other.Label.Length == 0)
        {
            return Label.Length == 0;
        }

        var (a, b) = (Label.Split('.'), other.Label.Split('.'));
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            var aIsNumber = int.TryParse(a[i], NumberStyles.None, CultureInfo.InvariantCulture, out var x);
            var bIsNumber = int.TryParse(b[i], NumberStyles.None, CultureInfo.InvariantCulture, out var y);
            if (aIsNumber != bIsNumber)
            {
                return bIsNumber; // words come after numbers
            }

            c = aIsNumber ? x.CompareTo(y) : string.CompareOrdinal(a[i], b[i]);
            if (c != 0)
            {
                return c > 0;
            }
        }

        return a.Length > b.Length;
    }

    public override string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", Major, Minor, Patch) + (Label.Length == 0 ? string.Empty : "-" + Label);
}
