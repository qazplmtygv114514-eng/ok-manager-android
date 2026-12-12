using System.Diagnostics;
using System.Text;

namespace ScriptManager.App.Services;

/// <summary>
/// Records how long startup takes, from the moment Windows created the process until the
/// project list is on screen. The summary goes to the system log once the UI is fully displayed.
/// Set OKM_STARTUP_TRACE to a file path to also append the timings there; add
/// OKM_STARTUP_EXIT=1 to quit right after, which lets a script measure many starts in a row.
/// </summary>
public static class StartupTrace
{
    private static readonly long ProcessStartTicks = GetProcessStartTicks();
    private static readonly List<(string Name, double Ms)> Marks = new();
    private static bool _completed;

    public static bool IsCompleted => _completed;

    public static void Mark(string name)
    {
        if (_completed) return;
        var ms = (Stopwatch.GetTimestamp() - ProcessStartTicks) * 1000.0 / Stopwatch.Frequency;
        lock (Marks) Marks.Add((name, ms));
    }

    /// <summary>Records the final mark and returns a one-line summary, or null when already completed.</summary>
    public static string? Complete(string name)
    {
        if (_completed) return null;
        Mark(name);
        _completed = true;

        string summary;
        lock (Marks)
            summary = string.Join(", ", Marks.Select(m => $"{m.Name}={m.Ms:F0}ms"));

        var tracePath = Environment.GetEnvironmentVariable("OKM_STARTUP_TRACE");
        if (!string.IsNullOrWhiteSpace(tracePath))
        {
            try { File.AppendAllText(tracePath, summary + Environment.NewLine, Encoding.UTF8); }
            catch { /* tracing must never break startup */ }
        }
        return summary;
    }

    public static bool ExitWhenComplete =>
        Environment.GetEnvironmentVariable("OKM_STARTUP_EXIT") == "1";

    /// <summary>The process creation time as a Stopwatch timestamp, so the runtime's own startup is included.</summary>
    private static long GetProcessStartTicks()
    {
        var now = Stopwatch.GetTimestamp();
        try
        {
            var started = Process.GetCurrentProcess().StartTime.ToUniversalTime();
            var elapsed = DateTime.UtcNow - started;
            if (elapsed > TimeSpan.Zero && elapsed < TimeSpan.FromMinutes(5))
                return now - (long)(elapsed.TotalSeconds * Stopwatch.Frequency);
        }
        catch
        {
            // Fall back to "now" when the start time cannot be read.
        }
        return now;
    }
}
