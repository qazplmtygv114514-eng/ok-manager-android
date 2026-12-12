using ScriptManager.Core.Models;
using ScriptManager.Core.Services;

namespace ScriptManager.Tests;

public sealed class MaaInstanceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ScriptManagerTests_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Mxu_ListsInstanceNamesFromItsConfig_AndSkipsUnsavedDrafts()
    {
        var config = Path.Combine(_root, "config");
        Directory.CreateDirectory(config);
        File.WriteAllText(Path.Combine(config, "mxu-MaaFgo.json"), """
            {
              "version": "1",
              "instances": [
                { "id": "a1", "name": "日常任务", "tasks": [] },
                { "id": "b2", "name": "  刷本 ", "tasks": [] },
                { "id": "c3", "name": "" }
              ],
              "settings": { "autoStartInstanceId": "a1" }
            }
            """);
        File.WriteAllText(Path.Combine(config, "mxu-MaaFgo-unsaved-2026-12-10T10-00-00.json"),
            """{ "instances": [ { "id": "x", "name": "草稿" } ] }""");
        File.WriteAllText(Path.Combine(config, "maa_option.json"), "{}");

        Assert.Equal(new[] { "日常任务", "刷本" }, MaaInstanceService.LoadInstanceNames(_root));
    }

    [Fact]
    public void Mfa_ListsInstanceFilesInSavedOrder_UsingIdWhenNameIsMissing()
    {
        var instances = Path.Combine(_root, "config", "instances");
        Directory.CreateDirectory(instances);
        File.WriteAllText(Path.Combine(instances, "aaa.json"), """{ "InstanceName": "周常" }""");
        File.WriteAllText(Path.Combine(instances, "bbb.json"), """{ "InstanceName": "日常" }""");
        File.WriteAllText(Path.Combine(instances, "ccc.json"), "{ broken");
        File.WriteAllText(Path.Combine(_root, "config", "config.json"), """{ "Instances.Order": ["bbb", "aaa"] }""");

        Assert.Equal(new[] { "日常", "周常", "ccc" }, MaaInstanceService.LoadInstanceNames(_root));
    }

    [Fact]
    public void NoConfigFolder_ListsNothing()
    {
        Assert.Empty(MaaInstanceService.LoadInstanceNames(_root));
        Assert.Empty(MaaInstanceService.LoadInstanceNames(""));
    }

    [Theory]
    [InlineData("--autostart --quit-after-run", true)]
    [InlineData("--AUTOSTART", true)]
    [InlineData("--direct-run", false)]
    [InlineData(null, false)]
    public void SupportsInstances_OnlyForAutostartLaunches(string? queueArguments, bool expected)
    {
        var manifest = new ScriptManifest { Id = "x", QueueArguments = queueArguments };
        Assert.Equal(expected, MaaInstanceService.SupportsInstances(manifest));
    }

    [Fact]
    public void AppendInstanceArgument_QuotesTheName()
    {
        Assert.Equal("--autostart --quit-after-run -i \"日常 任务\"",
            MaaInstanceService.AppendInstanceArgument("--autostart --quit-after-run ", "日常 任务"));
        Assert.Equal("-i \"a\\\"b\"", MaaInstanceService.AppendInstanceArgument(null, "a\"b"));
    }

    [Theory]
    [InlineData("\"autoStartInstanceId\": \"b2\"", null)]       // MXU runs its own auto-run instance
    [InlineData("\"autoStartInstanceId\": \"\"", "日常任务")]       // none chosen: MXU would run nothing (#50)
    [InlineData("\"autoStartInstanceId\": \"gone\"", "日常任务")]   // chosen instance was deleted
    [InlineData("\"theme\": \"dark\"", "日常任务")]
    public void Mxu_ResolveDefaultInstance_FallsBackToTheFirstInstance(string settings, string? expected)
    {
        var config = Path.Combine(_root, "config");
        Directory.CreateDirectory(config);
        File.WriteAllText(Path.Combine(config, "mxu-MaaEnd.json"), $$"""
            {
              "instances": [ { "id": "a1", "name": "日常任务" }, { "id": "b2", "name": "全套日常" } ],
              "settings": { {{settings}} }
            }
            """);

        Assert.Equal(expected, MaaInstanceService.ResolveDefaultInstance(_root));
    }

    [Fact]
    public void ResolveDefaultInstance_WithoutMxuConfig_LeavesItToTheLauncher()
        => Assert.Null(MaaInstanceService.ResolveDefaultInstance(_root));
}
