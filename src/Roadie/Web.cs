using System.Diagnostics;
using System.Net.Http;
using Roadie.Updates;

namespace Roadie;

/// <summary>The only thing Roadie itself uses the internet for: looking up its newest release.</summary>
internal static class Web
{
    public static WebReply Get(string url)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 * 1024 };

        // GitHub refuses requests without a name. Nothing about the player is added.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Roadie");
        using var reply = client.GetAsync(new Uri(url)).GetAwaiter().GetResult();
        return new WebReply((int)reply.StatusCode, reply.Content.ReadAsStringAsync().GetAwaiter().GetResult());
    }

    /// <summary>Opens a page in the player's browser. Returns null, or why it couldn't.</summary>
    public static string? Open(string url)
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return null;
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }
}
