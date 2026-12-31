using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Views.Accessibility;
using System.Runtime.Versioning;

namespace ScriptManager.Android;

[Service(
    Name = "com.okoldking.okmanager.OkManagerAccessibilityService",
    Label = "OK脚本管家自动化服务",
    Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE",
    Exported = true)]
[IntentFilter(new[] { "android.accessibilityservice.AccessibilityService" })]
[MetaData("android.accessibilityservice", Resource = "@xml/ok_accessibility_service")]
public sealed class OkManagerAccessibilityService : AccessibilityService
{
    public static OkManagerAccessibilityService? Current { get; private set; }
    public static event Action<bool>? ConnectionChanged;

    public event Action<AccessibilityEvent>? AccessibilityEventReceived;

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        Current = this;
        ConnectionChanged?.Invoke(true);
    }

    public override void OnAccessibilityEvent(AccessibilityEvent? e)
    {
        if (e is not null)
            AccessibilityEventReceived?.Invoke(e);
    }

    public override void OnInterrupt()
    {
    }

    public override void OnDestroy()
    {
        if (ReferenceEquals(Current, this))
        {
            Current = null;
            ConnectionChanged?.Invoke(false);
        }
        base.OnDestroy();
    }

    public bool Tap(float x, float y, long durationMs = 80)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(24))
            return false;
        if (durationMs < 1 || durationMs > 1000)
            throw new ArgumentOutOfRangeException(nameof(durationMs));

        var path = new global::Android.Graphics.Path();
        path.MoveTo(x, y);
        return DispatchPath(path, durationMs);
    }

    public bool Swipe(float startX, float startY, float endX, float endY, long durationMs = 350)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(24))
            return false;
        if (durationMs < 50 || durationMs > 10000)
            throw new ArgumentOutOfRangeException(nameof(durationMs));

        var path = new global::Android.Graphics.Path();
        path.MoveTo(startX, startY);
        path.LineTo(endX, endY);
        return DispatchPath(path, durationMs);
    }

    [SupportedOSPlatform("android24.0")]
    private bool DispatchPath(global::Android.Graphics.Path path, long durationMs)
    {
        var builder = new GestureDescription.Builder();
        builder.AddStroke(new GestureDescription.StrokeDescription(path, 0, durationMs));
        var gesture = builder.Build();
        return gesture is not null && DispatchGesture(gesture, null, null);
    }

    public bool Back() => PerformGlobalAction(GlobalAction.Back);
}
