using System.Runtime.InteropServices;

namespace ScriptManager.Agent;

/// <summary>Whether the session currently shows a mouse cursor.</summary>
internal static class SessionCursor
{
    private const uint CursorShowing = 0x00000001;

    /// <summary>
    /// False when the cursor is hidden (ShowCursor) or set to none (SetCursor(NULL)), as games do while the mouse
    /// turns the camera. True when it cannot be read, so the mouse keeps working normally.
    /// </summary>
    public static bool IsVisible()
    {
        var info = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref info))
            return true;
        return (info.flags & CursorShowing) != 0 && info.hCursor != IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO
    {
        public int cbSize;
        public uint flags;
        public IntPtr hCursor;
        public int x;
        public int y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorInfo(ref CURSORINFO pci);
}
