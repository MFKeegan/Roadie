using Roadie.Tests.Support;
using Roadie.Updates;

namespace Roadie.Tests.Updates;

public class UpdateCheckerTests
{
    private readonly ListLog _log = new();
    private int _asked;

    private UpdateChecker Checker(string version, Func<WebReply> reply) => new(
        version,
        url =>
        {
            Assert.Equal(UpdateChecker.LatestUrl, url);
            _asked++;
            return reply();
        },
        _log);

    private static WebReply Release(string tag) => new(200, "{\"tag_name\":\"" + tag + "\",\"html_url\":\"https://example.com/elsewhere\"}");

    [Fact]
    public void Versions_are_in_order()
    {
        var order = new[] { "0.0.0-dev", "0.9.0", "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-beta.x", "v1.0.0", "1.0.9", "1.0.10", "1.2.0", "2.0.0" }
            .Select(v => ReleaseVersion.Parse(v)!).ToList();
        for (var i = 0; i < order.Count; i++)
        {
            for (var j = 0; j < order.Count; j++)
            {
                Assert.Equal(i > j, order[i].IsNewerThan(order[j]));
            }
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1.-2.3")]
    [InlineData("1.2.99999999999")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-a b")]
    [InlineData("1.2.3-<b>")]
    public void Anything_else_is_not_a_version(string? text) => Assert.Null(ReleaseVersion.Parse(text));

    [Fact]
    public void Reads_tags_and_ignores_build_details() =>
        Assert.Equal("1.2.3-rc.1", ReleaseVersion.Parse(" v1.2.3-rc.1+abc ")!.ToString());

    [Theory]
    [InlineData("1.0.0", "v1.0.1", true)]
    [InlineData("1.0.0-beta.1", "v1.0.0", true)]
    [InlineData("1.0.0", "v1.0.0", false)]
    [InlineData("1.1.0-beta.1", "v1.0.0", false)]
    public void Finds_newer_releases_only(string current, string latest, bool newer)
    {
        var checker = Checker(current, () => Release(latest));
        checker.CheckAtStart(true);
        var message = "Roadie " + latest[1..] + " is out (you have " + current + ")";
        Assert.Equal(newer, checker.Newer != null);
        Assert.Equal(newer, _log.Has("[INFO] " + message + ". Get it from " + UpdateChecker.DownloadPage));
        Assert.Equal(newer ? message : "Roadie is up to date", checker.Status);
    }

    [Theory]
    [InlineData("1.0.0", false)]
    [InlineData("0.0.0-dev", true)]
    public void Does_not_ask_when_turned_off_or_in_a_development_build(string version, bool enabled)
    {
        Checker(version, () => Release("v9.0.0")).CheckAtStart(enabled);
        Assert.Equal(0, _asked);
    }

    [Theory]
    [InlineData(404, "", true, "There are no Roadie releases yet")]
    [InlineData(403, "", false, "Couldn't check for updates: GitHub is busy. Try again later.")]
    [InlineData(500, "", false, "Couldn't check for updates: GitHub answered with error 500")]
    [InlineData(200, "<html>", false, "Couldn't check for updates: GitHub's answer made no sense")]
    [InlineData(200, "[]", false, "Couldn't check for updates: GitHub's answer made no sense")]
    [InlineData(200, "{\"tag_name\":5}", false, "Couldn't check for updates: GitHub's answer made no sense")]
    [InlineData(200, "{\"tag_name\":\"nightly\"}", false, "Couldn't check for updates: GitHub's answer made no sense")]
    public void Explains_other_answers(int status, string body, bool ok, string message)
    {
        var checker = Checker("1.0.0", () => new WebReply(status, body));
        var result = checker.Check();
        Assert.Equal((ok, message), (result.Ok, result.Message));
        Assert.Null(checker.Newer);
    }

    [Fact]
    public void A_failed_check_keeps_what_was_found()
    {
        var online = true;
        var checker = Checker("1.0.0", () => online ? Release("v1.1.0") : throw new IOException("no network"));
        checker.Check();
        online = false;
        Assert.False(checker.Check().Ok);
        Assert.NotNull(checker.Newer);
    }

    [Fact]
    public void Being_offline_is_quiet_when_the_game_starts()
    {
        var checker = Checker("1.0.0", () => throw new IOException("no network"));
        checker.CheckAtStart(true);
        Assert.Equal("Couldn't check for updates: can't reach GitHub", checker.Status);
        Assert.All(_log.Lines, l => Assert.StartsWith("[DEBUG]", l, StringComparison.Ordinal));
    }
}
