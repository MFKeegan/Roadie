using System.Diagnostics;
using Roadie.Input;
using Roadie.Menus;
using Roadie.Updates;

namespace Roadie.Ui;

/// <summary>Runs the Roadie screen in the game: feeds it keys, guitar and gamepad buttons and
/// mouse clicks, carries out what it asks for (folder picker, key capture, rescans, update
/// checks) and draws it. Everything it calls into the game for happens on the game's main thread (from OnUpdate, OnGUI and Harmony patches).</summary>
internal sealed class ScreenController
{
    /// <summary>After the screen closes, the game's menus stay blocked until its keys are let
    /// go and then this long, so the key that closed it doesn't also do something in the game.</summary>
    private const double CloseGraceSeconds = 0.2;

    /// <summary>Holding Up or Down keeps moving: the keybind list is long.</summary>
    private const double RepeatDelaySeconds = 0.4;
    private const double RepeatSeconds = 0.06;

    private readonly ILog _log;
    private readonly SettingsMenu _settings;
    private readonly UpdateChecker _updates;
    private readonly ScreenView _view = new();
    private readonly FolderPicker _picker;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<string, bool> _down = new();
    private readonly ControllerInput _controller;
    private KeyCapture? _capture;
    private GameKeyCapture? _gameCapture;
    private string? _held;
    private double _repeatAt;
    private Task<MenuResult>? _rescan;
    private Task<MenuResult>? _updateCheck;
    private double _closedAt = double.NegativeInfinity;
    private bool _releasing;
    private bool _mouseDown;
    private bool _wasFocused;
    private bool _usedController;
    private ScreenTarget? _hovered;

    public ScreenController(RoadieScreen screen, SettingsMenu settings, UpdateChecker updates, ILog log)
    {
        Screen = screen;
        _settings = settings;
        _updates = updates;
        _log = log;
        _picker = new FolderPicker(log);
        _controller = new ControllerInput(log);
    }

    public RoadieScreen Screen { get; }

    /// <summary>Takes the game's controls, so guitars and gamepads work on the screen.</summary>
    public void SetGameControls(string json) => _controller.Load(json);

    /// <summary>Whether the game's menus should ignore input right now.</summary>
    public bool BlocksGameInput => Screen.IsOpen || _releasing || Now - _closedAt < CloseGraceSeconds;

    private double Now => _clock.Elapsed.TotalSeconds;

    public void Open()
    {
        if (Screen.IsOpen)
        {
            return;
        }

        Screen.Open();
        _capture = null;
        _gameCapture = null;
        RememberKeys(); // the key that opened the screen isn't a press on it
        _log.Debug("Roadie Settings opened");
    }

    public void Update()
    {
        if (!Screen.IsOpen)
        {
            if (_releasing)
            {
                _closedAt = Now;
                _releasing = Win32.GameHasFocus() && (Win32.IsMouseDown() || Inputs().Any(i => i.Down));
            }

            return;
        }

        PollMouse();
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
            case CaptureKeyRequest when ControllerPressed(ScreenButton.Back):
                Screen.CancelCapture();
                StopCapture();
                return;
            case CaptureKeyRequest { Game: true }:
                _gameCapture ??= new GameKeyCapture(Win32.IsKeyDown);
                if (Win32.GameHasFocus() && _gameCapture.Poll() is CaptureState.Done or CaptureState.Cancelled)
                {
                    Screen.GameKeyCaptured(_gameCapture.Key);
                    _gameCapture = null;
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
            case CheckForUpdatesRequest:
                _updateCheck ??= Task.Run(_updates.Check);
                if (_updateCheck.IsCompleted)
                {
                    Screen.UpdatesChecked(_updateCheck.IsCompletedSuccessfully
                        ? _updateCheck.Result
                        : MenuResult.Failed("Couldn't check for updates: " + _updateCheck.Exception?.GetBaseException().Message));
                    _updateCheck = null;
                    RememberKeys();
                }

                return;
            case OpenPageRequest page:
                Screen.PageOpened(Web.Open(page.Url));
                RememberKeys();
                return;
        }

        PollButtons();
    }

    public void Draw()
    {
        if (Screen.IsOpen)
        {
            _view.Draw(Screen, _rescan != null, _hovered, _usedController);
        }
    }

    /// <summary>Everything that presses a button on the screen.</summary>
    private IEnumerable<(string Id, ScreenButton Button, bool Controller, bool Down)> Inputs()
    {
        foreach (var (key, button) in ScreenInput.KeyboardKeys)
        {
            yield return ("key " + key, button, false, Win32.IsKeyDown(Keys.VirtualKey(key)));
        }

        foreach (var (action, button) in ScreenInput.ControllerActions)
        {
            yield return ("controller " + action, button, true, _controller.IsDown(action));
        }
    }

    private void PollButtons()
    {
        var focused = Win32.GameHasFocus();
        foreach (var (id, button, controller, isDown) in Inputs())
        {
            var down = focused && isDown;
            var wasDown = _down.TryGetValue(id, out var d) && d;
            _down[id] = down;
            var repeat = down && wasDown && id == _held && Now >= _repeatAt;
            if (down && !wasDown)
            {
                _held = button is ScreenButton.Up or ScreenButton.Down ? id : null;
                _repeatAt = Now + RepeatDelaySeconds;
                _usedController = controller;
            }
            else if (repeat)
            {
                _repeatAt = Now + RepeatSeconds;
            }

            if (((down && !wasDown) || repeat) && Screen.IsOpen && Screen.Request == null)
            {
                Screen.Handle(button);
                AfterInput();
            }
        }
    }

    /// <summary>Whether a controller button was just pressed, while the screen waits for a key
    /// and <see cref="PollButtons"/> isn't called.</summary>
    private bool ControllerPressed(ScreenButton button)
    {
        var pressed = false;
        foreach (var (id, _, _, down) in Inputs().Where(i => i.Controller && i.Button == button))
        {
            pressed |= down && !(_down.TryGetValue(id, out var d) && d) && Win32.GameHasFocus();
            _down[id] = down;
        }

        return pressed;
    }

    private void PollMouse()
    {
        var focused = Win32.GameHasFocus();
        var down = Win32.IsMouseDown();

        // The click that brings the game's window to the front only does that.
        var clicked = down && !_mouseDown && focused && _wasFocused;
        _mouseDown = down;
        _wasFocused = focused;
        _hovered = focused ? _view.At(Win32.Mouse()) : null;
        if (focused)
        {
            _view.Scroll((_controller.IsDown(ScreenInput.ScrollDown) ? 1 : 0) - (_controller.IsDown(ScreenInput.ScrollUp) ? 1 : 0));
        }

        if (!clicked || _hovered == null)
        {
            return;
        }

        _usedController = false;
        var capturing = Screen.Request is CaptureKeyRequest;
        Screen.Click(_hovered);
        if (capturing && Screen.Request == null)
        {
            StopCapture();
        }

        AfterInput();
    }

    private void StopCapture()
    {
        _capture = null;
        _gameCapture = null;
        RememberKeys();
    }

    private void AfterInput()
    {
        if (!Screen.IsOpen)
        {
            _closedAt = Now;
            _releasing = true;
            _log.Debug("Roadie Settings closed");
        }
    }

    /// <summary>Whatever is held now isn't a press until it's let go.</summary>
    private void RememberKeys()
    {
        _held = null;
        _hovered = null;
        _mouseDown = Win32.IsMouseDown();
        foreach (var (id, _, _, down) in Inputs())
        {
            _down[id] = down;
        }
    }
}
