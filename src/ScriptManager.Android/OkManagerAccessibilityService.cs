using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Views.Accessibility;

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
        var gesture = new GestureDescription.Builder()
            .AddStroke(new GestureDescription.StrokeDescription(path, 0, durationMs))
            .Build();
        return DispatchGesture(gesture, null, null);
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
        var gesture = new GestureDescription.Builder()
            .AddStroke(new GestureDescription.StrokeDescription(path, 0, durationMs))
            .Build();
        return DispatchGesture(gesture, null, null);
    }

    public bool Back() => PerformGlobalAction((int)GlobalAction.Back);
}
