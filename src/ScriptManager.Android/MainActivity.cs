using Android.App;
using Android.Content.PM;
using Android.OS;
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
            throw;
        }
    }
}
