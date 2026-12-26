using Microsoft.Win32;

namespace OptimizadorBS.Core;

/// <summary>Motor de optimización de BlueStacks.</summary>
public sealed partial class Optimizer : IOptimizer
{
    private const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
    private readonly SystemEnvironment env;
    private readonly Detection detection;
    private readonly PowerPlans power;
    private readonly RestoreStore store;
    private readonly SemaphoreSlim gate = new(1, 1);

    public Optimizer() : this(RealEnvironment()) { }

    internal Optimizer(SystemEnvironment environment)
    {
        env = environment;
        detection = new(env.Registry);
        power = new(env.Commands);
        store = new(env.DataDirectory);
    }

    private static SystemEnvironment RealEnvironment()
    {
        var registry = new WindowsRegistry();
        var services = new WindowsServices();
        return new(registry, new WindowsProcesses(), services, new WindowsCommands(),
            new WindowsElevator(registry, services), new WindowsHardware(registry),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OptimizadorBS"),
            Thread.Sleep);
    }

    public IReadOnlyList<EmulatorInstall> DetectEmulators() => detection.Detect();

    public HardwareInfo ReadHardware() => env.Hardware.Read();

    public Task<int> MeasureCpuMhzAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        try { return WindowsHardware.MeasureMhz(env.Hardware.Read().MaxClockMhz, ct); }
        catch (Exception e) when (e is not OperationCanceledException) { return 0; }
    }, ct);

    public EmulatorProfile Recommend(HardwareInfo hardware, EmulatorInstance instance)
    {
        var cpus = hardware.LogicalCores >= 12 ? 6 : hardware.LogicalCores >= 8 ? 4 : 2;
        cpus = Math.Clamp(cpus, 1, Math.Max(1, hardware.LogicalCores));
        var ram = hardware.TotalRamMb >= 12000 ? 4096 : hardware.TotalRamMb >= 7500 ? 3072 : 2048;
        if (hardware.TotalRamMb >= 12000 && instance.RamMb is { } current) ram = Math.Clamp(current, ram, 16384);
        var fps = hardware.RefreshHz >= 100 ? Math.Min(240, hardware.RefreshHz - 3) : 60;
        if (instance.MaxFps is > 60 and <= 240 and var chosen) fps = chosen; // alguien ya lo eligió
        return new(cpus, ram, fps, null, null, null, hardware.HasDedicatedGpu);
    }

    public IReadOnlyList<ClosableApp> FindApps()
    {
        var processes = env.Processes.List().Where(p => p.CurrentSession).ToList();
        var result = new List<ClosableApp>();
        foreach (var app in Catalog.Apps)
        {
            var found = Matching(processes, app);
            if (found.Count > 0)
                result.Add(new(app.Id, app.Name, app.Reason, app.Recommended, found.Count, (int)(found.Sum(p => p.WorkingSet) >> 20)));
        }
        foreach (var app in OpenApps.Find(processes, env.Processes.Describe).OrderByDescending(a => a.Processes.Sum(p => p.WorkingSet)))
            result.Add(new(app.Id, app.Name, app.HasWindow ? "Abierto ahora." : "En segundo plano, sin ventana.", false,
                app.Processes.Count, (int)(app.Processes.Sum(p => p.WorkingSet) >> 20)));
        return result;
    }

    public IReadOnlyList<StoppableService> FindServices() =>
        env.Services.List()
            .Select(s => (Entry: s, Definition: Catalog.FindService(s.Name)))
            .Where(s => s.Definition is not null)
            .Select(s => new StoppableService(s.Entry.Name, s.Entry.DisplayName, s.Definition!.Reason,
                s.Definition.Recommended, s.Entry.Running))
            .ToList();

    public bool HasRestorePoint
    {
        get
        {
            try { return !store.Load().IsEmpty; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    public void LaunchEmulator(EmulatorInstall install, string? instanceId)
    {
        string[] args = string.IsNullOrEmpty(instanceId) ? []
            : [install.Generation == EmulatorGeneration.V5 ? "--instance" : "-vmname", instanceId];
        env.Processes.Start(install.PlayerPath, args);
    }

    private static List<ProcessEntry> Matching(IEnumerable<ProcessEntry> processes, AppDefinition app) =>
        processes.Where(p => app.Processes.Contains(p.Name, StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>
    /// El reproductor y el gestor de instancias de esta instalación: los dos pueden reescribir la configuración.
    /// Si no se puede leer la ruta, se supone que es de esta: mejor no escribir.
    /// </summary>
    private List<ProcessEntry> RunningPlayers(string playerPath) =>
        env.Processes.List()
            .Where(p => (p.Name.Equals("HD-Player", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("HD-MultiInstanceManager", StringComparison.OrdinalIgnoreCase))
                        && (p.Path is null || string.Equals(Path.GetDirectoryName(p.Path), Path.GetDirectoryName(playerPath), StringComparison.OrdinalIgnoreCase)))
            .ToList();

    /// <summary>Espera hasta que se cumpla la condición, comprobando cada 250 ms.</summary>
    private bool WaitUntil(Func<bool> condition, int seconds)
    {
        for (var i = 0; i < seconds * 4; i++)
        {
            if (condition()) return true;
            env.Sleep(TimeSpan.FromMilliseconds(250));
        }
        return condition();
    }

    private string? GpuValue(string playerPath) =>
        env.Registry.GetValue(RegistryHive.CurrentUser, RegistryView.Registry64, GpuKey, playerPath) as string;

    private void SetGpuValue(string playerPath, string? value)
    {
        if (value is null) env.Registry.DeleteValue(RegistryHive.CurrentUser, RegistryView.Registry64, GpuKey, playerPath);
        else env.Registry.SetValue(RegistryHive.CurrentUser, RegistryView.Registry64, GpuKey, playerPath, value, RegistryValueKind.String);
    }

    private int? Dword(string path, string name) =>
        env.Registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64, path, name) as int?;
}
