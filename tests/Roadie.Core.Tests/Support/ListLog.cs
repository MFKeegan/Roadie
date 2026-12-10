namespace Roadie.Tests.Support;

/// <summary>Keeps every message, as "[LEVEL] message", to check what a player would see.</summary>
public sealed class ListLog : ILog
{
    public List<string> Lines { get; } = new();

    public void Info(string message) => Lines.Add("[INFO] " + message);

    public void Warn(string message) => Lines.Add("[WARN] " + message);

    public void Error(string message) => Lines.Add("[ERROR] " + message);

    public void Debug(string message) => Lines.Add("[DEBUG] " + message);

    public bool Has(string text) => Lines.Any(l => l.Contains(text, StringComparison.Ordinal));
}
