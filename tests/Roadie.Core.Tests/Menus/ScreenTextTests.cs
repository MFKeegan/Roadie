using Roadie.Menus;

namespace Roadie.Tests.Menus;

public class ScreenTextTests
{
    [Theory]
    [InlineData("short", 10, "short")]
    [InlineData("exactly10!", 10, "exactly10!")]
    [InlineData(@"D:\Games\Clone Hero\Songs", 15, @"D:\Gam...\Songs")]
    [InlineData("abcdefghij", 9, "abc...hij")]
    [InlineData("abcdefghij", 8, "abc...ij")]
    [InlineData("abcdefghij", 4, "a...")]
    [InlineData("abcdefghij", 3, "abc")]
    [InlineData("abcdefghij", 1, "a")]
    [InlineData("abcdefghij", 0, "")]
    [InlineData("abcdefghij", -5, "")]
    public void Cuts_out_the_middle(string text, int max, string expected) =>
        Assert.Equal(expected, ScreenText.Middle(text, max));

    [Fact]
    public void Never_goes_over_the_limit()
    {
        var text = new string('x', 200);
        for (var max = 0; max <= 210; max++)
        {
            Assert.True(ScreenText.Middle(text, max).Length <= Math.Max(0, max));
        }
    }
}
