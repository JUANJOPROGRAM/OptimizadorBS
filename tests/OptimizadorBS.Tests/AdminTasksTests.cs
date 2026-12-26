using Microsoft.Win32;
using OptimizadorBS.Core;

namespace OptimizadorBS.Tests;

public class AdminTasksTests
{
    private const string Path64 = @"SOFTWARE\WOW6432Node\BlueStacks\Guests\Android";

    [Theory]
    [InlineData(0, "Audiosrv", null, 0)]
    [InlineData(1, "WinDefend", null, 0)]
    [InlineData(2, @"SOFTWARE\Otra\Guests\Android", "Memory", 2048)]
    [InlineData(2, @"SOFTWARE\BlueStacks\Guests\..\..\Otra", "Memory", 2048)]
    [InlineData(2, @"SOFTWARE\BlueStacksX\..\Guests\Android", "Memory", 2048)]
    [InlineData(2, Path64, "Memory", 999999)]
    [InlineData(2, Path64, "BootParameters", 2048)]
    [InlineData(2, Path64, "VCPUs", 2)]
    public void Rejects_anything_outside_the_allow_list(int kindValue, string target, string? name, int value)
    {
        var kind = (AdminKind)kindValue;
        var registry = new FakeRegistry();
        registry.Add(Path64, "Memory", 1800);
        registry.Add(Path64, "BootParameters", 1);
        registry.Add(@"SOFTWARE\Otra\Guests\Android", "Memory", 1800);
        var services = new FakeServices();
        services.Add("Audiosrv");
        services.Add("WinDefend", running: false);

        var args = new[] { "--admin", AdminTasks.Encode([new(kind, target, name, value)]) };

        Assert.NotEqual(0, AdminTasks.Handle(args, registry, services, 8));
        Assert.Equal(0, registry.Writes);
        Assert.Empty(services.Stopped);
        Assert.Empty(services.Started);
    }

    [Fact]
    public void Accepts_allowed_operations()
    {
        var registry = new FakeRegistry();
        registry.Add(Path64, "Memory", 1800);
        var services = new FakeServices();
        services.Add("postgresql-x64-16");

        var args = new[] { "--admin", AdminTasks.Encode(
            [new(AdminKind.SetDword, Path64, "Memory", 4096), new(AdminKind.StopService, "postgresql-x64-16")]) };

        Assert.Equal(0, AdminTasks.Handle(args, registry, services, 8));
        Assert.Equal(4096, registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64, Path64, "Memory"));
        Assert.Single(services.Stopped);
    }

    [Theory]
    [InlineData("%%no-es-base64%%")]
    [InlineData("aG9sYQ==")]
    [InlineData("bnVsbA==")]
    [InlineData("W251bGxd")]
    public void Rejects_invalid_payload(string payload) =>
        Assert.NotEqual(0, AdminTasks.Handle(["--admin", payload], new FakeRegistry(), new FakeServices(), 8));

    [Fact]
    public void Normal_start_is_not_handled()
    {
        Assert.False(AdminTasks.TryHandle([], out _));
        Assert.False(AdminTasks.TryHandle(["--other"], out _));
    }
}
