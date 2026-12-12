using System.Text.Json;
using ScriptManager.Core.Services;

namespace ScriptManager.Tests;

/// <summary>
/// The whole chain on real packages, which CI does not build: it runs only when pointed at two output
/// folders of tools\build-release.ps1, an older one and a newer one. It reads the changed files out of
/// the newer release's full package the way an update does, applies them over a copy of the older
/// install, and checks every file of the new version against its hash.
/// <code>
/// ./tools/build-release.ps1 -Version 0.1.0 -SkipSetup -SkipTests -OutputDir dist1
/// ./tools/build-release.ps1 -Version 0.1.1 -SkipSetup -SkipTests -OutputDir dist2
/// $env:OKM_DIST1='dist1'; $env:OKM_DIST2='dist2'; dotnet test --filter RealPackageCheck
/// </code>
/// </summary>
public class RealPackageCheck
{
    [Fact]
    public async Task Read_the_real_package_and_apply_what_changed()
    {
        var dist1 = Environment.GetEnvironmentVariable("OKM_DIST1");
        var dist2 = Environment.GetEnvironmentVariable("OKM_DIST2");
        if (dist1 is null || dist2 is null) return; // not pointed at two builds

        var installed = Path.Combine(Path.GetTempPath(), "okm-real-" + Guid.NewGuid().ToString("N")[..8]);
        CopyTree(Path.Combine(dist1!, "publish"), installed);

        var package = Directory.GetFiles(dist2!, "*-full.zip").Single();
        var payload = installed + "-payload";

        var result = await RangeUpdate.PrepareAsync(new LocalRemoteFile(package), installed, payload);

        // The point of the exercise: a small part of a large package.
        var packageSize = new FileInfo(package).Length;
        Assert.True(result.ChangedFiles > 0 && result.ChangedFiles < result.TotalFiles,
            $"{result.ChangedFiles} of {result.TotalFiles} files changed");
        Assert.True(result.FetchedBytes < packageSize / 10,
            $"fetched {result.FetchedBytes} of {packageSize} bytes");

        Assert.Empty(AppUpdateService.FindMissingFiles(payload, installed));
        AppUpdateService.ApplyUpdate(payload, installed);

        var expected = JsonSerializer.Deserialize<AppFileManifest>(
            File.ReadAllText(Directory.GetFiles(dist2!, "*-files.json").Single()))!;
        foreach (var entry in expected.Files)
        {
            var path = Path.Combine(installed, entry.Path);
            Assert.True(File.Exists(path), entry.Path);
            Assert.Equal(entry.Sha256, AppUpdateService.ComputeSha256(path));
        }

        Directory.Delete(installed, recursive: true);
        Directory.Delete(payload, recursive: true);
    }

    private static void CopyTree(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
