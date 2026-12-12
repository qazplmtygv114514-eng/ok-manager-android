using ScriptManager.Core.Models;
using ScriptManager.Win32;

namespace ScriptManager.Tests;

public sealed class QueueTimeoutTests
{
    [Fact]
    public void Defaults_ToOneHour_AndPresetsIncludeDefaultAndNoLimit()
    {
        Assert.Equal(60, QueueTimeout.DefaultMinutes);
        Assert.Contains(QueueTimeout.DefaultMinutes, QueueTimeout.Presets);
        Assert.Contains(QueueTimeout.NoLimit, QueueTimeout.Presets);
    }

    [Theory]
    [InlineData(null, 60)]
    [InlineData(0, 0)]
    [InlineData(15, 15)]
    [InlineData(30, 30)]
    [InlineData(45, 45)]
    [InlineData(60, 60)]
    [InlineData(90, 90)]
    [InlineData(120, 120)]
    [InlineData(180, 180)]
    [InlineData(240, 240)]
    [InlineData(360, 360)]
    [InlineData(720, 720)]
    [InlineData(-5, 60)]
    [InlineData(25, 60)]
    [InlineData(9999, 60)]
    public void Resolve_ReturnsPresetOrDefaultsToOneHour(int? stored, int expected)
    {
        Assert.Equal(expected, QueueTimeout.Resolve(stored));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    [InlineData(15, 15)]
    [InlineData(60, 60)]
    [InlineData(360, 360)]
    [InlineData(720, 720)]
    public void ToActiveMinutes_MapsNoLimitToNull(int preset, int? expected)
    {
        Assert.Equal(expected, QueueTimeout.ToActiveMinutes(preset));
    }

    [Fact]
    public void ShouldKeepDirectLaunch_ElevatedDirectLaunchIsAlwaysEnough()
    {
        Assert.True(ChildSessionProcessLauncher.ShouldKeepDirectLaunch(directSuccess: true, directElevated: true, callerIsAdministrator: true));
        Assert.True(ChildSessionProcessLauncher.ShouldKeepDirectLaunch(directSuccess: true, directElevated: true, callerIsAdministrator: false));
    }

    [Fact]
    public void ShouldKeepDirectLaunch_UnelevatedDirectLaunchOnlyWithoutAdminCaller()
    {
        // Admin caller must escalate: scripts whose exe requires Administrator would fail with 740.
        Assert.False(ChildSessionProcessLauncher.ShouldKeepDirectLaunch(directSuccess: true, directElevated: false, callerIsAdministrator: true));
        // Without admin there is no escalation channel, so the unelevated agent is the best we have.
        Assert.True(ChildSessionProcessLauncher.ShouldKeepDirectLaunch(directSuccess: true, directElevated: false, callerIsAdministrator: false));
    }

    [Fact]
    public void ShouldKeepDirectLaunch_FailedDirectLaunchNeverKept()
    {
        Assert.False(ChildSessionProcessLauncher.ShouldKeepDirectLaunch(directSuccess: false, directElevated: false, callerIsAdministrator: true));
        Assert.False(ChildSessionProcessLauncher.ShouldKeepDirectLaunch(directSuccess: false, directElevated: true, callerIsAdministrator: true));
    }
}
