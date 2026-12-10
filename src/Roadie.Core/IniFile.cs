namespace Roadie;

/// <summary>A minimal INI reader for song.ini and settings.ini. Section and key names
/// are lowercased; values are trimmed. Blank lines and ; or # comments are skipped.</summary>
public sealed class IniFile
{
    private static readonly char[] LineBreaks = { '\r', '\n' };

    public Dictionary<string, Dictionary<string, string>> Sections { get; } = new(StringComparer.Ordinal);

    /// <summary>Keys before the first section header.</summary>
    public Dictionary<string, string> Global { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, string>? Section(string name) =>
        Sections.TryGetValue(name, out var section) ? section : null;

    public static IniFile Parse(byte[] data) => Parse(TextDecoding.Decode(data));

    public static IniFile Parse(string text)
    {
        var ini = new IniFile();
        Dictionary<string, string>? section = null;
        foreach (var raw in text.Split(LineBreaks))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#')
            {
                continue;
            }

            if (line.Length >= 2 && line[0] == '[' && line[^1] == ']')
            {
                var name = line[1..^1].Trim().ToLowerInvariant();
                if (!ini.Sections.TryGetValue(name, out section))
                {
                    section = new Dictionary<string, string>(StringComparer.Ordinal);
                    ini.Sections[name] = section;
                }

                continue;
            }

            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }

            var key = line[..eq].Trim().ToLowerInvariant();
            if (key.Length == 0)
            {
                continue;
            }

            (section ?? ini.Global)[key] = line[(eq + 1)..].Trim();
        }

        return ini;
    }
}
