using MelonLoader;
using MelonLoader.Utils;
using Roadie;
using Roadie.Input;
using Roadie.Menus;
using Roadie.Ui;
using Roadie.Updates;

[assembly: MelonInfo(typeof(RoadieMod), "Roadie", ModInfo.Version, "Roadie contributors", "https://github.com/MFKeegan/Roadie")]
[assembly: MelonGame("RedOctane Games", "Stage Tour")]

namespace Roadie;

/// <summary>Roadie's entry point. Kept thin: everything that can be tested without the
/// game lives in Roadie.Core.</summary>
public sealed class RoadieMod : MelonMod
{
    private readonly FpsOverlay _fps = new();
    private RoadieApp? _app;
    private HotkeyWatcher? _hotkeys;
    private ScreenController? _screen;
    private Task? _scan;
    private bool _fpsFailed;

    internal RoadieApp App => _app ?? throw new InvalidOperationException("Roadie hasn't started yet");

    public override void OnInitializeMelon()
    {
        var log = new MelonLog(LoggerInstance, () => _app?.Settings.Debug == true);
        _app = new RoadieApp(RealFileSystem.Instance, log, Path.Combine(MelonEnvironment.UserDataDirectory, "Roadie"));
        _app.EnsureSongsDir();
        _app.EnsureSettingsFile();
        _hotkeys = new HotkeyWatcher(Win32.IsKeyDown);
        StartRescan();

        // After the scan, which is what reads settings.ini.
        var updates = new UpdateChecker(ModInfo.Version, Web.Get, log);
        var app = _app;
        _scan?.ContinueWith(_ => updates.CheckAtStart(app.Settings.CheckForUpdates), TaskScheduler.Default);

        var settings = new SettingsMenu(_app);
        var gameKeybinds = new GameKeybindsMenu(_app);
        _screen = new ScreenController(new RoadieScreen(settings, new KeybindsMenu(_app), gameKeybinds, updates), settings, updates, log);
        try
        {
            GameHooks.Install(new GameContext(_app, _screen, gameKeybinds, log), HarmonyInstance);
            log.Info("Roadie " + ModInfo.Version + " loaded");
        }
        catch (Exception e)
        {
            log.Error("Couldn't hook into the game: " + e);
        }
    }

    public override void OnUpdate()
    {
        if (_app == null || _hotkeys == null)
        {
            return;
        }

        _fps.Update(_app.Settings.ShowFps && !_fpsFailed);
        try
        {
            _screen?.Update();
        }
        catch (Exception e)
        {
            LoggerInstance.Error("Roadie Settings failed: " + e);
            _screen?.Screen.Close();
        }

        try
        {
            GameControls.Update();
        }
        catch (Exception e)
        {
            LoggerInstance.Error("Couldn't update the game's controls: " + e);
            _screen?.Screen.Close();
        }

        // Keybinds are off while Roadie Settings is open: it may be waiting for a new key.
        foreach (var action in _hotkeys.Poll(_app.Settings.Keybinds, Win32.GameHasFocus() && _screen?.Screen.IsOpen != true))
        {
            if (action is Keybinds.Rescan or Keybinds.RescanAlternative)
            {
                StartRescan();
            }
        }
    }

    public override void OnGUI()
    {
        try
        {
            _screen?.Draw();
        }
        catch (Exception e)
        {
            LoggerInstance.Error("Couldn't draw Roadie Settings: " + e);
            _screen?.Screen.Close();
        }

        if (_fpsFailed)
        {
            return;
        }

        try
        {
            _fps.Draw();
        }
        catch (Exception e)
        {
            _fpsFailed = true; // or it would log this every frame
            LoggerInstance.Error("Couldn't draw the FPS counter: " + e);
        }
    }

    /// <summary>Scans on a background thread: a big library takes a second or more, which
    /// would freeze the game for that long. A press while a scan runs is ignored.</summary>
    private void StartRescan()
    {
        if (_app == null || _scan is { IsCompleted: false })
        {
            return;
        }

        var app = _app;
        _scan = Task.Run(() =>
        {
            try
            {
                app.Rescan();
            }
            catch (Exception e)
            {
                LoggerInstance.Error("Rescan failed: " + e);
            }
        });
    }
}
