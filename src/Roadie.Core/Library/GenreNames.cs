using System.Globalization;
using System.Text;

namespace Roadie.Library;

/// <summary>Settles on one spelling for each genre. The game only lists songs whose genre it
/// was told about, and can't build its list at all if two genres only differ in case or
/// accents, which is common between charters ("Hip Hop" and "Hip-Hop").</summary>
public sealed class GenreNames
{
    public const string Unknown = "Other";

    private static readonly Dictionary<char, string> Letters = new()
    {
        ['æ'] = "ae", ['œ'] = "oe", ['ß'] = "ss", ['ø'] = "o", ['đ'] = "d", ['ð'] = "d", ['ł'] = "l", ['þ'] = "th", ['ı'] = "i",
    };

    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

    /// <param name="known">Genres the game already has, whose spelling wins.</param>
    public GenreNames(IEnumerable<string> known)
    {
        foreach (var name in known)
        {
            _names.TryAdd(Key(name), name);
        }
    }

    /// <summary>Every genre so far, the game's included.</summary>
    public IEnumerable<string> All => _names.Values;

    /// <summary>The spelling to use for a song's genre.</summary>
    public string Name(string? genre)
    {
        var name = (genre ?? string.Empty).Trim();
        var key = Key(name);
        if (key.Length == 0)
        {
            (name, key) = (Unknown, Key(Unknown));
        }

        if (!_names.TryGetValue(key, out var chosen))
        {
            chosen = char.ToUpperInvariant(name[0]) + name[1..];
            _names[key] = chosen;
        }

        return chosen;
    }

    /// <summary>Only letters and digits count, without case and accents.</summary>
    private static string Key(string name)
    {
        string plain;
        try
        {
            plain = name.ToLowerInvariant().Normalize(NormalizationForm.FormKD).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return string.Empty; // broken text
        }

        var key = new StringBuilder();
        foreach (var c in plain)
        {
            if (Letters.TryGetValue(c, out var letters))
            {
                key.Append(letters);
            }
            else if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.ModifierLetter)
            {
                key.Append(c);
            }
        }

        return key.ToString();
    }
}
