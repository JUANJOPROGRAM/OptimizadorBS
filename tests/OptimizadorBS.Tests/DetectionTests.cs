using Microsoft.Win32;
using OptimizadorBS.Core;

namespace OptimizadorBS.Tests;

public class DetectionTests
{
    [Fact]
    public void Detects_v4_and_v5_and_ignores_other_keys()
    {
        using var world = new World();
        world.AddV5();
        world.AddV4();
        world.Registry.Add(@"SOFTWARE\BlueStacksInstaller", "Version", "1");
        // La misma instalación vista desde la otra rama no se duplica.
        world.Registry.Add(@"SOFTWARE\BlueStacks_nxt", "InstallDir", Path.Combine(world.Root, "v5"), RegistryView.Registry32);

        var found = world.Optimizer.DetectEmulators();

        Assert.Equal(["BlueStacks 5", "BlueStacks 4"], found.Select(f => f.DisplayName));
        var v5 = Assert.Single(found[0].Instances);
        Assert.Equal(("Pie64", "Mi teléfono \"pro\"", 4, 2048, 60, "gl", true),
            (v5.Id, v5.DisplayName, v5.Cpus, v5.RamMb, v5.MaxFps, v5.Renderer, v5.VulkanSupported));
        var v4 = Assert.Single(found[1].Instances);
        Assert.Equal(("Android", 2, 1800, 60, 1280, 720), (v4.Id, v4.Cpus, v4.RamMb, v4.MaxFps, v4.Width, v4.Height));
        Assert.Null(v4.Renderer);
    }

    [Theory]
    [InlineData("BlueStacks_msi5", EmulatorGeneration.V5, "BlueStacks 5 (MSI)")]
    [InlineData("BlueStacks", EmulatorGeneration.V4, "BlueStacks 4")]
    [InlineData("BlueStacks_bgp", EmulatorGeneration.V4, "BlueStacks 4")]
    public void Names(string key, EmulatorGeneration generation, string expected) =>
        Assert.Equal(expected, Detection.DisplayName(key, generation));

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3050", true)]
    [InlineData("AMD Radeon RX 6600", true)]
    [InlineData("Intel(R) Arc(TM) A750 Graphics", true)]
    [InlineData("AMD Radeon(TM) Graphics", false)]
    [InlineData("Intel(R) UHD Graphics 630", false)]
    [InlineData("Intel(R) Iris(R) Xe Graphics", false)]
    public void Dedicated_gpu(string name, bool expected) => Assert.Equal(expected, WindowsHardware.IsDedicatedGpu(name));

    [Theory]
    [InlineData(12, 16000, 144, 2048, 6, 4096, 141)]
    [InlineData(8, 8000, 60, 4096, 4, 3072, 60)]
    [InlineData(4, 4000, 75, 1024, 2, 2048, 60)]
    [InlineData(16, 32000, 100, 8192, 6, 8192, 97)]
    public void Recommendations(int logical, int total, int hz, int currentRam, int cpus, int ram, int fps)
    {
        using var world = new World();
        var hardware = world.Hardware.Info with { LogicalCores = logical, TotalRamMb = total, RefreshHz = hz };
        var instance = new EmulatorInstance("a", "a", 2, currentRam, 60, null, null, null, null, false);
        var profile = world.Optimizer.Recommend(hardware, instance);
        Assert.Equal(new EmulatorProfile(cpus, ram, fps, null, null, null, true), profile);
    }
}

public class ChosenValuesTests
{
    [Theory]
    [InlineData(90, 90)]
    [InlineData(60, 141)]
    [InlineData(null, 141)]
    public void Recommend_keeps_fps_the_user_already_raised(int? current, int expected)
    {
        var hardware = new HardwareInfo("CPU", 6, 12, 3300, 16000, [], true, 144, false, false, false);
        var instance = new EmulatorInstance("Pie64", "Prueba", 4, 4096, current, 1920, 1080, "gl", "software", true);
        Assert.Equal(expected, new World().Optimizer.Recommend(hardware, instance).MaxFps);
    }
}

public class VersionTests
{
    [Fact]
    public void Reports_the_exact_version_of_each_edition()
    {
        using var world = new World();
        world.AddV5();
        world.AddV4();
        Assert.Equal(["5.21.0.1", "4.280.0.1"], world.Optimizer.DetectEmulators().Select(e => e.Version));
    }

    [Fact]
    public void Ignores_versions_before_4()
    {
        using var world = new World();
        world.AddV4();
        world.Registry.Add(@"SOFTWARE\BlueStacks", "Version", "3.7.44.1625", RegistryView.Registry32);
        Assert.Empty(world.Optimizer.DetectEmulators());
    }

    [Theory]
    [InlineData("5.21.615.1015", 5)]
    [InlineData("4.280.0.1022", 4)]
    [InlineData("", null)]
    [InlineData("beta", null)]
    public void Reads_the_major_number(string version, int? expected) => Assert.Equal(expected, Detection.Major(version));

    [Fact]
    public void Name_follows_the_real_number() =>
        Assert.Equal("BlueStacks 6", Detection.DisplayName("BlueStacks_nxt", EmulatorGeneration.V5, 6));

    [Theory]
    [InlineData("Pie64", "Android 9 (64 bits)")]
    [InlineData("Nougat32_1", "Android 7 (32 bits)")]
    [InlineData("Rvc64", "Android 11 (64 bits)")]
    [InlineData("Android", null)]
    public void Android(string id, string? expected) => Assert.Equal(expected, AndroidVersion.Describe(id));
}
