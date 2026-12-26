using Microsoft.Win32;

namespace OptimizadorBS.Core;

internal interface IRegistry
{
    string[] SubKeyNames(RegistryHive hive, RegistryView view, string path);
    /// <summary>Null si no existe la clave o el valor.</summary>
    object? GetValue(RegistryHive hive, RegistryView view, string path, string name);
    /// <summary>Crea la clave si falta.</summary>
    void SetValue(RegistryHive hive, RegistryView view, string path, string name, object value, RegistryValueKind kind);
    void DeleteValue(RegistryHive hive, RegistryView view, string path, string name);
}

/// <summary><paramref name="Path"/> es null si Windows no deja leerla.</summary>
internal sealed record ProcessEntry(int Id, string Name, string? Path, long WorkingSet, bool CurrentSession, bool HasWindow = false);

internal interface IProcessControl
{
    IReadOnlyList<ProcessEntry> List();
    void CloseMainWindow(int id);
    void Kill(int id);
    /// <summary>Nombre que el programa se da a sí mismo; null si no lo dice.</summary>
    string? Describe(string path);
    void Start(string path, IReadOnlyList<string> args);
}

internal sealed record ServiceEntry(string Name, string DisplayName, bool Running, bool HasRunningDependents);

internal interface IServiceControl
{
    IReadOnlyList<ServiceEntry> List();
    ServiceEntry? Get(string name);
    void Stop(string name);
    void Start(string name);
}

internal interface ICommandRunner
{
    (int ExitCode, string Output) Run(string fileName, params string[] args);
}

internal enum ElevationOutcome { Completed, Denied, Failed }

internal interface IElevator
{
    /// <summary>Ejecuta el lote con permisos de administrador. El resultado real se comprueba después.</summary>
    ElevationOutcome Run(IReadOnlyList<AdminOp> operations);
}

internal interface IHardwareProbe
{
    HardwareInfo Read();
    int AvailableRamMb();
}

internal sealed record SystemEnvironment(
    IRegistry Registry,
    IProcessControl Processes,
    IServiceControl Services,
    ICommandRunner Commands,
    IElevator Elevator,
    IHardwareProbe Hardware,
    string DataDirectory,
    Action<TimeSpan> Sleep);
