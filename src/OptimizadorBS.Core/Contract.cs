namespace OptimizadorBS.Core;

public enum EmulatorGeneration { V4, V5 }

/// <summary>Una máquina de Android dentro de BlueStacks (Pie64, Nougat32, Android...). Null = valor no encontrado.</summary>
public sealed record EmulatorInstance(string Id, string DisplayName, int? Cpus, int? RamMb, int? MaxFps,
    int? Width, int? Height, string? Renderer, string? AstcMode, bool VulkanSupported);

/// <summary>Una edición instalada. <paramref name="Id"/> es el nombre de su clave en HKLM\SOFTWARE.</summary>
public sealed record EmulatorInstall(string Id, string DisplayName, EmulatorGeneration Generation, string Version,
    string InstallDir, string? DataDir, string? ConfigPath, string PlayerPath, IReadOnlyList<EmulatorInstance> Instances);

public sealed record HardwareInfo(string CpuName, int PhysicalCores, int LogicalCores, int MaxClockMhz, int TotalRamMb,
    IReadOnlyList<string> Gpus, bool HasDedicatedGpu, int RefreshHz, bool OnBattery,
    bool MemoryIntegrityEnabled, bool HypervisorPresent);

/// <summary>Valores que se escriben en la instancia. Null = no tocar.</summary>
public sealed record EmulatorProfile(int? Cpus, int? RamMb, int? MaxFps, int? Width, int? Height,
    string? Renderer, bool HardwareAstc);

public sealed record ClosableApp(string Id, string Name, string Reason, bool Recommended, int ProcessCount, int RamMb);

public sealed record StoppableService(string Name, string DisplayName, string Reason, bool Recommended, bool Running);

/// <summary>Todo lo que el usuario ha elegido. Lo que no está aquí no se hace.</summary>
public sealed record OptimizationPlan(
    EmulatorInstall? Install,
    IReadOnlyList<string> InstanceIds,
    EmulatorProfile? Profile,
    bool HighPerformancePower,
    bool PreferDedicatedGpu,
    bool CloseEmulatorIfRunning,
    IReadOnlyList<string> AppIds,
    IReadOnlyList<string> ServiceNames);

public enum StepState { Running, Done, Skipped, Failed }

/// <summary>Aviso para la interfaz. El mismo <paramref name="Id"/> se repite al cambiar de estado.</summary>
public sealed record StepReport(string Id, string Title, string Detail, StepState State);

public sealed record OptimizationResult(int Done, int Skipped, int Failed, int FreedRamMb);

public interface IOptimizer
{
    IReadOnlyList<EmulatorInstall> DetectEmulators();
    HardwareInfo ReadHardware();
    /// <summary>Velocidad real de un núcleo con carga breve (~1,5 s), en MHz. 0 si no se puede medir.</summary>
    Task<int> MeasureCpuMhzAsync(CancellationToken ct = default);
    EmulatorProfile Recommend(HardwareInfo hardware, EmulatorInstance instance);
    /// <summary>Los programas abiertos que se pueden cerrar. Solo se recomiendan los del catálogo; el resto lo decide el usuario.</summary>
    IReadOnlyList<ClosableApp> FindApps();
    /// <summary>Solo los del catálogo que existen en este equipo.</summary>
    IReadOnlyList<StoppableService> FindServices();
    bool HasRestorePoint { get; }
    Task<OptimizationResult> OptimizeAsync(OptimizationPlan plan, IProgress<StepReport> progress, CancellationToken ct = default);
    Task<OptimizationResult> RestoreAsync(IProgress<StepReport> progress, CancellationToken ct = default);
    void LaunchEmulator(EmulatorInstall install, string? instanceId);
}
