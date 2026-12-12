namespace ScriptManager.Core.Models;

/// <summary>
/// Preset per-project queue run timeouts (in minutes). <see cref="NoLimit"/> (0) disables the
/// timeout; unset or unknown values default to <see cref="DefaultMinutes"/> (1 hour).
/// </summary>
public static class QueueTimeout
{
    public const int NoLimit = 0;
    public const int DefaultMinutes = 60;

    /// <summary>Selectable preset values in minutes; <see cref="NoLimit"/> disables the timeout.</summary>
    public static readonly int[] Presets = [15, 30, 45, 60, 90, 120, 180, 240, 360, 720, NoLimit];

    /// <summary>Resolves a stored value to a valid preset, defaulting to <see cref="DefaultMinutes"/>.</summary>
    public static int Resolve(int? minutes) =>
        minutes is { } m && Array.IndexOf(Presets, m) >= 0 ? m : DefaultMinutes;

    /// <summary>Converts a preset value to an active timeout in minutes, or null when unlimited.</summary>
    public static int? ToActiveMinutes(int presetMinutes) =>
        presetMinutes > 0 ? presetMinutes : null;
}
