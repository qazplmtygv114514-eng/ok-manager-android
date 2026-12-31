using System.Text.Json;

namespace ScriptManager.Android;

public enum AndroidSupportKind
{
    NativeAndroid,
    AndroidAutomation,
    WindowsOnly,
    CatalogOnly
}

public sealed record AndroidProjectCapability(
    AndroidSupportKind Kind,
    string Label,
    string Description,
    bool CanRunOnDevice);

/// <summary>
/// Interprets optional Android-specific metadata without treating Windows packages
/// as installable or executable on an Android device.
/// </summary>
public static class AndroidProjectCompatibility
{
    public static AndroidProjectCapability Analyze(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object)
            return CatalogOnly();

        if (definition.TryGetProperty("android", out var android) &&
            android.ValueKind == JsonValueKind.Object)
        {
            var supported = ReadBoolean(android, "supported");
            var automation = ReadBoolean(android, "automationSupported");
            var packageName = ReadString(android, "packageName");
            var apkUrl = ReadString(android, "apkUrl");

            if (supported || automation || !string.IsNullOrWhiteSpace(packageName) ||
                !string.IsNullOrWhiteSpace(apkUrl))
            {
                if (automation)
                {
                    return new AndroidProjectCapability(
                        AndroidSupportKind.AndroidAutomation,
                        "安卓自动化可用",
                        "项目声明了安卓自动化支持。实际运行前仍需完成对应权限和设备能力检查。",
                        true);
                }

                return new AndroidProjectCapability(
                    AndroidSupportKind.NativeAndroid,
                    "安卓版本可用",
                    "项目提供了安卓平台信息。安装或启动时仍需验证 APK 来源、签名和系统兼容性。",
                    true);
            }
        }

        if (HasAndroidSource(definition))
        {
            return new AndroidProjectCapability(
                AndroidSupportKind.NativeAndroid,
                "安卓版本可用",
                "检测到 Android 平台下载源；下载后仍需由 Android 系统确认安装。",
                true);
        }

        if (HasWindowsOnlyConfiguration(definition))
        {
            return new AndroidProjectCapability(
                AndroidSupportKind.WindowsOnly,
                "仅 Windows",
                "当前配置指向 Windows 程序或 Windows 专用运行环境，不能在手机本机直接执行。",
                false);
        }

        return CatalogOnly();
    }

    private static bool HasAndroidSource(JsonElement definition)
    {
        if (!definition.TryGetProperty("sources", out var sources) ||
            sources.ValueKind != JsonValueKind.Array)
            return false;

        foreach (var source in sources.EnumerateArray())
        {
            if (source.ValueKind != JsonValueKind.Object)
                continue;

            var os = ReadString(source, "os");
            var platform = ReadString(source, "platform");
            if (IsAndroid(os) || IsAndroid(platform))
                return true;
        }

        return false;
    }

    private static bool HasWindowsOnlyConfiguration(JsonElement definition)
    {
        if (definition.TryGetProperty("sources", out var sources) &&
            sources.ValueKind == JsonValueKind.Array)
        {
            foreach (var source in sources.EnumerateArray())
            {
                if (source.ValueKind != JsonValueKind.Object)
                    continue;

                var os = ReadString(source, "os");
                var platform = ReadString(source, "platform");
                if (IsWindows(os) || IsWindows(platform))
                    return true;
            }
        }

        var executable = ReadString(definition, "executable");
        var extension = Path.GetExtension(executable);
        if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
            return true;

        return ReadBoolean(definition, "supportsChildSession") ||
               ReadBoolean(definition, "supportsEmulator") ||
               ReadBoolean(definition, "requiresAdmin");
    }

    private static bool IsAndroid(string value) =>
        value.Equals("android", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("android-arm64", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("android-arm", StringComparison.OrdinalIgnoreCase);

    private static bool IsWindows(string value) =>
        value.Equals("win", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("windows", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("win32", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("win-x64", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("win-arm64", StringComparison.OrdinalIgnoreCase);

    private static bool ReadBoolean(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) &&
        (value.ValueKind == JsonValueKind.True ||
         (value.ValueKind == JsonValueKind.String &&
          bool.TryParse(value.GetString(), out var parsed) && parsed));

    private static string ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static AndroidProjectCapability CatalogOnly() =>
        new(
            AndroidSupportKind.CatalogOnly,
            "仅目录信息",
            "目前只有项目目录信息，尚未声明可在 Android 上安装或执行的版本。",
            false);
}
