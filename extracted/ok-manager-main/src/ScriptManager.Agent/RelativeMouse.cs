using System.Runtime.InteropServices;

namespace ScriptManager.Agent;

/// <summary>
/// Moves the Child Session mouse by relative amounts for the preview's game mouse mode. RDP only sends absolute
/// cursor positions, which cannot turn a game camera that locks the cursor; relative SendInput reaches the game's
/// raw mouse input like a real mouse does.
/// </summary>
internal static class RelativeMouse
{
    private const uint InputMouse = 0;
    private const uint MouseEventFMove = 0x0001;

    /// <summary>Moves the mouse by (<paramref name="dx"/>, <paramref name="dy"/>); returns an error message, or null when it was sent.</summary>
    public static string? MoveBy(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
            return null;

        var inputs = new[]
        {
            new MOUSE_INPUT
            {
                type = InputMouse,
                mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = MouseEventFMove }
            }
        };
        var sent = SendInput(1, inputs, Marshal.SizeOf<MOUSE_INPUT>());
        return sent == 1 ? null : $"子会话游戏鼠标移动发送失败（错误 {Marshal.GetLastWin32Error()}）。";
    }

    // MOUSEINPUT is the largest member of INPUT's union, so this has INPUT's size.
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSE_INPUT
    {
        public uint type;
        public MOUSEINPUT mi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, MOUSE_INPUT[] pInputs, int cbSize);
}
