using System.Text.Json;
using Roadie.Menus;

namespace Roadie.Updates;

/// <summary>A web server's answer.</summary>
public sealed record WebReply(int Status, string Body);

/// <summary>Asks GitHub whether there's a newer Roadie. It only tells the player: nothing is
/// downloaded or installed. Safe to use from any thread.</summary>
public sealed class UpdateChecker
{
    /// <summary>The newest release that isn't a draft or marked as a pre-release.</summary>
    public const string LatestUrl = "https://api.github.com/repos/MFKeegan/Roadie/releases/latest";

    /// <summary>What the player's browser opens. Fixed, so an answer can't send them elsewhere.</summary>
    public const string DownloadPage = "https://github.com/MFKeegan/Roadie/releases/latest";

    private readonly Func<string, WebReply> _get;
    private readonly ILog _log;
    private readonly ReleaseVersion? _current;
    private readonly object _lock = new();
    private volatile ReleaseVersion? _newer;
    private volatile string _status = "Not checked yet";

    /// <param name="get">Fetches a web page; throws if it can't.</param>
    public UpdateChecker(string version, Func<string, WebReply> get, ILog log)
    {
        Version = version;
        _current = ReleaseVersion.Parse(version);
        _get = get;
        _log = log;
    }

    /// <summary>The Roadie that's running.</summary>
    public string Version { get; }

    /// <summary>A newer release, once a check has found one.</summary>
    public ReleaseVersion? Newer => _newer;

    /// <summary>How the last check went.</summary>
    public string Status => _status;

    /// <summary>The check when the game starts. Problems only go in the debug log, since
    /// playing without internet is fine. Development builds don't check on their own.</summary>
    public void CheckAtStart(bool enabled)
    {
        if (!enabled || _current is null or { IsDevelopment: true })
        {
            return;
        }

        var result = Check();
        if (Newer != null)
        {
            _log.Info(result.Message + ". Get it from " + DownloadPage);
        }
        else
        {
            _log.Debug(result.Message);
        }
    }

    public MenuResult Check()
    {
        lock (_lock)
        {
            var result = Ask();
            _status = result.Message;
            return result;
        }
    }

    private MenuResult Ask()
    {
        WebReply reply;
        try
        {
            reply = _get(LatestUrl);
        }
        catch (Exception e)
        {
            _log.Debug("Update check failed: " + e);
            return MenuResult.Failed("Couldn't check for updates: can't reach GitHub");
        }

        switch (reply.Status)
        {
            case 200:
                break;
            case 404:
                _newer = null;
                return new MenuResult(true, "There are no Roadie releases yet");
            case 403 or 429:
                return MenuResult.Failed("Couldn't check for updates: GitHub is busy. Try again later.");
            default:
                return MenuResult.Failed(FormattableString.Invariant($"Couldn't check for updates: GitHub answered with error {reply.Status}"));
        }

        if (ReadTag(reply.Body) is not { } latest)
        {
            return MenuResult.Failed("Couldn't check for updates: GitHub's answer made no sense");
        }

        if (_current != null && !latest.IsNewerThan(_current))
        {
            _newer = null;
            return new MenuResult(true, "Roadie is up to date");
        }

        _newer = latest;
        return new MenuResult(true, "Roadie " + latest + " is out (you have " + Version + ")");
    }

    private static ReleaseVersion? ReadTag(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("tag_name", out var tag)
                && tag.ValueKind == JsonValueKind.String
                    ? ReleaseVersion.Parse(tag.GetString())
                    : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
