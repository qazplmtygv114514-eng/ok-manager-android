using System.Runtime.InteropServices;
using System.Text;

namespace ScriptManager.Win32;

/// <summary>
/// Dismisses Windows 11 SystemApps launch-error dialogs (e.g. ClickToDo.exe / AIXHost.exe
/// "Windows cannot access the specified device, path, or file") inside the current interactive
/// session (Child Session) so they cannot obstruct game windows or OCR.
/// </summary>
public static class SystemAppsErrorDialogDismisser
{
    private const string DialogClassName = "#32770";
    private const uint WM_CLOSE = 0x0010;
    private const uint BM_CLICK = 0x00F5;
    private const int IDOK = 1;

    /// <summary>
    /// Matches standard Win32 #32770 error dialogs whose title is an executable path under
    /// <c>C:\Windows\SystemApps\</c> (for example <c>C:\WINDOWS\SystemApps\MicrosoftWindows.Client.CoreAI_...\ClickToDo.exe</c>).
    /// </summary>
    public static bool IsSystemAppsLaunchErrorDialog(string? className, string? title, string? windowsDirectory = null)
    {
        if (!string.Equals(className, DialogClassName, StringComparison.Ordinal))
            return false;

        if (string.IsNullOrWhiteSpace(title))
            return false;

        var trimmed = title.Trim();
        if (!trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return false;

        var winDir = string.IsNullOrWhiteSpace(windowsDirectory)
            ? Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            : windowsDirectory;
        if (string.IsNullOrWhiteSpace(winDir))
            winDir = @"C:\Windows";

        var prefix = Path.Combine(winDir.TrimEnd('\\', '/'), "SystemApps") + @"\";
        return trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Enumerates visible top-level windows in the caller's session/desktop and dismisses any
    /// matching SystemApps launch-error dialogs. Returns the number of dialogs dismissed.
    /// </summary>
    public static int DismissVisibleDialogs(Action<string>? onDismissed = null)
    {
        var dismissed = 0;
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd))
                return true;

            var className = ReadClassName(hwnd);
            if (!string.Equals(className, DialogClassName, StringComparison.Ordinal))
                return true;

            var title = ReadWindowText(hwnd);
            if (!IsSystemAppsLaunchErrorDialog(className, title, winDir))
                return true;

            var okButton = GetDlgItem(hwnd, IDOK);
            if (okButton != IntPtr.Zero)
            {
                PostMessage(okButton, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
            }
            PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            dismissed++;
            onDismissed?.Invoke(title);
            return true;
        }, IntPtr.Zero);

        return dismissed;
    }

    private static string ReadClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(64);
        var len = GetClassNameW(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString(0, len) : string.Empty;
    }

    private static string ReadWindowText(IntPtr hwnd)
    {
        var len = GetWindowTextLengthW(hwnd);
        if (len <= 0 || len > 1024)
            return string.Empty;
        var sb = new StringBuilder(len + 1);
        var actual = GetWindowTextW(hwnd, sb, sb.Capacity);
        return actual > 0 ? sb.ToString(0, actual) : string.Empty;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDlgItem(IntPtr hDlg, int nIDDlgItem);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
}
