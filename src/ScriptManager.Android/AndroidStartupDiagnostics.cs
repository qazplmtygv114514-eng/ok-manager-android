using System.Text;

namespace ScriptManager.Android;

/// <summary>
/// Best-effort startup crash breadcrumbs for devices where the UI never becomes visible.
/// Writes to Android logcat and the app-private files directory.
/// </summary>
internal static class AndroidStartupDiagnostics
{
    private const string Tag = "OKManagerStartup";
    private static readonly object Gate = new();
    private static string? _logPath;
    private static bool _initialized;

    public static void Initialize()
    {
        if (_initialized)
            return;

        _initialized = true;
        try
        {
            var context = global::Android.App.Application.Context;
            var directory = context.FilesDir?.AbsolutePath;
            if (!string.IsNullOrWhiteSpace(directory))
                _logPath = Path.Combine(directory, "startup-diagnostics.log");
        }
        catch
        {
            // Logcat remains available even if private storage cannot be resolved.
        }

        // .NET for Android raises this event when a managed exception is about
        // to be translated into a Java throwable. Log it without marking it handled,
        // so Android keeps its normal crash semantics and the original stack is preserved.
        global::Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, args) =>
            Write("AndroidEnvironment.UnhandledExceptionRaiser", args.Exception);

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Write("AppDomain.UnhandledException", args.ExceptionObject as Exception,
                $"IsTerminating={args.IsTerminating}");

        // Record unobserved task exceptions without suppressing the runtime's
        // normal escalation policy. The event is diagnostic only.
        TaskScheduler.UnobservedTaskException += (_, args) =>
            Write("TaskScheduler.UnobservedTaskException", args.Exception);

        Write("Diagnostics initialized");
    }

    public static void Mark(string stage) => Write(stage);

    public static void Failure(string stage, Exception exception) =>
        Write(stage, exception);

    private static void Write(string stage, Exception? exception = null, string? detail = null)
    {
        var message = new StringBuilder()
            .Append(DateTimeOffset.Now.ToString("O"))
            .Append(" | ")
            .Append(stage);

        if (!string.IsNullOrWhiteSpace(detail))
            message.Append(" | ").Append(detail);

        if (exception is not null)
            message.AppendLine().Append(exception);

        var text = message.ToString();
        try { global::Android.Util.Log.Error(Tag, text); } catch { }

        if (string.IsNullOrWhiteSpace(_logPath))
            return;

        try
        {
            lock (Gate)
                File.AppendAllText(_logPath, text + Environment.NewLine,
                    Encoding.UTF8);
        }
        catch
        {
            // Diagnostics must never prevent application startup.
        }
    }
}
