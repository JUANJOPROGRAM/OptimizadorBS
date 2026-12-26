using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace OptimizadorBS.Core;

internal enum AdminKind { StopService, StartService, SetDword }

/// <summary>
/// Una operación elevada. <paramref name="Target"/> es el servicio o la ruta bajo HKLM (vista de 64 bits).
/// <paramref name="Restoring"/> admite el margen amplio de los valores originales.
/// </summary>
internal sealed record AdminOp(AdminKind Kind, string Target, string? Name = null, int Value = 0, bool Restoring = false);

/// <summary>Parte de la aplicación que se ejecuta como administrador.</summary>
public static partial class AdminTasks
{
    internal const string Switch = "--admin";
    private const int Ok = 0, InvalidInput = 1, SomeFailed = 2;

    /// <summary>La aplicación la llama al principio de Main. True si era una invocación elevada.</summary>
    public static bool TryHandle(string[] args, out int exitCode)
    {
        exitCode = Ok;
        if (args.Length == 0 || args[0] != Switch) return false;
        var services = new WindowsServices();
        exitCode = Handle(args, new WindowsRegistry(), services, Environment.ProcessorCount);
        return true;
    }

    internal static int Handle(string[] args, IRegistry registry, IServiceControl services, int logicalCores)
    {
        if (args.Length != 2 || Decode(args[1]) is not { } operations) return InvalidInput;
        return Execute(operations, registry, services, logicalCores);
    }

    internal static string Encode(IReadOnlyList<AdminOp> operations) =>
        Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(operations));

    private static List<AdminOp>? Decode(string text)
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<AdminOp>>(Convert.FromBase64String(text));
            return list is { Count: <= 200 } && list.All(o => o?.Target is not null) ? list : null;
        }
        catch (Exception e) when (e is FormatException or JsonException) { return null; }
    }

    internal static int Execute(IReadOnlyList<AdminOp> operations, IRegistry registry, IServiceControl services, int logicalCores)
    {
        var code = Ok;
        foreach (var op in operations)
        {
            try
            {
                if (!IsAllowed(op, registry, logicalCores)) { code |= InvalidInput; continue; }
                switch (op.Kind)
                {
                    case AdminKind.StopService:
                        if (services.Get(op.Target) is { Running: true, HasRunningDependents: false }) services.Stop(op.Target);
                        break;
                    case AdminKind.StartService:
                        if (services.Get(op.Target) is { Running: false }) services.Start(op.Target);
                        break;
                    case AdminKind.SetDword:
                        registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, op.Target, op.Name!, op.Value, RegistryValueKind.DWord);
                        break;
                }
            }
            catch (Exception) { code |= SomeFailed; } // un fallo no detiene las demás
        }
        return code;
    }

    internal static bool IsAllowed(AdminOp op, IRegistry registry, int logicalCores)
    {
        if (op.Kind is AdminKind.StopService or AdminKind.StartService) return Catalog.IsCatalogService(op.Target);
        if (op.Kind != AdminKind.SetDword || op.Name is null) return false;
        if (op.Target.Contains("..", StringComparison.Ordinal) || !GuestPath().IsMatch(op.Target)) return false;
        if (Range(op.Name, op.Restoring, logicalCores) is not var (min, max) || op.Value < min || op.Value > max) return false;
        // Solo valores DWORD que ya existen.
        return registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64, op.Target, op.Name) is int;
    }

    /// <summary>Rango permitido de un valor de BlueStacks 4; null si el nombre no está permitido.</summary>
    internal static (int Min, int Max)? Range(string name, bool restoring, int logicalCores) => name switch
    {
        "Memory" => restoring ? (256, 65536) : (1024, 16384),
        "VCPUs" => restoring ? (1, 64) : (1, Math.Min(16, logicalCores)),
        "FPS" => restoring ? (1, 1000) : (30, 240),
        "GuestWidth" or "GuestHeight" => restoring ? (240, 7680) : (640, 3840),
        _ => null,
    };

    [GeneratedRegex(@"\ASOFTWARE\\(WOW6432Node\\)?BlueStacks[^\\/]*\\Guests\\[^\\/]+(\\Config|\\FrameBuffer\\0)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex GuestPath();
}
