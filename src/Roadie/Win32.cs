using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Roadie;

/// <summary>Keyboard state straight from Windows. Reading keys this way needs nothing from
/// the game or Unity, so it works whichever input system the game uses.</summary>
internal static class Win32
{
    private static readonly int ProcessId = Environment.ProcessId;

    public static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    /// <summary>Keybinds only fire while the game window is in front, so typing in another
    /// window never triggers them.</summary>
    public static bool GameHasFocus()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero)
        {
            return false;
        }

        _ = GetWindowThreadProcessId(window, out var pid);
        return pid == ProcessId;
    }

    /// <summary>The game's own window (not MelonLoader's console), or zero.</summary>
    public static IntPtr GameWindow()
    {
        var found = IntPtr.Zero;
        var className = new char[64];
        EnumWindows(
            (window, param) =>
            {
                _ = GetWindowThreadProcessId(window, out var pid);
                if (pid != ProcessId || !IsWindowVisible(window))
                {
                    return true;
                }

                var length = GetClassName(window, className, className.Length);
                if (new string(className, 0, Math.Max(0, length)) != "UnityWndClass")
                {
                    return true;
                }

                found = window;
                return false;
            },
            IntPtr.Zero);
        return found;
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, [Out] char[] name, int size);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int processId);
}
