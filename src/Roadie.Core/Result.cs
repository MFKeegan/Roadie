namespace Roadie;

/// <summary>A value, or the reason there isn't one. Player files are often broken,
/// so readers return this instead of throwing.</summary>
public readonly struct Result<T>
{
    private Result(T? value, string? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public string? Error { get; }

    public bool Ok => Error is null;

    public static Result<T> Success(T value) => new(value, null);

    public static Result<T> Fail(string error) => new(default, error);

    /// <summary>The value; throws if there isn't one (for callers that already checked).</summary>
    public T Unwrap() => Ok ? Value! : throw new InvalidOperationException(Error);
}
