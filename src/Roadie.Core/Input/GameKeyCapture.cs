namespace Roadie.Input;

/// <summary>Waits for the player to press one key for one of the game's controls. Like
/// <see cref="KeyCapture"/>, but a Shift, Ctrl or Alt counts as a key itself.</summary>
public sealed class GameKeyCapture
{
    private readonly Func<GameKey, bool> _isDown;

    public GameKeyCapture(Func<GameKey, bool> isDown) => _isDown = isDown;

    public CaptureState State { get; private set; } = CaptureState.WaitingForRelease;

    /// <summary>The captured key's name, once <see cref="State"/> is <see cref="CaptureState.Done"/>.</summary>
    public string? Key { get; private set; }

    public CaptureState Poll()
    {
        if (State is CaptureState.Done or CaptureState.Cancelled)
        {
            return State;
        }

        var down = GameKeys.All.Where(_isDown).ToList();
        if (State == CaptureState.WaitingForRelease)
        {
            State = down.Count == 0 ? CaptureState.Listening : State;
        }
        else if (down.Any(k => k.Name == "Escape"))
        {
            State = CaptureState.Cancelled;
        }
        else if (down.Count > 0)
        {
            Key = down[0].Name;
            State = CaptureState.Done;
        }

        return State;
    }
}
