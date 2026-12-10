using MelonLoader;

namespace Roadie;

/// <summary>Sends Roadie's messages to MelonLoader's console and MelonLoader\Latest.log,
/// where they show up as [Roadie].</summary>
internal sealed class MelonLog : ILog
{
    private readonly MelonLogger.Instance _logger;
    private readonly Func<bool> _debug;

    public MelonLog(MelonLogger.Instance logger, Func<bool> debug)
    {
        _logger = logger;
        _debug = debug;
    }

    public void Info(string message) => _logger.Msg(message);

    public void Warn(string message) => _logger.Warning(message);

    public void Error(string message) => _logger.Error(message);

    public void Debug(string message)
    {
        if (_debug())
        {
            _logger.Msg("[debug] " + message);
        }
    }
}
