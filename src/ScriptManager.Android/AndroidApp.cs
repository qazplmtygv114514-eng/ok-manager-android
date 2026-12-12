using Android.App;
using Android.Runtime;
using Avalonia.Android;

namespace ScriptManager.Android;

[Application]
public sealed class AndroidApp : AvaloniaAndroidApplication<App>
{
    protected AndroidApp(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }
}
