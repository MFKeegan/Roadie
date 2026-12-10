using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppEliteSDF;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppTMPro;
using UnityEngine;

namespace Roadie.Ui;

/// <summary>Puts a "Roadie Settings" button in the game's main menu, between Settings and
/// Quit Game. It's a copy of the game's own Settings button, so it looks and behaves like
/// the others; choosing it opens the Roadie screen instead of the game's settings.
/// <see cref="GameControls"/> keeps the game's menus still while that screen is open.
///
/// The game's classes are found by name (see <see cref="GameNames"/>). If a game update
/// renames one, Roadie logs a warning and leaves the menu alone.</summary>
internal static class MainMenuEntry
{
    private const string ButtonText = "Roadie Settings";
    private const string PreviewText = "Add your song folders and change Roadie's keybinds.";

    /// <summary>How far the panel's title and buttons move up, so one more button fits.</summary>
    private const float TitleShift = 12f;
    private const float ButtonsShift = 22f;

    private static readonly Color Purple = new(0.24f, 0.08f, 0.42f, 1f);
    private static readonly Color SelectedPurple = new(0.46f, 0.16f, 0.78f, 1f);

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

        var methods = GameMethods.Find(
            GameNames.MenuMethods, "Roadie Settings won't be in the main menu. You can still edit settings.ini.", log);
        if (methods == null)
        {
            return false;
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

        Paint(button.transform.Find(GameNames.IdleBackground), Purple);
        Paint(button.transform.Find(GameNames.SelectedBackground), SelectedPurple);
        MakeRoom(menu.transform.Find(GameNames.MenuPanel));

        _button = button.Pointer;
        _selected = false;
        _previewWas = null;

        var preview = menu.transform.Find(GameNames.SettingsPreview);
        _previewTitle = preview?.Find(GameNames.PreviewTitle)?.GetComponentInChildren<TMP_Text>(true);
        _previewDescription = preview?.Find(GameNames.PreviewDescription)?.GetComponentInChildren<TMP_Text>(true);
        _log?.Debug("Added Roadie Settings to the main menu");
    }

    private static void Paint(Transform? background, Color color)
    {
        var shape = background?.GetComponentInChildren<SDF>(true);
        if (shape != null)
        {
            shape.m_UseGradientPrimaryColor = false;
            shape.primaryColor = color;
        }
    }

    /// <summary>Moves everything in the panel up (the submenus too, so they line up), or the
    /// last button would touch the panel's bottom edge.</summary>
    private static void MakeRoom(Transform? panel)
    {
        for (var i = 0; i < (panel?.childCount ?? 0); i++)
        {
            var child = panel!.GetChild(i);
            var position = child.localPosition;
            position.y += child.name == GameNames.MenuTitle ? TitleShift : ButtonsShift;
            child.localPosition = position;
        }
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
        if (_ui is { BlocksGameInput: true })
        {
            __result = true; // nothing behind Roadie's screen can be pressed
            return false;
        }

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
                _previewTitle.maxVisibleCharacters = int.MaxValue; // the game limits it to "Settings"
                _previewDescription.text = _ui?.Screen.UpdateNotice is { } notice ? notice + " " + PreviewText : PreviewText;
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

    private static string ClassName(Il2CppObjectBase obj)
    {
        var name = IL2CPP.il2cpp_class_get_name(IL2CPP.il2cpp_object_get_class(obj.Pointer));
        return Marshal.PtrToStringAnsi(name) ?? string.Empty;
    }
}
