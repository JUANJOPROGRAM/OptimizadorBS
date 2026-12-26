using Microsoft.Win32;
using OptimizadorBS.Core;

namespace OptimizadorBS.Tests;

internal sealed class FakeRegistry : IRegistry
{
    private readonly Dictionary<(RegistryHive, string), Dictionary<string, object>> keys = [];
    public int Writes;

    // La vista de 32 bits de SOFTWARE es SOFTWARE\WOW6432Node, como en Windows.
    private static (RegistryHive, string) Key(RegistryHive hive, RegistryView view, string path)
    {
        if (hive == RegistryHive.LocalMachine && view == RegistryView.Registry32)
            path = @"SOFTWARE\WOW6432Node" + path["SOFTWARE".Length..];
        return (hive, path.ToUpperInvariant());
    }

    private readonly Dictionary<(RegistryHive, string), string> names = [];

    public void Add(string path, string name, object value, RegistryView view = RegistryView.Registry64,
        RegistryHive hive = RegistryHive.LocalMachine)
    {
        var key = Key(hive, view, path);
        if (!keys.TryGetValue(key, out var values)) keys[key] = values = new(StringComparer.OrdinalIgnoreCase);
        values[name] = value;
        var parts = (view == RegistryView.Registry32 ? @"SOFTWARE\WOW6432Node" + path[8..] : path).Split('\\');
        for (var i = 1; i <= parts.Length; i++)
        {
            var sub = string.Join('\\', parts[..i]);
            names[(hive, sub.ToUpperInvariant())] = sub;
        }
    }

    public string[] SubKeyNames(RegistryHive hive, RegistryView view, string path)
    {
        var prefix = Key(hive, view, path).Item2 + "\\";
        return names.Where(n => n.Key.Item1 == hive && n.Key.Item2.StartsWith(prefix) && !n.Key.Item2[prefix.Length..].Contains('\\'))
            .Select(n => n.Value.Split('\\')[^1]).ToArray();
    }

    public object? GetValue(RegistryHive hive, RegistryView view, string path, string name) =>
        keys.GetValueOrDefault(Key(hive, view, path))?.GetValueOrDefault(name);

    public void SetValue(RegistryHive hive, RegistryView view, string path, string name, object value, RegistryValueKind kind)
    {
        Writes++;
        Add(path, name, value, view, hive);
    }

    public void DeleteValue(RegistryHive hive, RegistryView view, string path, string name) =>
        keys.GetValueOrDefault(Key(hive, view, path))?.Remove(name);
}

internal sealed class FakeProcesses : IProcessControl
{
    public readonly List<ProcessEntry> Running = [];
    public readonly List<int> Closed = [], Killed = [];
    public readonly List<(string Path, string[] Args)> Started = [];
    public readonly HashSet<string> ObeysClose = new(StringComparer.OrdinalIgnoreCase);
    private int next = 100;

    public void Add(string name, string? path = null, bool currentSession = true, bool window = false) =>
        Running.Add(new(next++, name, path ?? $@"C:\fake\{name}.exe", 50L << 20, currentSession, window));

    public string? Describe(string path) => Path.GetFileNameWithoutExtension(path) + " App";

    public IReadOnlyList<ProcessEntry> List() => Running.ToList();

    public void CloseMainWindow(int id)
    {
        Closed.Add(id);
        Running.RemoveAll(p => p.Id == id && ObeysClose.Contains(p.Name));
    }

    public void Kill(int id)
    {
        Killed.Add(id);
        Running.RemoveAll(p => p.Id == id);
    }

    public void Start(string path, IReadOnlyList<string> args)
    {
        Started.Add((path, args.ToArray()));
        if (args.Contains("-shutdown")) Running.RemoveAll(p => p.Name.StartsWith("steam"));
    }
}

internal sealed class FakeServices : IServiceControl
{
    public readonly Dictionary<string, ServiceEntry> All = new(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Stopped = [], Started = [];
    public string? FailsToStop;

    public void Add(string name, bool running = true, bool dependents = false) => All[name] = new(name, name, running, dependents);

    public IReadOnlyList<ServiceEntry> List() => All.Values.ToList();
    public ServiceEntry? Get(string name) => All.GetValueOrDefault(name);

    public void Stop(string name)
    {
        if (name == FailsToStop) throw new InvalidOperationException("no");
        Stopped.Add(name);
        All[name] = All[name] with { Running = false };
    }

    public void Start(string name)
    {
        Started.Add(name);
        All[name] = All[name] with { Running = true };
    }
}

internal sealed class FakePowerCfg : ICommandRunner
{
    public const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public readonly Dictionary<string, string> Plans = new() { [Balanced] = "Equilibrado" };
    public string Active = Balanced;
    public bool Broken;

    public (int ExitCode, string Output) Run(string fileName, params string[] args)
    {
        if (Broken) return (1, "");
        switch (args[0])
        {
            case "/getactivescheme": return (0, Line(Active));
            case "/list": return (0, string.Join("\r\n", Plans.Keys.Select(Line)));
            case "/setactive": Active = args[1]; return (0, "");
            case "-duplicatescheme":
                const string copy = "11111111-2222-3333-4444-555555555555";
                Plans[copy] = "Alto rendimiento";
                return (0, Line(copy));
            default: return (1, "");
        }
    }

    private string Line(string id) => $"GUID de plan de energía: {id}  ({Plans[id]})";
}

internal sealed class FakeElevator(FakeRegistry registry, FakeServices services) : IElevator
{
    public bool Deny;
    public int Calls;

    public ElevationOutcome Run(IReadOnlyList<AdminOp> operations)
    {
        Calls++;
        if (Deny) return ElevationOutcome.Denied;
        // Igual que el proceso real: el lote viaja codificado y se valida otra vez.
        AdminTasks.Handle([AdminTasks.Switch, AdminTasks.Encode(operations)], registry, services, 12);
        return ElevationOutcome.Completed;
    }
}

internal sealed class FakeHardware : IHardwareProbe
{
    public HardwareInfo Info = new("CPU", 6, 12, 3000, 16000, ["NVIDIA GeForce RTX 3050"], true, 144, false, false, false);
    public HardwareInfo Read() => Info;
    public int AvailableRamMb() => 4000;
}

internal sealed class SyncProgress : IProgress<StepReport>
{
    public readonly List<StepReport> Reports = [];
    public void Report(StepReport value) => Reports.Add(value);
    public StepReport Final(string id) => Reports.Last(r => r.Id == id);
}

/// <summary>Equipo simulado sobre una carpeta temporal.</summary>
internal sealed class World : IDisposable
{
    public readonly string Root = Directory.CreateTempSubdirectory("obs-test-").FullName;
    public readonly FakeRegistry Registry = new();
    public readonly FakeProcesses Processes = new();
    public readonly FakeServices Services = new();
    public readonly FakePowerCfg Power = new();
    public readonly FakeHardware Hardware = new();
    public readonly FakeElevator Elevator;
    public readonly SyncProgress Progress = new();
    public readonly Optimizer Optimizer;

    public World()
    {
        Elevator = new(Registry, Services);
        Optimizer = new(new(Registry, Processes, Services, Power, Elevator, Hardware, DataDir, _ => { }));
    }

    public string DataDir => Path.Combine(Root, "data");
    public string ConfPath => Path.Combine(Root, "v5data", "bluestacks.conf");

    public static string Conf(string newLine = "\n") => string.Join(newLine,
        "bst.feature=\"a=\\\"b\\\"; ñ € \"", "bst.instance.Pie64.astc_decoding_mode=\"software\"",
        "bst.instance.Pie64.cpus=\"4\"", "bst.instance.Pie64.display_name=\"Mi teléfono \"pro\"\"",
        "bst.instance.Pie64.enable_high_fps=\"0\"", "bst.instance.Pie64.fb_height=\"900\"",
        "bst.instance.Pie64.fb_width=\"1600\"", "bst.instance.Pie64.graphics_renderer=\"gl\"",
        "bst.instance.Pie64.max_fps=\"60\"", "bst.instance.Pie64.ram=\"2048\"",
        "bst.instance.Pie64.vulkan_supported=\"1\"", "bst.other=\"\"", "");

    private string Install(string folder, string key, string version, RegistryView view = RegistryView.Registry64)
    {
        var dir = Path.Combine(Root, folder);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "HD-Player.exe"), "");
        Registry.Add($@"SOFTWARE\{key}", "InstallDir", dir + "\\", view);
        Registry.Add($@"SOFTWARE\{key}", "Version", version, view);
        return dir;
    }

    public EmulatorInstall AddV5(string? conf = null)
    {
        Install("v5", "BlueStacks_nxt", "5.21.0.1");
        Directory.CreateDirectory(Path.GetDirectoryName(ConfPath)!);
        File.WriteAllBytes(ConfPath, System.Text.Encoding.UTF8.GetBytes(conf ?? Conf()));
        Registry.Add(@"SOFTWARE\BlueStacks_nxt", "UserDefinedDir", Path.GetDirectoryName(ConfPath)!);
        return Optimizer.DetectEmulators().Single(e => e.Generation == EmulatorGeneration.V5);
    }

    public const string Guest = @"SOFTWARE\BlueStacks\Guests\Android";

    public EmulatorInstall AddV4(string version = "4.280.0.1")
    {
        Install("v4", "BlueStacks", version, RegistryView.Registry32);
        Registry.Add(Guest, "Memory", 1800, RegistryView.Registry32);
        Registry.Add(Guest + @"\Config", "VCPUs", 2, RegistryView.Registry32);
        Registry.Add(Guest, "FPS", 60, RegistryView.Registry32);
        Registry.Add(Guest + @"\FrameBuffer\0", "GuestWidth", 1280, RegistryView.Registry32);
        Registry.Add(Guest + @"\FrameBuffer\0", "GuestHeight", 720, RegistryView.Registry32);
        return Optimizer.DetectEmulators().Single(e => e.Generation == EmulatorGeneration.V4);
    }

    public int V4(string sub, string name) => (int)Registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry32, Guest + sub, name)!;

    public static OptimizationPlan Plan(EmulatorInstall? install, EmulatorProfile? profile = null, bool power = false,
        bool gpu = false, bool close = false, string[]? apps = null, string[]? services = null) =>
        new(install, install?.Instances.Select(i => i.Id).ToList() ?? [], profile, power, gpu, close, apps ?? [], services ?? []);

    public static readonly EmulatorProfile Best = new(6, 4096, 141, null, null, "vlcn", true);

    public Task<OptimizationResult> Optimize(OptimizationPlan plan) => Optimizer.OptimizeAsync(plan, Progress);
    public Task<OptimizationResult> Restore() => Optimizer.RestoreAsync(Progress);

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
