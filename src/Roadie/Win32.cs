using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Roadie;

/// <summary>Keyboard state straight from Windows. Reading keys this way needs nothing from
/// the game or Unity, so it works whichever input system the game uses.</summary>
internal static class Win32
{
    private static readonly int ProcessId = Environment.ProcessId;

    public static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    /// <summary>Whether a key is down, going by its place on the keyboard where the game does.</summary>
    public static bool IsKeyDown(Input.GameKey key)
    {
        var code = key.Scan != 0 ? (int)MapVirtualKey((uint)key.Scan, 1 /* scan code to virtual key */) : key.VirtualKey;
        return code != 0 && IsKeyDown(code);
    }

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

    /// <summary>The left mouse button, or the right one if they're swapped in Windows.</summary>
    public static bool IsMouseDown() => IsKeyDown(GetSystemMetrics(23 /* SM_SWAPBUTTON */) != 0 ? 2 : 1);

    /// <summary>Where the mouse is in the game's window, from 0 to 1 (left to right and top to
    /// bottom), or null when it's outside.</summary>
    public static (float X, float Y)? Mouse()
    {
        var window = GameWindow();
        if (window == IntPtr.Zero || !GetCursorPos(out var point) || !ScreenToClient(window, ref point) || !GetClientRect(window, out var client)
            || client.Right <= 0 || client.Bottom <= 0)
        {
            return null;
        }

        var (x, y) = ((float)point.X / client.Right, (float)point.Y / client.Bottom);
        return x is >= 0 and < 1 && y is >= 0 and < 1 ? (x, y) : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ClientRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(IntPtr window, ref Point point);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr window, out ClientRect rect);

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, [Out] char[] name, int size);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int processId);
}
