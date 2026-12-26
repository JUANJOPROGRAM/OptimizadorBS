namespace OptimizadorBS.Core;

/// <summary>Versión de Android según el nombre interno de la instancia (Pie64, Nougat32_1...).</summary>
public static class AndroidVersion
{
    private static readonly (string Name, string Android)[] Known =
        [("Nougat", "Android 7"), ("Pie", "Android 9"), ("Rvc", "Android 11"), ("Tiramisu", "Android 13")];

    /// <returns>Null si el nombre no lo aclara.</returns>
    public static string? Describe(string instanceId)
    {
        var id = instanceId.Split('_')[0];
        foreach (var (name, android) in Known)
        {
            if (!id.StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
            return id[name.Length..] switch { "64" => $"{android} (64 bits)", "32" => $"{android} (32 bits)", _ => android };
        }
        return null;
    }
}
