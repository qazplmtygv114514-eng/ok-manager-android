using ScriptManager.Core.Models;
using ScriptManager.Core.Services;

namespace ScriptManager.Tests;

public sealed class CatalogProjectSupportTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly AppPaths _paths;
    private readonly string _repoRoot;

    public CatalogProjectSupportTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "ScriptManagerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
        _paths = new AppPaths(_tempRoot);
        _paths.EnsureDirectoriesExist();
        _repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    }

    private IReadOnlyList<ScriptManifest> LoadCatalog()
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(_repoRoot, "scripts"), "*.json"))
            File.Copy(file, Path.Combine(_paths.ScriptsDirectory, Path.GetFileName(file)), overwrite: true);

        var result = new ManifestService(_paths).LoadAll();
        Assert.Empty(result.Errors);
        return result.Manifests;
    }

    [Fact]
    public void MaaEndAndWhimbox_SupportChildSessionByDefault()
    {
        var catalog = LoadCatalog();

        var maaend = catalog.Single(m => m.Id == "maaend");
        Assert.True(maaend.SupportsChildSession);
        Assert.Equal(ExecutionSessionMode.ChildSession, maaend.DefaultSessionMode);
        Assert.Equal("Endfield.exe", maaend.GameWindow?.Process);
        Assert.Equal("--autostart --quit-after-run", ManifestService.CreateQueueRunManifest(maaend).Arguments);

        var whimbox = catalog.Single(m => m.Id == "whimbox");
        Assert.True(whimbox.SupportsChildSession);
        Assert.Equal(ExecutionSessionMode.ChildSession, whimbox.DefaultSessionMode);
        Assert.Equal("X6Game-Win64-Shipping.exe", whimbox.GameWindow?.Process);
    }

    [Fact]
    public void MaaPunish_DownloadsWinX64Archive_AndSupportsDirectRunAndChildSession()
    {
        var maaPunish = LoadCatalog().Single(m => m.Id == "maa-punish");

        var sources = maaPunish.GetDownloadSources();
        Assert.Equal(new[] { DownloadSourceType.MirrorChyan, DownloadSourceType.GitHubRelease }, sources.Select(s => s.Type));
        Assert.Equal("MAA_Punish", sources[0].ResourceId);
        Assert.Equal("win", sources[0].Os);
        Assert.Equal("x86_64", sources[0].Arch);
        Assert.Equal("overflow65537/MAA_Punish", sources[1].Repo);

        var assets = new List<GitHubReleaseService.GitHubAssetDto>
        {
            new() { Name = "MPA-android-v3.13.7.apk" },
            new() { Name = "MPA-linux-x86_64-v3.13.7.tar.gz" },
            new() { Name = "MPA-macos-aarch64-v3.13.7.tar.gz" },
            new() { Name = "MPA-win-aarch64-v3.13.7.zip" },
            new() { Name = "MPA-win-x86_64-v3.13.7.zip" }
        };
        Assert.Equal("MPA-win-x86_64-v3.13.7.zip", GitHubReleaseService.SelectBestAsset(assets, sources[1].AssetPattern)!.Name);

        Assert.Equal("MFW.exe", maaPunish.Executable);
        var queued = ManifestService.CreateQueueRunManifest(maaPunish);
        Assert.Equal("MFW.exe", queued.Executable);
        Assert.Equal("--direct-run", queued.Arguments);
        Assert.Equal("PGR.exe", maaPunish.GameWindow?.Process);
        Assert.True(maaPunish.RequiresAdmin);
        Assert.True(maaPunish.SupportsChildSession);
        Assert.Equal(ExecutionSessionMode.MainDesktop, maaPunish.DefaultSessionMode);
        Assert.True(File.Exists(Path.Combine(_repoRoot, "scripts", maaPunish.Icon!)));
    }

    [Fact]
    public void MaaPetit_DownloadsWinX64Archive_AndSupportsAutoStartAndChildSession()
    {
        var maaPetit = LoadCatalog().Single(m => m.Id == "maapetit");

        var sources = maaPetit.GetDownloadSources();
        Assert.Equal(new[] { DownloadSourceType.MirrorChyan, DownloadSourceType.GitHubRelease }, sources.Select(s => s.Type));
        Assert.Equal("MaaPetit", sources[0].ResourceId);
        Assert.Equal("win", sources[0].Os);
        Assert.Equal("x86_64", sources[0].Arch);
        Assert.Equal("architect9331/MaaPetit", sources[1].Repo);
        Assert.True(sources[1].IncludePrereleases);

        var assets = new List<GitHubReleaseService.GitHubAssetDto>
        {
            new() { Name = "MaaPetit-v0.2.3-from-v0.2.2.patch.zip" },
            new() { Name = "MaaPetit-v0.2.3-source.zip" },
            new() { Name = "MaaPetit-v0.2.3-win-x86_64-setup.exe" },
            new() { Name = "MaaPetit-v0.2.3-win-x86_64.zip" }
        };
        Assert.Equal("MaaPetit-v0.2.3-win-x86_64.zip", GitHubReleaseService.SelectBestAsset(assets, sources[1].AssetPattern)!.Name);

        Assert.Equal("MaaPetit.exe", maaPetit.Executable);
        var queued = ManifestService.CreateQueueRunManifest(maaPetit);
        Assert.Equal("MaaPetit.exe", queued.Executable);
        Assert.Equal("--autostart --quit-after-run", queued.Arguments);
        Assert.Equal("PetitPlanet.exe", maaPetit.GameWindow?.Process);
        Assert.True(maaPetit.RequiresAdmin);
        Assert.True(maaPetit.SupportsChildSession);
        Assert.Equal(ExecutionSessionMode.ChildSession, maaPetit.DefaultSessionMode);
        Assert.True(File.Exists(Path.Combine(_repoRoot, "scripts", maaPetit.Icon!)));
    }

    [Fact]
    public void MxuProjects_CanRunASavedInstance()
    {
        var catalog = LoadCatalog();
        foreach (var id in new[] { "maafgo", "maaend", "m9a", "maapetit" })
            Assert.True(MaaInstanceService.SupportsInstances(catalog.Single(m => m.Id == id)), id);
    }

    [Fact]
    public void MaaFgo_DownloadsWinX64MxuArchive_AndAutoStartsOnMainDesktop()
    {
        var maaFgo = LoadCatalog().Single(m => m.Id == "maafgo");

        var sources = maaFgo.GetDownloadSources();
        Assert.Equal(new[] { DownloadSourceType.MirrorChyan, DownloadSourceType.GitHubRelease }, sources.Select(s => s.Type));
        Assert.Equal("MaaFgo", sources[0].ResourceId);
        Assert.Equal("win", sources[0].Os);
        Assert.Equal("x86_64", sources[0].Arch);
        Assert.Equal("xlxyvergil/MaaFgo", sources[1].Repo);

        var assets = new List<GitHubReleaseService.GitHubAssetDto>
        {
            new() { Name = "MaaFGO-android-arm64-v8a-v2.0.47.apk" },
            new() { Name = "MaaFGO-android-x86_64-v2.0.47.apk" },
            new() { Name = "MaaFGO-SupportCE-DLC-v2.0.47.zip" },
            new() { Name = "MaaFgo-win-x86_64-v2.0.47-MXU.zip" }
        };
        Assert.Equal("MaaFgo-win-x86_64-v2.0.47-MXU.zip", GitHubReleaseService.SelectBestAsset(assets, sources[1].AssetPattern)!.Name);

        Assert.Equal("MaaFgo.exe", maaFgo.Executable);
        var queued = ManifestService.CreateQueueRunManifest(maaFgo);
        Assert.Equal("--autostart --quit-after-run", queued.Arguments);
        Assert.False(maaFgo.SupportsChildSession);
        Assert.Equal(ExecutionSessionMode.MainDesktop, maaFgo.DefaultSessionMode);
        Assert.True(File.Exists(Path.Combine(_repoRoot, "scripts", maaFgo.Icon!)));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }
}
