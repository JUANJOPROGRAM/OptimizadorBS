using System.Text.Json;
using OptimizadorBS.Core;

namespace OptimizadorBS.App;

/// <summary>Lo que el usuario ha elegido. Null en un ajuste = usar lo recomendado.</summary>
public sealed class Preferences
{
    public double Clarity { get; set; } = 40;
    public bool Power { get; set; } = true;
    public bool Gpu { get; set; } = true;
    public bool CloseEmulator { get; set; } = true;
    public bool TuneEmulator { get; set; } = true;
    public bool CheckUpdates { get; set; } = true;
    public string? InstallId { get; set; }
    public Dictionary<string, EmulatorProfile> Profiles { get; set; } = [];
    public Dictionary<string, bool> Apps { get; set; } = [];
    public Dictionary<string, bool> Services { get; set; } = [];

    private static string PathName => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OptimizadorBS", "preferencias.json");

    public static Preferences Load()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PathName)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PathName)!);
            File.WriteAllText(PathName, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* solo se pierde la preferencia */ }
    }
}
