using System.Text;

namespace Roadie;

/// <summary>Turns the bytes of song.ini, notes.chart and settings.ini into text.</summary>
public static class TextDecoding
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
    private static readonly Encoding Utf16Le = new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: false);
    private static readonly Encoding Utf16Be = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: false);

    /// <summary>UTF-8 (with or without a byte order mark), or UTF-16 with a byte order
    /// mark, which some older editors save. Bad bytes become U+FFFD.</summary>
    public static string Decode(byte[] data)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
        {
            return Utf16Le.GetString(data, 2, (data.Length - 2) & ~1);
        }

        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
        {
            return Utf16Be.GetString(data, 2, (data.Length - 2) & ~1);
        }

        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
        {
            return Utf8.GetString(data, 3, data.Length - 3);
        }

        return Utf8.GetString(data);
    }
}
