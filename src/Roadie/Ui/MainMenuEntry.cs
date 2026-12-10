using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppTMPro;
using UnityEngine;

namespace Roadie.Ui;

/// <summary>Puts a "Roadie Settings" button in the game's main menu, between Settings and
/// Quit Game. It's a copy of the game's own Settings button, so it looks and behaves like
/// the others; choosing it opens the Roadie screen instead of the game's settings. While
/// that screen is open, the game's menus don't get any input.
///
/// The game's classes are found by name (see <see cref="GameNames"/>). If a game update
/// renames one, Roadie logs a warning and leaves the menu alone.</summary>
internal static class MainMenuEntry
{
    private const string ButtonText = "Roadie Settings";
    private const string PreviewText = "Add your song folders and change Roadie's keybinds.";

    private static ScreenController? _ui;
    private static ILog? _log;
    private static IntPtr _button;
    private static bool _selected;
    private static TMP_Text? _previewTitle;
    private static TMP_Text? _previewDescription;
    private static (string Title, string Description)? _previewWas;

    public static bool Install(HarmonyLib.Harmony harmony, ScreenController ui, ILog log)
    {
        _ui = ui;
        _log = log;

        var methods = new Dictionary<string, MethodBase>();
        foreach (var (type, method, parameters) in GameNames.Methods)
        {
            var found = AccessTools.TypeByName(type) is { } t
                ? AccessTools.GetDeclaredMethods(t).FirstOrDefault(m => m.Name == method && m.GetParameters().Length == parameters)
                : null;
            if (found == null)
            {
                log.Warn("Can't find " + type + "." + method + " in the game (it may have updated): Roadie Settings won't be in the main menu. You can still edit settings.ini.");
                return false;
            }

            methods[type + "." + method] = found;
        }

        void Patch(string type, string method, string? prefix = null, string? postfix = null)
        {
            harmony.Patch(
                methods[type + "." + method],
                prefix: prefix == null ? null : new HarmonyMethod(typeof(MainMenuEntry), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(MainMenuEntry), postfix));
        }

        Patch(GameNames.MainMenu, "Start", postfix: nameof(AfterMainMenuStart));
        Patch(GameNames.MainMenu, "ShowPreview", postfix: nameof(AfterShowPreview));
        Patch(GameNames.AsyncButton, "OnSubmit", prefix: nameof(BeforeSubmit));
        Patch(GameNames.AsyncButton, "OnSelect", prefix: nameof(BeforeSelect));
        Patch(GameNames.NavManager, "HandleMenuAction", prefix: nameof(BeforeNavInput));
        Patch(GameNames.Page, "HandleMenuAction", prefix: nameof(BeforePageInput));
        return true;
    }

    private static void AfterMainMenuStart(object __instance)
    {
        try
        {
            AddButton((Component)__instance);
        }
        catch (Exception e)
        {
            _log?.Warn("Couldn't add Roadie Settings to the main menu: " + e.Message);
        }
    }

    private static void AddButton(Component menu)
    {
        var buttons = menu.transform.Find(GameNames.MainButtons);
        var settings = buttons?.Find(GameNames.SettingsButton);
        if (buttons == null || settings == null)
        {
            _log?.Warn("Couldn't find the main menu's Settings button (the game may have updated): Roadie Settings won't be in the main menu");
            return;
        }

        var existing = buttons.Find(GameNames.RoadieButton);
        if (existing != null)
        {
            _button = existing.gameObject.Pointer;
            return;
        }

        var button = UnityEngine.Object.Instantiate(settings.gameObject, buttons);
        button.name = GameNames.RoadieButton;
        button.transform.SetSiblingIndex(settings.GetSiblingIndex() + 1);
        RemoveLocalization(button);
        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.text = ButtonText;
        }

        _button = button.Pointer;
        _selected = false;
        _previewWas = null;

        var preview = menu.transform.Find(GameNames.SettingsPreview);
        _previewTitle = preview?.Find(GameNames.PreviewTitle)?.GetComponentInChildren<TMP_Text>(true);
        _previewDescription = preview?.Find(GameNames.PreviewDescription)?.GetComponentInChildren<TMP_Text>(true);
        _log?.Debug("Added Roadie Settings to the main menu");
    }

    /// <summary>The copied button would otherwise put the game's translated "Settings" back.</summary>
    private static void RemoveLocalization(GameObject root)
    {
        foreach (var component in root.GetComponentsInChildren<Component>(true))
        {
            if (component != null && ClassName(component) == GameNames.LocalizeText)
            {
                UnityEngine.Object.DestroyImmediate(component);
            }
        }
    }

    private static bool IsRoadieButton(object instance) =>
        _button != IntPtr.Zero && instance is Component c && c.gameObject.Pointer == _button;

    private static bool BeforeSubmit(object __instance, ref bool __result)
    {
        if (!IsRoadieButton(__instance))
        {
            return true;
        }

        try
        {
            _ui?.Open();
        }
        catch (Exception e)
        {
            _log?.Warn("Couldn't open Roadie Settings: " + e);
        }

        __result = true;
        return false;
    }

    private static void BeforeSelect(object __instance) => _selected = IsRoadieButton(__instance);

    /// <summary>The copied button shows the Settings preview panel; while it's selected,
    /// the panel says what Roadie Settings is instead.</summary>
    private static void AfterShowPreview()
    {
        try
        {
            if (_previewTitle == null || _previewDescription == null || _previewTitle.WasCollected || _previewDescription.WasCollected)
            {
                return;
            }

            if (_selected)
            {
                _previewWas ??= (_previewTitle.text, _previewDescription.text);
                _previewTitle.text = ButtonText;
                _previewDescription.text = PreviewText;
            }
            else if (_previewWas is { } was)
            {
                _previewTitle.text = was.Title;
                _previewDescription.text = was.Description;
                _previewWas = null;
            }
        }
        catch (Exception e)
        {
            _log?.Debug("Couldn't update the preview panel: " + e.Message);
        }
    }

    // The game hands each menu input (a MenuInput) to these. While Roadie's screen is
    // open, it gets the input and the game's menus don't.
    private static bool BeforeNavInput(object __1, ref bool __result)
    {
        if (_ui is not { BlocksGameInput: true })
        {
            return true;
        }

        _ui.OnGameInput(__1);
        __result = true;
        return false;
    }

    private static bool BeforePageInput(object __1)
    {
        if (_ui is not { BlocksGameInput: true })
        {
            return true;
        }

        _ui.OnGameInput(__1);
        return false;
    }

    private static string ClassName(Il2CppObjectBase obj)
    {
        var name = IL2CPP.il2cpp_class_get_name(IL2CPP.il2cpp_object_get_class(obj.Pointer));
        return Marshal.PtrToStringAnsi(name) ?? string.Empty;
    }
}
