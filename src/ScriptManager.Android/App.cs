using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ScriptManager.Android;

public sealed class App : Avalonia.Application
{
    public override void Initialize()
    {
        AndroidStartupDiagnostics.Mark("App.Initialize entered");
        try
        {
            AvaloniaXamlLoader.Load(this);
            AndroidStartupDiagnostics.Mark("App.Initialize XAML loaded");
        }
        catch (Exception ex)
        {
            AndroidStartupDiagnostics.Failure("App.Initialize XAML failed", ex);
            throw;
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        AndroidStartupDiagnostics.Mark("App.OnFrameworkInitializationCompleted entered");
        try
        {
            if (ApplicationLifetime is IActivityApplicationLifetime activityLifetime)
                activityLifetime.MainViewFactory = () => CreateMainView("Activity lifetime");
            else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
                singleView.MainView = CreateMainView("Single-view lifetime");
            else
                AndroidStartupDiagnostics.Mark($"Unknown application lifetime: {ApplicationLifetime?.GetType().FullName ?? "null"}");

            base.OnFrameworkInitializationCompleted();
            AndroidStartupDiagnostics.Mark("App.OnFrameworkInitializationCompleted completed");
        }
        catch (Exception ex)
        {
            AndroidStartupDiagnostics.Failure("App.OnFrameworkInitializationCompleted failed", ex);
            throw;
        }
    }

    private static Control CreateMainView(string lifetime)
    {
        AndroidStartupDiagnostics.Mark($"MainView creation requested ({lifetime})");
        try
        {
            var view = new MainView();
            AndroidStartupDiagnostics.Mark("MainView constructor completed");
            return view;
        }
        catch (Exception ex)
        {
            AndroidStartupDiagnostics.Failure("MainView constructor failed; showing startup failure page", ex);
            var details = "OK 脚本管家启动界面初始化失败。" + Environment.NewLine
                + Environment.NewLine + ex.GetType().FullName + ": " + ex.Message
                + Environment.NewLine + Environment.NewLine + ex;
            return new UserControl
            {
                Content = new ScrollViewer
                {
                Content = new TextBlock
                {
                    Text = details,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    Margin = new Thickness(20),
                    FontSize = 13
                }
                }
            };
        }
    }
}
