using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Widget;
using Avalonia.Android;

namespace ScriptManager.Android;

[Activity(
    Label = "OK脚本管家",
    Theme = "@style/MyTheme.NoActionBar",
    MainLauncher = true,
    Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        AndroidStartupDiagnostics.Mark("MainActivity.OnCreate entered");
        try
        {
            base.OnCreate(savedInstanceState);
            AndroidStartupDiagnostics.Mark("MainActivity.OnCreate completed");
        }
        catch (Exception ex)
        {
            AndroidStartupDiagnostics.Failure("MainActivity.OnCreate failed", ex);
            ShowNativeStartupFailure(ex);
        }
    }

    private void ShowNativeStartupFailure(Exception exception)
    {
        try
        {
            var message = "OK 脚本管家启动失败（Android 原生诊断）"
                + System.Environment.NewLine + System.Environment.NewLine
                + exception.GetType().FullName + ": " + exception.Message
                + System.Environment.NewLine + System.Environment.NewLine
                + exception
                + System.Environment.NewLine + System.Environment.NewLine
                + "诊断日志保存在应用私有目录：files/startup-diagnostics.log";

            var text = new TextView(this)
            {
                Text = message,
                TextSize = 13,
                            };
            var density = Resources?.DisplayMetrics?.Density ?? 1f;
            var padding = (int)(18 * density);
            text.SetPadding(padding, padding, padding, padding);

            var scroll = new ScrollView(this);
            scroll.AddView(text);
            SetContentView(scroll);
            AndroidStartupDiagnostics.Mark("Native startup failure screen displayed");
        }
        catch (Exception displayException)
        {
            AndroidStartupDiagnostics.Failure("Unable to display native startup failure screen", displayException);
            try
            {
                global::Android.Util.Log.Error("OKManagerStartup", exception.ToString());
                global::Android.Util.Log.Error("OKManagerStartup", displayException.ToString());
            }
            catch { }
        }
    }
}
