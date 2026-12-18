using Avalonia;

namespace ScriptManager.Android;

internal sealed class Program
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseAndroid()
        .WithInterFont()
        .LogToTrace();
}
