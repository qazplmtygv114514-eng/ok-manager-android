using ScriptManager.Core.Services;
using Xunit;

namespace ScriptManager.Tests;

public sealed class GameGpuPreferenceTests
{
    [Theory]
    [InlineData(null, "auto", "GpuPreference=0;")]
    [InlineData("GpuPreference=2;", "auto", "GpuPreference=0;")]
    [InlineData("GpuPreference=2;SwapEffectUpgradeEnable=1;AutoHDREnable=2097;", "auto", "GpuPreference=0;SwapEffectUpgradeEnable=1;AutoHDREnable=2097;")]
    [InlineData("SwapEffectUpgradeEnable=1;", "high", "GpuPreference=2;SwapEffectUpgradeEnable=1;")]
    [InlineData("GpuPreference=0;", "power", "GpuPreference=1;")]
    [InlineData("GpuPreference=2;VRROptimizeEnable=0;", "adapter:10DE&2782&51321462", "SpecificAdapter=10DE&2782&51321462;GpuPreference=1073741824;VRROptimizeEnable=0;")]
    [InlineData("SpecificAdapter=10DE&2782&51321462;GpuPreference=1073741824;", "high", "GpuPreference=2;")]
    public void ApplyMode_ReplacesOnlyTheGpuChoice(string? existing, string mode, string expected)
    {
        Assert.Equal(expected, GameGpuPreferenceService.ApplyMode(existing, mode));
    }
}
