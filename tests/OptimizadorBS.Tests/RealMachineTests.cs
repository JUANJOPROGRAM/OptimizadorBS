using OptimizadorBS.Core;

namespace OptimizadorBS.Tests;

/// <summary>Solo lee el equipo real; no cambia nada.</summary>
[Trait("Category", "Real")]
public class RealMachineTests
{
    [Fact]
    public async Task Reads_this_computer_without_failing()
    {
        var optimizer = new Optimizer();
        foreach (var install in optimizer.DetectEmulators())
            Assert.True(File.Exists(install.PlayerPath));
        var hardware = optimizer.ReadHardware();
        Assert.True(hardware.LogicalCores > 0 && hardware.TotalRamMb > 0 && hardware.RefreshHz > 1);
        Assert.True(await optimizer.MeasureCpuMhzAsync() >= 0);
        Assert.NotNull(optimizer.FindApps());
        Assert.NotNull(optimizer.FindServices());
    }
}
