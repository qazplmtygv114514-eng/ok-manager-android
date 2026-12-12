using ScriptManager.Core.Localization;
using ScriptManager.Core.Models;
using ScriptManager.Core.Services;

namespace ScriptManager.App.Services;

/// <summary>
/// Reads state.json and scripts/*.json on worker threads while Avalonia sets up the platform
/// (about half a second of the UI thread's time), so the main window can show the project list in its
/// first frame instead of waiting for the files after it opens. Project icons are decoded as soon as
/// the platform is ready, because Avalonia bitmaps need its render interface.
/// </summary>
internal static class StartupPreload
{
    private static readonly TaskCompletionSource PlatformReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Task<AppState>? _state;
    private static Task<ManifestLoadResult>? _manifests;

    public static void Start()
    {
        var paths = new AppPaths();
        _state = Task.Run(() =>
        {
            var state = new StateStoreService(paths).Load();
            _ = Loc.Get("Common_Ready"); // builds the translation tables off the UI thread
            return state;
        });
        _manifests = Task.Run(async () =>
        {
            var result = new ManifestService(paths).LoadAll();
            await PlatformReady.Task.ConfigureAwait(false);
            foreach (var manifest in result.Manifests)
                ProjectIcons.Load(manifest.IconPath);
            return result;
        });
    }

    /// <summary>Called once Avalonia's platform services exist, so icons can be decoded.</summary>
    public static void OnPlatformReady() => PlatformReady.TrySetResult();

    /// <summary>The preloaded state, or a fresh load when nothing was preloaded. Hands it out once.</summary>
    public static AppState TakeState(StateStoreService store)
    {
        var task = Interlocked.Exchange(ref _state, null);
        return task is null ? store.Load() : task.GetAwaiter().GetResult();
    }

    /// <summary>The preloaded manifests with their icons decoded, or null when nothing was preloaded. Hands it out once.</summary>
    public static Task<ManifestLoadResult>? TakeManifests() => Interlocked.Exchange(ref _manifests, null);
}
