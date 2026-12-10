using HarmonyLib;
using Roadie.Input;
using UnityEngine.InputSystem;

namespace Roadie;

/// <summary>The game's own controls: gives the player's keys to every set of controls the
/// game makes, and turns off the ones its menus use while Roadie's screen is open.
/// Everything here runs on the game's main thread.</summary>
internal static class GameControls
{
    private static readonly List<ControlSet> Sets = new();
    private static GameContext? _ctx;
    private static object? _appliedSettings;
    private static bool _listed;

    public static bool Install(HarmonyLib.Harmony harmony, GameContext ctx)
    {
        _ctx = ctx;
        var methods = GameMethods.Find(GameNames.InputMethods, "the game's own keybinds can't be changed in Roadie Settings", ctx.Log);
        if (methods == null)
        {
            return false;
        }

        harmony.Patch(
            methods[GameNames.InputManager + ".CreatePlayerActions"],
            postfix: new HarmonyMethod(typeof(GameControls), nameof(AfterCreatePlayerActions)));
        harmony.Patch(
            methods[GameNames.PlayerActions + ".SetDevice"],
            postfix: new HarmonyMethod(typeof(GameControls), nameof(AfterSetDevice)));
        harmony.Patch(
            methods[GameNames.EventSystem + ".Update"],
            prefix: new HarmonyMethod(typeof(GameControls), nameof(BeforeEventSystemUpdate)));
        return true;
    }

    /// <summary>Once a frame: applies changed keybinds, and blocks or unblocks the game's menus.</summary>
    public static void Update()
    {
        if (_ctx == null)
        {
            return;
        }

        Sets.RemoveAll(s => !s.Asset);
        if (!ReferenceEquals(_appliedSettings, _ctx.App.Settings))
        {
            _appliedSettings = _ctx.App.Settings; // replaced, never edited, when something changes
            foreach (var set in Sets)
            {
                Apply(set);
            }
        }

        var block = _ctx.Screen.BlocksGameInput;
        foreach (var set in Sets)
        {
            if (block)
            {
                foreach (var name in GameNames.MenuActionMaps)
                {
                    var map = set.Asset.FindActionMap(name, false);
                    if (map is { enabled: true })
                    {
                        map.Disable();
                        set.Blocked.Add(name);
                    }
                }
            }
            else if (set.Blocked.Count > 0)
            {
                foreach (var name in set.Blocked)
                {
                    set.Asset.FindActionMap(name, false)?.Enable();
                }

                set.Blocked.Clear();
            }
        }
    }

    private static void AfterCreatePlayerActions(object? __result) => Track(__result);

    private static void AfterSetDevice(object __instance) => Track(__instance);

    /// <summary>The mouse: without this, Unity doesn't tell the game's buttons about it.</summary>
    private static bool BeforeEventSystemUpdate() => _ctx?.Screen.BlocksGameInput != true;

    private static void Track(object? playerActions)
    {
        try
        {
            if (playerActions == null
                || AccessTools.Property(playerActions.GetType(), GameNames.PlayerActionsAsset)?.GetValue(playerActions) is not InputActionAsset asset
                || Sets.Any(s => s.Asset.Pointer == asset.Pointer))
            {
                return;
            }

            var json = asset.ToJson();
            var set = new ControlSet(playerActions, asset, GameBindings.Parse(json));
            Sets.Add(set);
            if (!_listed && set.Bindings.Count > 0)
            {
                _listed = true;
                _ctx?.GameKeybinds.SetBindings(set.Bindings);
                _ctx?.Screen.SetGameControls(json);
                _ctx?.Log.Info("Found " + set.Bindings.Count + " keyboard controls in the game");
            }

            Apply(set);
        }
        catch (Exception e)
        {
            _ctx?.Log.Warn("Couldn't read the game's controls: " + e.Message);
        }
    }

    private static void Apply(ControlSet set)
    {
        if (_ctx == null)
        {
            return;
        }

        try
        {
            var changed = false;
            foreach (var b in set.Bindings)
            {
                // null: the game's own key. Empty: no key (an empty path turns a binding off).
                var wanted = !_ctx.App.Settings.GameKeys.TryGetValue(b.Id, out var name)
                    ? null
                    : GameKeys.Find(name) is { } key ? GameKeys.Path(key) : string.Empty;
                var slot = (b.Map, b.Action, b.Index);
                set.Applied.TryGetValue(slot, out var current);
                if (wanted == current || set.Asset.FindAction(b.Map + "/" + b.Action, false) is not { } action)
                {
                    continue;
                }

                if (wanted == null)
                {
                    InputActionRebindingExtensions.RemoveBindingOverride(action, b.Index);
                }
                else
                {
                    InputActionRebindingExtensions.ApplyBindingOverride(action, b.Index, wanted);
                }

                set.Applied[slot] = wanted;
                changed = true;
            }

            foreach (var b in set.Bindings.Where(b => b.CanHaveAlternative))
            {
                changed |= ApplyAlternative(set, b);
            }

            if (changed)
            {
                UpdateGlyphs(set.PlayerActions);
            }
        }
        catch (Exception e)
        {
            _ctx.Log.Warn("Couldn't change the game's keybinds: " + e.Message);
        }
    }

    /// <summary>The game has no binding for an alternative key, so Roadie adds one the first
    /// time there's a key for it, and changes that from then on.</summary>
    private static bool ApplyAlternative(ControlSet set, GameBinding b)
    {
        var path = _ctx!.App.Settings.GameKeys.TryGetValue(b.AlternativeId, out var name) && GameKeys.Find(name) is { } key
            ? GameKeys.Path(key)
            : string.Empty;
        var slot = (b.Map, b.Action, b.Index);
        var has = set.Alternatives.TryGetValue(slot, out var added);
        if ((has ? added.Path : string.Empty) == path || set.Asset.FindAction(b.Map + "/" + b.Action, false) is not { } action)
        {
            return false;
        }

        if (has)
        {
            InputActionRebindingExtensions.ApplyBindingOverride(action, added.Index, path);
            set.Alternatives[slot] = (added.Index, path);
            return true;
        }

        var map = set.Asset.FindActionMap(b.Map, false);
        var enabled = map is { enabled: true };
        if (enabled)
        {
            map!.Disable();
        }

        // It goes after the action's other bindings, including alternatives added before it.
        var index = b.ActionBindings + set.Alternatives.Keys.Count(k => k.Map == b.Map && k.Action == b.Action);
        InputActionSetupExtensions.AddBinding(action, path, b.Interactions, b.Processors, string.Join(";", b.Groups));
        set.Alternatives[slot] = (index, path);
        if (enabled)
        {
            map!.Enable();
        }

        return true;
    }

    /// <summary>The key names in the game's button hints.</summary>
    private static void UpdateGlyphs(object playerActions)
    {
        var type = playerActions.GetType();
        if (AccessTools.Property(type, GameNames.PlayerActionsDevice)?.GetValue(playerActions) != null)
        {
            AccessTools.Method(type, GameNames.PlayerActionsUpdateGlyphs)?.Invoke(playerActions, null);
        }
    }

    private sealed record ControlSet(object PlayerActions, InputActionAsset Asset, List<GameBinding> Bindings)
    {
        /// <summary>Menu action maps Roadie turned off and has to turn back on.</summary>
        public HashSet<string> Blocked { get; } = new();

        public Dictionary<(string Map, string Action, int Index), string?> Applied { get; } = new();

        /// <summary>Bindings Roadie added for alternative keys: where they are and their key's path.</summary>
        public Dictionary<(string Map, string Action, int Index), (int Index, string Path)> Alternatives { get; } = new();
    }
}
