using System.Text;

namespace Roadie.Tests;

public class IniFileTests
{
    private static Dictionary<string, string> Song(string text) => IniFile.Parse(text).Section("song")!;

    [Fact]
    public void Parses_keys_inside_a_section()
    {
        Assert.Equal(new Dictionary<string, string> { ["name"] = "A", ["artist"] = "B" }, Song("[song]\nname = A\nartist = B\n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("; a\n# b\n\n   \n")]
    public void Is_empty_for_empty_input_or_only_comments(string text)
    {
        var ini = IniFile.Parse(text);
        Assert.Empty(ini.Sections);
        Assert.Empty(ini.Global);
    }

    [Fact]
    public void Lowercases_section_and_key_names_but_not_values() => Assert.Equal("MiXeD Case", Song("[SoNg]\nNaMe = MiXeD Case\n")["name"]);

    [Fact]
    public void Trims_whitespace_around_section_names_keys_and_values() => Assert.Equal("Spaced Out", Song("[  song  ]\n   name   =   Spaced Out   \n")["name"]);

    [Fact]
    public void Keeps_equals_signs_inside_values() => Assert.Equal("a=b=c", Song("[song]\nname = a=b=c\n")["name"]);

    [Fact]
    public void Allows_empty_values() => Assert.Equal(string.Empty, Song("[song]\nalbum =\n")["album"]);

    [Fact]
    public void Lets_a_repeated_key_overwrite_the_earlier_one() => Assert.Equal("second", Song("[song]\nname = first\nname = second\n")["name"]);

    [Fact]
    public void Merges_a_section_that_appears_twice()
    {
        Assert.Equal(new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" }, Song("[song]\na=1\n[other]\nx=0\n[song]\nb=2\n"));
    }

    [Fact]
    public void Puts_keys_before_any_section_in_Global()
    {
        var ini = IniFile.Parse("loose = 1\n[song]\nname = A\n");
        Assert.Equal("1", ini.Global["loose"]);
        Assert.Equal("A", ini.Section("song")!["name"]);
    }

    // Regression from the Lua version: a loose "song =" line before [song] crashed the parser.
    [Fact]
    public void Keeps_a_loose_key_apart_from_a_section_of_the_same_name()
    {
        var ini = IniFile.Parse("song = loose\n[song]\nname = A\n");
        Assert.Equal(new Dictionary<string, string> { ["name"] = "A" }, ini.Section("song"));
    }

    [Fact]
    public void Treats_an_empty_section_header_as_a_section_named_empty()
    {
        Assert.Equal("1", IniFile.Parse("[]\na = 1\n").Section(string.Empty)!["a"]);
    }

    [Fact]
    public void Strips_a_UTF8_byte_order_mark()
    {
        Assert.Equal("A", IniFile.Parse(new byte[] { 0xEF, 0xBB, 0xBF }.Concat("[song]\nname = A\n"u8.ToArray()).ToArray()).Section("song")!["name"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reads_UTF16_files_as_some_editors_save_them(bool bigEndian)
    {
        var bom = bigEndian ? new byte[] { 0xFE, 0xFF } : new byte[] { 0xFF, 0xFE };
        var data = bom.Concat(new UnicodeEncoding(bigEndian, false).GetBytes("[song]\r\nname=Café\r\nartist=B\r\n")).ToArray();
        Assert.Equal(new Dictionary<string, string> { ["name"] = "Café", ["artist"] = "B" }, IniFile.Parse(data).Section("song"));
    }

    [Fact]
    public void Handles_Windows_line_endings() =>
        Assert.Equal(new Dictionary<string, string> { ["name"] = "A", ["artist"] = "B" }, Song("[song]\r\nname = A\r\nartist = B\r\n"));

    [Fact]
    public void Handles_a_missing_trailing_newline() => Assert.Equal("A", Song("[song]\nname = A")["name"]);

    [Fact]
    public void Ignores_lines_without_an_equals_sign_or_a_key() =>
        Assert.Equal(new Dictionary<string, string> { ["name"] = "A" }, Song("[song]\njust some text\n = no key\nname = A\n"));

    [Fact]
    public void Ignores_comment_lines() =>
        Assert.Equal(new Dictionary<string, string> { ["name"] = "yes" }, Song("[song]\n; name = no\n# artist = no\nname = yes\n"));

    [Fact]
    public void Keeps_non_ASCII_text_in_values() => Assert.Equal("Mötley Crüe 曲", Song("[song]\nartist = Mötley Crüe 曲\n")["artist"]);

    [Fact]
    public void Parses_the_checked_in_fixture()
    {
        var song = IniFile.Parse(File.ReadAllBytes(Fixtures.Path("Good Song", "song.ini"))).Section("song")!;
        Assert.Equal("Test Riff", song["name"]);
        Assert.Equal("183000", song["song_length"]);
    }
}

public class TextDecodingTests
{
    private static byte[] Units(bool bigEndian, params int[] units) =>
        units.SelectMany(u => bigEndian ? new[] { (byte)(u >> 8), (byte)u } : new[] { (byte)u, (byte)(u >> 8) }).ToArray();

    [Fact]
    public void Converts_UTF16_LE_and_BE_with_a_byte_order_mark()
    {
        Assert.Equal("Cé🎸", TextDecoding.Decode(new byte[] { 0xFF, 0xFE }.Concat(Units(false, 0x43, 0xE9, 0xD83C, 0xDFB8)).ToArray()));
        Assert.Equal("Cé🎸", TextDecoding.Decode(new byte[] { 0xFE, 0xFF }.Concat(Units(true, 0x43, 0xE9, 0xD83C, 0xDFB8)).ToArray()));
    }

    [Fact]
    public void Replaces_broken_UTF16_surrogates_and_ignores_an_odd_last_byte()
    {
        Assert.Equal("A�B�", TextDecoding.Decode(new byte[] { 0xFF, 0xFE }.Concat(Units(false, 0x41, 0xD800, 0x42, 0xDC00)).Append((byte)0).ToArray()));
        Assert.Equal("�", TextDecoding.Decode(new byte[] { 0xFF, 0xFE }.Concat(Units(false, 0xD83C)).ToArray()));
    }

    [Fact]
    public void Reads_UTF8_with_or_without_a_byte_order_mark()
    {
        Assert.Equal("plain", TextDecoding.Decode("plain"u8.ToArray()));
        Assert.Equal(string.Empty, TextDecoding.Decode(Array.Empty<byte>()));
        Assert.Equal("utf-8", TextDecoding.Decode(new byte[] { 0xEF, 0xBB, 0xBF }.Concat("utf-8"u8.ToArray()).ToArray()));
    }

    [Fact]
    public void Replaces_invalid_UTF8_instead_of_failing()
    {
        Assert.Equal("a�b", TextDecoding.Decode(new byte[] { (byte)'a', 0xFF, (byte)'b' }));
    }
}

internal static class Fixtures
{
    public static string Songs => System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", "Songs");

    public static string Path(params string[] parts) => System.IO.Path.Combine(new[] { Songs }.Concat(parts).ToArray());
}
