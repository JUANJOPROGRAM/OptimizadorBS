using Microsoft.Win32;
using OptimizadorBS.Core;

namespace OptimizadorBS.Tests;

public class OptimizerTests
{
    private const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    [Fact]
    public async Task V5_writes_then_restore_leaves_conf_identical()
    {
        using var world = new World();
        var install = world.AddV5(World.Conf("\r\n"));
        var original = File.ReadAllBytes(world.ConfPath);

        var result = await world.Optimize(World.Plan(install, World.Best, power: true, gpu: true));

        Assert.Equal(0, result.Failed);
        var text = File.ReadAllText(world.ConfPath);
        foreach (var expected in new[] { "cpus=\"6\"", "ram=\"4096\"", "max_fps=\"141\"", "enable_high_fps=\"1\"",
                     "graphics_renderer=\"vlcn\"", "astc_decoding_mode=\"hardware\"" })
            Assert.Contains("Pie64." + expected, text);
        Assert.Contains("Núcleos 4 → 6", world.Progress.Final("instance:Pie64").Detail);
        Assert.NotEqual(FakePowerCfg.Balanced, world.Power.Active);
        Assert.True(world.Optimizer.HasRestorePoint);
        Assert.Single(Directory.GetFiles(Path.Combine(world.DataDir, "backups")));

        var restored = await world.Restore();

        Assert.Equal(0, restored.Failed);
        Assert.Equal(original, File.ReadAllBytes(world.ConfPath));
        Assert.Equal(FakePowerCfg.Balanced, world.Power.Active);
        Assert.Null(world.Registry.GetValue(RegistryHive.CurrentUser, RegistryView.Registry64, GpuKey, install.PlayerPath));
        Assert.False(world.Optimizer.HasRestorePoint);
    }

    [Fact]
    public async Task Second_optimization_keeps_the_first_originals()
    {
        using var world = new World();
        var install = world.AddV5();
        var original = File.ReadAllBytes(world.ConfPath);
        world.Registry.Add(GpuKey, install.PlayerPath, "Otro=1;GpuPreference=1;", hive: RegistryHive.CurrentUser);

        await world.Optimize(World.Plan(install, new(2, 3072, null, null, null, null, false), gpu: true));
        await world.Optimize(World.Plan(install, World.Best, gpu: true));
        Assert.Equal("Otro=1;GpuPreference=2;",
            world.Registry.GetValue(RegistryHive.CurrentUser, RegistryView.Registry64, GpuKey, install.PlayerPath));
        await world.Restore();

        Assert.Equal(original, File.ReadAllBytes(world.ConfPath));
        Assert.Equal("Otro=1;GpuPreference=1;",
            world.Registry.GetValue(RegistryHive.CurrentUser, RegistryView.Registry64, GpuKey, install.PlayerPath));
    }

    [Fact]
    public async Task Open_emulator_is_neither_written_nor_killed()
    {
        using var world = new World();
        var install = world.AddV5();
        var original = File.ReadAllBytes(world.ConfPath);
        world.Processes.Add("HD-Player", install.PlayerPath);

        await world.Optimize(World.Plan(install, World.Best, close: true));

        Assert.Equal(StepState.Failed, world.Progress.Final("close-emulator").State);
        Assert.Contains("Ciérralo tú", world.Progress.Final("close-emulator").Detail);
        Assert.Equal(StepState.Failed, world.Progress.Final("instance:Pie64").State);
        Assert.NotEmpty(world.Processes.Closed);
        Assert.Empty(world.Processes.Killed);
        Assert.Equal(original, File.ReadAllBytes(world.ConfPath));
        Assert.False(world.Optimizer.HasRestorePoint);
    }

    [Fact]
    public async Task Emulator_that_closes_politely_is_written_and_other_installs_are_ignored()
    {
        using var world = new World();
        var install = world.AddV5();
        world.Processes.Add("HD-Player", install.PlayerPath);
        world.Processes.Add("HD-Player", @"C:\otra\HD-Player.exe");
        world.Processes.ObeysClose.Add("HD-Player");
        // CloseMainWindow solo se envía al de esta instalación.
        var result = await world.Optimize(World.Plan(install, World.Best, close: true));

        Assert.Equal(0, result.Failed);
        Assert.Single(world.Processes.Closed);
        Assert.Single(world.Processes.Running);
    }

    [Fact]
    public async Task Missing_keys_are_not_added_and_vulkan_is_omitted_when_unsupported()
    {
        using var world = new World();
        var conf = "bst.instance.A.cpus=\"2\"\nbst.instance.A.vulkan_supported=\"0\"\nbst.instance.A.graphics_renderer=\"gl\"\n";
        var install = world.AddV5(conf);

        await world.Optimize(World.Plan(install, World.Best));

        Assert.Equal(conf.Replace("cpus=\"2\"", "cpus=\"6\""), File.ReadAllText(world.ConfPath));
        Assert.Contains("Vulkan", world.Progress.Final("instance:A").Detail);
    }

    [Fact]
    public async Task V4_and_services_share_one_elevation_and_restore()
    {
        using var world = new World();
        var install = world.AddV4();
        world.Services.Add("SysMain");
        world.Services.Add("WSearch", running: false);

        var result = await world.Optimize(World.Plan(install, World.Best, services: ["SysMain", "WSearch"]));

        Assert.Equal((2, 1, 0), (result.Done, result.Skipped, result.Failed));
        Assert.Equal(1, world.Elevator.Calls);
        Assert.Equal((4096, 6, 141), (world.V4("", "Memory"), world.V4(@"\Config", "VCPUs"), world.V4("", "FPS")));

        await world.Restore();

        Assert.Equal((1800, 2, 60), (world.V4("", "Memory"), world.V4(@"\Config", "VCPUs"), world.V4("", "FPS")));
        Assert.Equal(["SysMain"], world.Services.Started);
        Assert.False(world.Optimizer.HasRestorePoint);
    }

    [Fact]
    public async Task Cancelled_uac_skips_admin_steps_only()
    {
        using var world = new World();
        var install = world.AddV4();
        world.Services.Add("SysMain");
        world.Elevator.Deny = true;

        var result = await world.Optimize(World.Plan(install, World.Best, power: true, services: ["SysMain"]));

        Assert.Equal((1, 2, 0), (result.Done, result.Skipped, result.Failed));
        Assert.Equal("No diste permiso de administrador.", world.Progress.Final("service:SysMain").Detail);
        Assert.Equal("No diste permiso de administrador.", world.Progress.Final("instance:Android").Detail);
        Assert.Equal(1800, world.V4("", "Memory"));
        await world.Restore();
        Assert.Equal(1, world.Elevator.Calls);
        Assert.False(world.Optimizer.HasRestorePoint);
    }

    [Fact]
    public async Task A_failed_step_does_not_stop_the_rest_and_keeps_its_backup()
    {
        using var world = new World();
        var install = world.AddV5();
        world.Power.Broken = true;
        world.Services.Add("SysMain");
        world.Services.Add("DiagTrack");
        world.Services.Add("WSearch", dependents: true);
        world.Services.Add("Audiosrv");
        world.Services.FailsToStop = "SysMain";

        var result = await world.Optimize(World.Plan(install, World.Best, power: true,
            services: ["SysMain", "DiagTrack", "WSearch", "Audiosrv"]));

        Assert.Equal((2, 1, 3), (result.Done, result.Skipped, result.Failed));
        Assert.Equal(["DiagTrack"], world.Services.Stopped);
        foreach (var report in world.Progress.Reports.GroupBy(r => r.Id))
            Assert.Equal(StepState.Running, report.First().State);

        File.Delete(world.ConfPath);
        var restored = await world.Restore();

        Assert.Equal(1, restored.Failed);
        Assert.True(world.Optimizer.HasRestorePoint);
        Assert.Equal(["DiagTrack"], world.Services.Started);
    }

    [Fact]
    public async Task Apps_are_closed_politely_then_killed_and_steam_is_never_killed()
    {
        using var world = new World();
        world.Processes.Add("OneDrive");
        world.Processes.Add("steam");
        world.Processes.Add("steamwebhelper");
        world.Processes.Add("Discord");
        world.Processes.Add("Telegram", currentSession: false);

        Assert.Equal(["steam", "onedrive"], world.Optimizer.FindApps().Select(a => a.Id));
        var result = await world.Optimize(World.Plan(null, apps: ["steam", "onedrive"]));

        Assert.Equal(2, result.Done);
        Assert.Single(world.Processes.Killed);
        Assert.Equal(["-shutdown"], world.Processes.Started.Single().Args);
        Assert.Equal(["Discord", "Telegram"], world.Processes.Running.Select(p => p.Name));
    }

    [Fact]
    public async Task Power_is_skipped_on_battery_and_found_by_name()
    {
        using var world = new World();
        world.Hardware.Info = world.Hardware.Info with { OnBattery = true };
        Assert.Equal(1, (await world.Optimize(World.Plan(null, power: true))).Skipped);

        world.Hardware.Info = world.Hardware.Info with { OnBattery = false };
        world.Power.Plans["aaaaaaaa-0000-0000-0000-000000000001"] = "High performance";
        await world.Optimize(World.Plan(null, power: true));
        Assert.Equal("aaaaaaaa-0000-0000-0000-000000000001", world.Power.Active);
    }

    [Fact]
    public void Launch_passes_the_instance()
    {
        using var world = new World();
        world.Optimizer.LaunchEmulator(world.AddV5(), "Pie64");
        world.Optimizer.LaunchEmulator(world.AddV4(), "Android");
        Assert.Equal(["--instance", "Pie64"], world.Processes.Started[0].Args);
        Assert.Equal(["-vmname", "Android"], world.Processes.Started[1].Args);
    }
}
