using Android.App;
using Android.Runtime;
using Avalonia.Android;

namespace ScriptManager.Android;

[Application]
public class AndroidApp : AvaloniaAndroidApplication<App>
{
    protected AndroidApp(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
        AndroidStartupDiagnostics.Mark("Android Application constructor entered");
    }

    public override void OnCreate()
    {
        AndroidStartupDiagnostics.Initialize();
        AndroidStartupDiagnostics.Mark("Android Application.OnCreate before Avalonia");
        try
        {
            base.OnCreate();
            AndroidStartupDiagnostics.Mark("Android Application.OnCreate completed");
        }
        catch (Exception ex)
        {
            AndroidStartupDiagnostics.Failure("Android Application.OnCreate failed", ex);
            throw;
        }
    }
}
