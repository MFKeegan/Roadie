using System.Diagnostics;
using System.Reflection;
using Roadie.Input;
using Roadie.Menus;

namespace Roadie.Ui;

/// <summary>Runs the Roadie screen in the game: feeds it input, carries out what it asks
/// for (folder picker, key capture, rescans) and draws it. Everything it calls into the
/// game for happens on the game's main thread (from OnUpdate, OnGUI and Harmony patches).</summary>
internal sealed class ScreenController
{
    /// <summary>After the screen closes, the game's menus stay blocked this long, so letting
    /// go of the button that closed it doesn't also press something in the game.</summary>
    private const double CloseGraceSeconds = 0.35;

    private readonly ILog _log;
    private readonly SettingsMenu _settings;
    private readonly ScreenView _view = new();
    private readonly ScreenInput _input = new();
    private readonly FolderPicker _picker;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<int, bool> _keysDown = new();
    private readonly Dictionary<Type, (PropertyInfo Action, PropertyInfo State, PropertyInfo Time)?> _inputProperties = new();
    private KeyCapture? _capture;
    private Task<MenuResult>? _rescan;
    private double _closedAt = double.NegativeInfinity;
    private bool _warnedInput;

    public ScreenController(RoadieScreen screen, SettingsMenu settings, ILog log)
    {
        Screen = screen;
        _settings = settings;
        _log = log;
        _picker = new FolderPicker(log);
    }

    public RoadieScreen Screen { get; }

    /// <summary>Whether the game's menus should ignore input right now.</summary>
    public bool BlocksGameInput => Screen.IsOpen || Now - _closedAt < CloseGraceSeconds;

    private double Now => _clock.Elapsed.TotalSeconds;

    public void Open()
    {
        if (Screen.IsOpen)
        {
            return;
        }

        Screen.Open();
        RememberKeys(); // the key that opened the screen isn't a press on it
        _log.Debug("Roadie Settings opened");
    }

    /// <summary>One of the game's menu inputs (a MenuInput object) while the screen is open.</summary>
    public void OnGameInput(object? menuInput)
    {
        if (!Screen.IsOpen || menuInput == null || ReadInput(menuInput) is not { } input)
        {
            return;
        }

        if (_input.Game(input.Action, input.State, input.Time, Now) is { } button)
        {
            Press(button);
        }
    }

    public void Update()
    {
        if (!Screen.IsOpen)
        {
            return;
        }

        switch (Screen.Request)
        {
            case PickFolderRequest pick:
                if (!_picker.Running)
                {
                    _picker.Start(pick.EditId == null ? "Add a song folder" : "Change song folder", pick.StartPath, Win32.GameWindow());
                }
                else if (_picker.TryFinish(out var path))
                {
                    Screen.FolderPicked(path);
                    RememberKeys();
                }

                return;
            case CaptureKeyRequest:
                _capture ??= new KeyCapture(Win32.IsKeyDown);
                if (!Win32.GameHasFocus())
                {
                    return;
                }

                var state = _capture.Poll();
                if (state is CaptureState.Done or CaptureState.Cancelled)
                {
                    Screen.KeyCaptured(state == CaptureState.Done ? _capture.Key : null);
                    _capture = null;
                    RememberKeys();
                }

                return;
            case RescanRequest:
                _rescan ??= Task.Run(_settings.Rescan);
                if (_rescan.IsCompleted)
                {
                    Screen.Rescanned(_rescan.IsCompletedSuccessfully
                        ? _rescan.Result
                        : MenuResult.Failed("Rescan failed: " + _rescan.Exception?.GetBaseException().Message));
                    _rescan = null;
                }

                return;
        }

        PollKeyboard();
    }

    public void Draw()
    {
        if (Screen.IsOpen)
        {
            _view.Draw(Screen, _rescan != null);
        }
    }

    private void Press(ScreenButton button)
    {
        Screen.Handle(button);
        if (!Screen.IsOpen)
        {
            _closedAt = Now;
            _log.Debug("Roadie Settings closed");
        }
    }

    private void PollKeyboard()
    {
        var focused = Win32.GameHasFocus();
        foreach (var (key, button) in ScreenInput.KeyboardKeys)
        {
            var code = Keys.VirtualKey(key);
            var down = focused && Win32.IsKeyDown(code);
            var wasDown = _keysDown.TryGetValue(code, out var d) && d;
            _keysDown[code] = down;
            if (down && !wasDown && Screen.IsOpen && _input.Keyboard(button, Now) is { } b)
            {
                Press(b);
            }
        }
    }

    private void RememberKeys()
    {
        foreach (var (key, _) in ScreenInput.KeyboardKeys)
        {
            var code = Keys.VirtualKey(key);
            _keysDown[code] = Win32.IsKeyDown(code);
        }
    }

    private (string Action, string State, double Time)? ReadInput(object menuInput)
    {
        var type = menuInput.GetType();
        if (!_inputProperties.TryGetValue(type, out var props))
        {
            var action = type.GetProperty(GameNames.MenuInputProperties[0]);
            var state = type.GetProperty(GameNames.MenuInputProperties[1]);
            var time = type.GetProperty(GameNames.MenuInputProperties[2]);
            props = action != null && state != null && time != null ? (action, state, time) : null;
            _inputProperties[type] = props;
        }

        try
        {
            if (props is { } p)
            {
                return (
                    p.Action.GetValue(menuInput)?.ToString() ?? string.Empty,
                    p.State.GetValue(menuInput)?.ToString() ?? string.Empty,
                    Convert.ToDouble(p.Time.GetValue(menuInput), System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        catch (Exception e) when (!_warnedInput)
        {
            _log.Warn("Can't read the game's menu input: " + e.Message);
            _warnedInput = true;
            return null;
        }
        catch (Exception)
        {
            return null;
        }

        if (!_warnedInput)
        {
            _log.Warn("Can't read the game's menu input (" + type.FullName + "): use the keyboard in Roadie Settings");
            _warnedInput = true;
        }

        return null;
    }
}
