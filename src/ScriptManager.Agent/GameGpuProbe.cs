using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ScriptManager.Agent;

/// <summary>
/// Which GPU the session's foreground app (the game) renders on: the GPU that holds most of its dedicated graphics
/// memory, read from Windows' "GPU Process Memory" performance counters. It can differ from the GPU that drives the
/// session's display, in which case Windows copies every frame from one to the other.
/// </summary>
internal static class GameGpuProbe
{
    /// <summary>Below this much dedicated memory the app is not taken for a game (a shell window, a dialog).</summary>
    private const long MinDedicatedBytes = 64L * 1024 * 1024;

    private static readonly HashSet<string> ShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "TextInputHost", "LockApp"
    };

    /// <summary>The foreground app's GPU name, or null when there is no such app or it uses no GPU to speak of.</summary>
    public static string? GetForegroundAppGpu()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == 0 || GetWindowThreadProcessId(hwnd, out var pid) == 0 || pid == 0 || pid == Environment.ProcessId)
            return null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (ShellProcesses.Contains(process.ProcessName))
                return null;
        }
        catch
        {
            return null; // exited
        }

        var luid = FindMainGpuLuid(pid);
        return luid is { } l ? DirectViewStreamer.GetAdapterNameByLuid(l) : null;
    }

    /// <summary>The LUID of the GPU holding most of the process's dedicated memory, if at least <see cref="MinDedicatedBytes"/>.</summary>
    private static unsafe long? FindMainGpuLuid(uint pid)
    {
        if (PdhOpenQueryW(null, 0, out var query) != 0) return null;
        try
        {
            if (PdhAddEnglishCounterW(query, @"\GPU Process Memory(*)\Dedicated Usage", 0, out var counter) != 0) return null;
            if (PdhCollectQueryData(query) != 0) return null;

            uint size = 0, count = 0;
            var status = PdhGetFormattedCounterArrayW(counter, PdhFmtLarge, ref size, ref count, null);
            if (status != PdhMoreData || size == 0) return null;
            var buffer = new byte[size];
            fixed (byte* p = buffer)
            {
                if (PdhGetFormattedCounterArrayW(counter, PdhFmtLarge, ref size, ref count, (CounterItem*)p) != 0) return null;
                var items = (CounterItem*)p;
                var prefix = $"pid_{pid}_";
                var perGpu = new Dictionary<long, long>();
                for (var i = 0; i < count; i++)
                {
                    var name = new string(items[i].Name);
                    if (!name.StartsWith(prefix, StringComparison.Ordinal) || items[i].CStatus != 0) continue;
                    if (ParseLuid(name) is not { } luid) continue;
                    perGpu[luid] = perGpu.GetValueOrDefault(luid) + items[i].LargeValue;
                }
                if (perGpu.Count == 0) return null;
                var top = perGpu.MaxBy(kv => kv.Value);
                return top.Value >= MinDedicatedBytes ? top.Key : null;
            }
        }
        finally
        {
            PdhCloseQuery(query);
        }
    }

    /// <summary>"pid_1234_luid_0x00000000_0x00013796_phys_0" → 0x13796.</summary>
    internal static long? ParseLuid(string instance)
    {
        var parts = instance.Split('_');
        var at = Array.IndexOf(parts, "luid");
        if (at < 0 || at + 2 >= parts.Length) return null;
        try
        {
            var high = Convert.ToInt64(parts[at + 1], 16);
            var low = Convert.ToInt64(parts[at + 2], 16);
            return (high << 32) | low;
        }
        catch
        {
            return null;
        }
    }

    private const uint PdhFmtLarge = 0x00000400;
    private const int PdhMoreData = unchecked((int)0x800007D2);

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct CounterItem
    {
        public char* Name;
        public uint CStatus;
        public long LargeValue; // PDH_FMT_COUNTERVALUE's union, aligned to 8
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhOpenQueryW(string? dataSource, nint userData, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhAddEnglishCounterW(nint query, string path, nint userData, out nint counter);
    [DllImport("pdh.dll")] private static extern int PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern unsafe int PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bufferSize, ref uint itemCount, CounterItem* items);
    [DllImport("pdh.dll")] private static extern int PdhCloseQuery(nint query);
}
