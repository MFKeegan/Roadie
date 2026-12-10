namespace Roadie;

/// <summary>Where Roadie's messages go: MelonLoader's console and log in the game,
/// a list in tests. Messages should be plain enough for players to act on.</summary>
public interface ILog
{
    void Info(string message);

    void Warn(string message);

    void Error(string message);

    /// <summary>Only shown when debug logging is on.</summary>
    void Debug(string message);
}

/// <summary>Drops everything.</summary>
public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();

    public void Info(string message) { }

    public void Warn(string message) { }

    public void Error(string message) { }

    public void Debug(string message) { }
}
