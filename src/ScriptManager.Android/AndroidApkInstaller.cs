using Android.App;
using Android.Content;
using Android.OS;
using Android.Widget;

namespace ScriptManager.Android;

/// <summary>
/// Hands an APK to Android's Package Installer. Android always retains final
/// authority and may show a system confirmation screen; this code never bypasses it.
/// </summary>
public sealed class AndroidApkInstaller
{
    private const global::Android.Content.PM.PackageInstallMode ModeFullInstall = global::Android.Content.PM.PackageInstallMode.FullInstall;
    private const int StatusSuccess = 0;
    private const int StatusPendingUserAction = -1;
    private const int StatusFailure = 1;
    private const string ExtraIntent = "android.intent.extra.INTENT";

    public async Task InstallAsync(string apkPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apkPath) || !File.Exists(apkPath))
            throw new FileNotFoundException("找不到 APK 文件。", apkPath);
        if (!Path.GetExtension(apkPath).Equals(".apk", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("只能将 .apk 文件交给 Android 安装器。");

        cancellationToken.ThrowIfCancellationRequested();
        var context = global::Android.App.Application.Context;
        var packageInstaller = context.PackageManager!.PackageInstaller;
        var fileInfo = new FileInfo(apkPath);
        var parameters = new global::Android.Content.PM.PackageInstaller.SessionParams(ModeFullInstall);
        parameters.SetSize(fileInfo.Length);

        var sessionId = packageInstaller.CreateSession(parameters);
        try
        {
            using var session = packageInstaller.OpenSession(sessionId);
            await using (var input = File.OpenRead(apkPath))
            await using (var output = session.OpenWrite("base.apk", 0, fileInfo.Length))
            {
                await input.CopyToAsync(output, 64 * 1024, cancellationToken).ConfigureAwait(false);
                session.Fsync(output);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var callbackIntent = new Intent(context, typeof(AndroidApkInstallStatusReceiver));
            callbackIntent.SetAction($"{context.PackageName}.APK_INSTALL_STATUS.{sessionId}");
            var pending = PendingIntent.GetBroadcast(
                context,
                sessionId,
                callbackIntent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
            session.Commit(pending!.IntentSender);
        }
        catch
        {
            try { packageInstaller.AbandonSession(sessionId); } catch { }
            throw;
        }
    }

    internal static (int Success, int PendingUserAction, int Failure, string ExtraIntentKey) StatusValues =>
        (StatusSuccess, StatusPendingUserAction, StatusFailure, ExtraIntent);
}

[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class AndroidApkInstallStatusReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
            return;

        var values = AndroidApkInstaller.StatusValues;
        var status = intent.GetIntExtra("android.content.pm.extra.STATUS", values.Failure);
        if (status == values.PendingUserAction)
        {
            var confirmation = OperatingSystem.IsAndroidVersionAtLeast(33)
                ? intent.GetParcelableExtra(values.ExtraIntentKey, Java.Lang.Class.FromType(typeof(Intent))) as Intent
                : intent.GetParcelableExtra(values.ExtraIntentKey) as Intent;
            if (confirmation is not null)
            {
                confirmation.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(confirmation);
            }
            return;
        }

        var message = status == values.Success
            ? "APK 安装完成。"
            : $"APK 安装失败：{intent.GetStringExtra("android.content.pm.extra.STATUS_MESSAGE") ?? "未知错误"}";
        Toast.MakeText(context, message, ToastLength.Long)?.Show();
    }
}
