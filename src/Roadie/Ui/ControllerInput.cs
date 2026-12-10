using Roadie.Menus;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Roadie.Ui;

/// <summary>Guitars, drums, gamepads and the mouse wheel on the Roadie screen, through a copy
/// of the game's menu controls (see <see cref="ScreenInput.ControllerJson"/>). The copy works
/// with every connected device, and keeps working while the game's own are turned off.</summary>
internal sealed class ControllerInput
{
    private readonly ILog _log;
    private readonly Dictionary<string, InputAction> _actions = new();
    private InputActionAsset? _asset;

    public ControllerInput(ILog log) => _log = log;

    public void Load(string gameControls)
    {
        if (_asset != null)
        {
            return;
        }

        try
        {
            if (ScreenInput.ControllerJson(gameControls) is not { } json)
            {
                _log.Warn("Couldn't find the game's menu controls: Roadie Settings only works with keyboard and mouse");
                return;
            }

            _asset = InputActionAsset.FromJson(json);
            _asset.hideFlags = HideFlags.HideAndDontSave; // kept when the game changes scenes
            foreach (var name in ScreenInput.ControllerActions.Select(a => a.Action).Append(ScreenInput.ScrollUp).Append(ScreenInput.ScrollDown))
            {
                if (_asset.FindAction(ScreenInput.MenuMap + "/" + name, false) is { } action)
                {
                    _actions[name] = action;
                }
            }

            // Always on: a button that's already held when controls are turned on can count
            // as a press.
            _asset.Enable();
            _log.Debug("Roadie Settings can use " + _actions.Count + " controller buttons");
        }
        catch (Exception e)
        {
            _actions.Clear();
            _log.Warn("Roadie Settings only works with keyboard and mouse: " + e.Message);
        }
    }

    public bool IsDown(string action) => _actions.TryGetValue(action, out var a) && a.IsPressed();
}
