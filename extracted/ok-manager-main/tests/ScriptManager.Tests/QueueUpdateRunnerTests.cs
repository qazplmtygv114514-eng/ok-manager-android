using ScriptManager.Core.Models;
using ScriptManager.Core.Services.RunAdapters;

namespace ScriptManager.Tests;

public sealed class QueueUpdateRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "okm-queue-update-" + Guid.NewGuid().ToString("N"));

    public QueueUpdateRunnerTests() => Directory.CreateDirectory(Path.Combine(_root, "config"));

    private static QueueUpdateStep Step() => new()
    {
        Executable = "toolkit/python.exe",
        Arguments = "-u deploy/installer.py",
        EnabledSetting = "config/deploy.yaml:AutoUpdate"
    };

    [Theory]
    [InlineData("Deploy:\n  Git:\n    AutoUpdate: false\n", false)]
    [InlineData("Deploy:\n  Git:\n    AutoUpdate: true\n", true)]
    [InlineData("Deploy:\n  Git:\n    Branch: master\n", true)]
    public void IsEnabled_FollowsTheProjectsAutoUpdateSetting(string yaml, bool expected)
    {
        File.WriteAllText(Path.Combine(_root, "config", "deploy.yaml"), yaml);
        Assert.Equal(expected, QueueUpdateRunner.IsEnabled(Step(), _root));
    }

    [Fact]
    public void IsEnabled_WithoutConfigFile_Updates()
        => Assert.True(QueueUpdateRunner.IsEnabled(Step(), _root));

    [Fact]
    public void NkasManifest_RunsItsInstallerBeforeTheQueue()
    {
        var manifest = System.Text.Json.JsonSerializer.Deserialize<ScriptManifest>(
            File.ReadAllText(Path.Combine(FindRepoRoot(), "scripts", "nkas.json")),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal("-u deploy/installer.py", manifest.QueueUpdate?.Arguments);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ScriptManager.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }
}
