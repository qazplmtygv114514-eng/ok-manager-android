using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScriptManager.Win32;

/// <summary>
/// Game mouse mode for the Child Session preview. RDP sends only absolute cursor positions, so a game that locks the
/// cursor in the session cannot turn its camera once the local cursor reaches the preview's edge. While capturing,
/// this reads the mouse's relative movement from Raw Input, raises <see cref="MouseMoved"/> with it for the agent to
/// replay inside the session, and keeps the local cursor hidden and still at the preview's centre: a moving local cursor
/// makes Remote Desktop send cursor positions too, which games that re-centre the cursor (Wuthering Waves) read as
/// large extra turns.
/// Must be created and used on the preview window's UI thread.
/// </summary>
internal sealed class GameMouseCapture : NativeWindow, IDisposable
{
    private static readonly long FlushIntervalTicks = Stopwatch.Frequency / 125; // 8 ms

    private bool _registered;
    private bool _capturing;
    private bool _clipped;
    private int _hideCount;
    private Rectangle _clipBounds;
    private long _accumulatedX;
    private long _accumulatedY;
    private long _accumulationStartedAt;
    private bool _disposed;

    /// <summary>Relative movement to replay in the session, raised on the UI thread.</summary>
    public event Action<int, int>? MouseMoved;

    public event Action<string>? DiagnosticLog;

    public bool IsCapturing => _capturing;

    /// <summary>
    /// Applies the wanted state: <paramref name="capture"/> true starts reading the mouse and pins the cursor to the
    /// centre of <paramref name="bounds"/> (screen coordinates); false releases everything. Cheap to call on every timer tick.
    /// </summary>
    public void Update(bool capture, Rectangle bounds)
    {
        if (_disposed) return;
        if (!capture || bounds.Width <= 0 || bounds.Height <= 0)
        {
            Release();
            return;
        }

        if (!_registered && !TryRegister())
        {
            Release();
            return;
        }

        _capturing = true;
        if (!_clipped || bounds != _clipBounds)
        {
            var cx = bounds.Left + bounds.Width / 2;
            var cy = bounds.Top + bounds.Height / 2;
            var rect = new RECT { Left = cx, Top = cy, Right = cx + 1, Bottom = cy + 1 };
            if (!ClipCursor(ref rect))
            {
                DiagnosticLog?.Invoke($"游戏鼠标：限制鼠标到预览窗口失败（错误 {Marshal.GetLastWin32Error()}）。");
                Release();
                return;
            }
            _clipBounds = bounds;
            if (!_clipped)
            {
                _clipped = true;
                HideCursor();
            }
        }

        Flush(force: false);
    }

    /// <summary>Stops capturing and gives the cursor back; with <paramref name="centerCursor"/> it lands in the middle of the preview.</summary>
    public void Release(bool centerCursor = false)
    {
        _capturing = false;
        Flush(force: true);
        _accumulatedX = 0;
        _accumulatedY = 0;
        _accumulationStartedAt = 0;

        if (_clipped)
        {
            ClipCursor(IntPtr.Zero);
            if (centerCursor)
                SetCursorPos(_clipBounds.Left + _clipBounds.Width / 2, _clipBounds.Top + _clipBounds.Height / 2);
            _clipped = false;
            _clipBounds = Rectangle.Empty;
        }

        while (_hideCount > 0)
        {
            ShowCursor(true);
            _hideCount--;
        }

        Unregister();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Release();
        if (Handle != IntPtr.Zero)
            DestroyHandle();
        _disposed = true;
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_INPUT = 0x00FF;
        if (m.Msg == WM_INPUT && _capturing)
        {
            try { ReadRawInput(m.LParam); }
            catch { /* a bad packet must not break the preview */ }
        }
        base.WndProc(ref m);
    }

    private bool TryRegister()
    {
        if (Handle == IntPtr.Zero)
        {
            // A message-only window: it receives WM_INPUT and nothing else.
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
        }

        var device = new RAWINPUTDEVICE
        {
            usUsagePage = 0x01, // generic desktop
            usUsage = 0x02,     // mouse
            dwFlags = RIDEV_INPUTSINK,
            hwndTarget = Handle
        };
        if (!RegisterRawInputDevices([device], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            DiagnosticLog?.Invoke($"游戏鼠标：注册 Raw Input 鼠标失败（错误 {Marshal.GetLastWin32Error()}）。");
            return false;
        }
        _registered = true;
        return true;
    }

    private void Unregister()
    {
        if (!_registered) return;
        var device = new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_REMOVE, hwndTarget = IntPtr.Zero };
        RegisterRawInputDevices([device], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        _registered = false;
    }

    private unsafe void ReadRawInput(IntPtr hRawInput)
    {
        const uint RID_INPUT = 0x10000003;
        const uint RIM_TYPEMOUSE = 0;
        const ushort MOUSE_MOVE_ABSOLUTE = 0x01;

        var headerSize = (uint)sizeof(RAWINPUTHEADER);
        var buffer = stackalloc byte[128];
        uint size = 128;
        var read = GetRawInputData(hRawInput, RID_INPUT, buffer, ref size, headerSize);
        if (read == uint.MaxValue || read < headerSize + (uint)sizeof(RAWMOUSE))
            return;

        var header = (RAWINPUTHEADER*)buffer;
        if (header->dwType != RIM_TYPEMOUSE)
            return;

        var mouse = (RAWMOUSE*)(buffer + headerSize);
        // Tablets and remote tools report absolute positions; only relative movement turns a camera.
        if ((mouse->usFlags & MOUSE_MOVE_ABSOLUTE) != 0 || (mouse->lLastX == 0 && mouse->lLastY == 0))
            return;

        // Send the sum so far first when the mouse reverses, so a quick back-and-forth is not cancelled out.
        if ((double)_accumulatedX * mouse->lLastX + (double)_accumulatedY * mouse->lLastY < 0)
            Flush(force: true);

        if (_accumulationStartedAt == 0)
            _accumulationStartedAt = Stopwatch.GetTimestamp();
        _accumulatedX += mouse->lLastX;
        _accumulatedY += mouse->lLastY;
        Flush(force: false);
    }

    private void Flush(bool force)
    {
        if (_accumulatedX == 0 && _accumulatedY == 0)
        {
            _accumulationStartedAt = 0;
            return;
        }
        if (!force && Stopwatch.GetTimestamp() - _accumulationStartedAt < FlushIntervalTicks)
            return;

        var x = (int)Math.Clamp(_accumulatedX, int.MinValue, int.MaxValue);
        var y = (int)Math.Clamp(_accumulatedY, int.MinValue, int.MaxValue);
        _accumulatedX = 0;
        _accumulatedY = 0;
        _accumulationStartedAt = 0;
        if (_capturing || force)
            MouseMoved?.Invoke(x, y);
    }

    private void HideCursor()
    {
        // ShowCursor keeps a count; call until it is below zero, and undo exactly that many on release.
        int count;
        do
        {
            count = ShowCursor(false);
            _hideCount++;
        }
        while (count >= 0 && _hideCount < 64);
    }

    private const uint RIDEV_REMOVE = 0x00000001;
    private const uint RIDEV_INPUTSINK = 0x00000100;

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWMOUSE
    {
        public ushort usFlags;
        public ushort padding;
        public uint ulButtons;
        public uint ulRawButtons;
        public int lLastX;
        public int lLastY;
        public uint ulExtraInformation;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern unsafe uint GetRawInputData(IntPtr hRawInput, uint uiCommand, void* pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ClipCursor(ref RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ClipCursor(IntPtr lpRect);

    [DllImport("user32.dll")]
    private static extern int ShowCursor(bool bShow);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
}
