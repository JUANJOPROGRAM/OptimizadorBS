using System.Text.Json;

namespace OptimizadorBS.Core;

internal sealed class ConfBackup
{
    public string ConfigPath { get; set; } = "";
    public string PlayerPath { get; set; } = "";
    /// <summary>Clave → valor original (bytes leídos como Latin-1). Solo las que cambiamos.</summary>
    public Dictionary<string, string> Values { get; set; } = [];
}

internal sealed class RegistryBackup
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public int Value { get; set; }
    public string PlayerPath { get; set; } = "";
}

internal sealed class GpuBackup
{
    public string PlayerPath { get; set; } = "";
    /// <summary>Null = el valor no existía.</summary>
    public string? Previous { get; set; }
}

internal sealed class RestoreData
{
    public List<ConfBackup> Conf { get; set; } = [];
    public List<RegistryBackup> Registry { get; set; } = [];
    public List<GpuBackup> Gpu { get; set; } = [];
    public string? PowerPlan { get; set; }
    public List<string> StoppedServices { get; set; } = [];

    public bool IsEmpty => Conf.Count == 0 && Registry.Count == 0 && Gpu.Count == 0 && PowerPlan is null && StoppedServices.Count == 0;
}

/// <summary>restore.json. Se guarda antes de cada cambio y los originales ya guardados nunca se sustituyen.</summary>
internal sealed class RestoreStore(string directory)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private string FilePath => Path.Combine(directory, "restore.json");

    public RestoreData Load()
    {
        if (!File.Exists(FilePath)) return new();
        try { return JsonSerializer.Deserialize<RestoreData>(File.ReadAllBytes(FilePath)) ?? new(); }
        catch (JsonException)
        {
            File.Move(FilePath, Path.Combine(directory, $"restore.dañado-{DateTime.Now:yyyyMMdd-HHmmssfff}.json"));
            return new();
        }
    }

    public void Save(RestoreData data)
    {
        if (data.IsEmpty)
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
            return;
        }
        Directory.CreateDirectory(directory);
        AtomicFile.Write(FilePath, JsonSerializer.SerializeToUtf8Bytes(data, Json));
    }

    public void BackupConf(string installId, string configPath)
    {
        var folder = Path.Combine(directory, "backups");
        Directory.CreateDirectory(folder);
        var prefix = $"{installId}-";
        File.Copy(configPath, Path.Combine(folder, $"{prefix}{DateTime.Now:yyyyMMdd-HHmmssfff}.conf"), overwrite: true);
        foreach (var old in Directory.GetFiles(folder, $"{prefix}*.conf").OrderDescending(StringComparer.OrdinalIgnoreCase).Skip(5))
            File.Delete(old);
    }
}
