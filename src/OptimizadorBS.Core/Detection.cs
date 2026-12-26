using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;

namespace OptimizadorBS.Core;

internal sealed class Detection(IRegistry registry)
{
    private static readonly RegistryView[] Views = [RegistryView.Registry64, RegistryView.Registry32];

    public IReadOnlyList<EmulatorInstall> Detect()
    {
        var result = new List<EmulatorInstall>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in Views)
        foreach (var name in registry.SubKeyNames(RegistryHive.LocalMachine, view, "SOFTWARE"))
        {
            if (!name.StartsWith("BlueStacks", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                if (Read(view, name) is { } install && seen.Add(Path.TrimEndingDirectorySeparator(install.InstallDir)))
                    result.Add(install);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return result;
    }

    private EmulatorInstall? Read(RegistryView view, string name)
    {
        var key = $@"SOFTWARE\{name}";
        if (Text(view, key, "InstallDir") is not { } installDir) return null;
        var player = Path.Combine(installDir, "HD-Player.exe");
        if (!File.Exists(player)) return null;
        // El registro manda; si no lo dice, lo dice el propio programa.
        var version = Text(view, key, "Version") ?? FileVersionInfo.GetVersionInfo(player).ProductVersion?.Trim() ?? "";
        var major = Major(version);
        if (major is < 4) return null; // BlueStacks 3 y anteriores guardan los ajustes de otra forma
        var dataDir = Text(view, key, "UserDefinedDir");
        var conf = dataDir is null ? null : Path.Combine(dataDir, "bluestacks.conf");
        if (conf is not null && File.Exists(conf))
            return new(name, DisplayName(name, EmulatorGeneration.V5, major), EmulatorGeneration.V5, version, installDir,
                dataDir, conf, player, ReadV5(conf));
        if (!registry.SubKeyNames(RegistryHive.LocalMachine, view, key).Contains("Guests", StringComparer.OrdinalIgnoreCase))
            return null;
        return new(name, DisplayName(name, EmulatorGeneration.V4, major), EmulatorGeneration.V4, version, installDir,
            dataDir, null, player, ReadV4(view, key));
    }

    internal static int? Major(string version) =>
        int.TryParse(version.Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>
    /// El número sale de la versión real. <paramref name="generation"/> solo dice dónde guarda los ajustes,
    /// y sirve de respaldo si no se sabe la versión.
    /// </summary>
    internal static string DisplayName(string key, EmulatorGeneration generation, int? major = null)
    {
        var suffix = key["BlueStacks".Length..].Trim('_');
        var name = $"BlueStacks {major ?? (generation == EmulatorGeneration.V5 ? 5 : 4)}";
        if (suffix.Length == 0 || suffix.Equals("nxt", StringComparison.OrdinalIgnoreCase)
            || suffix.Equals("bgp", StringComparison.OrdinalIgnoreCase)) return name;
        if (suffix.Contains("msi", StringComparison.OrdinalIgnoreCase)) return $"{name} (MSI)";
        if (suffix.EndsWith("cn", StringComparison.OrdinalIgnoreCase)) return $"{name} (China)";
        return $"{name} ({suffix})";
    }

    private static List<EmulatorInstance> ReadV5(string path)
    {
        const string prefix = "bst.instance.";
        var values = BluestacksConf.Parse(BluestacksConf.Read(path));
        var result = new List<EmulatorInstance>();
        foreach (var key in values.Keys)
        {
            if (!key.StartsWith(prefix, StringComparison.Ordinal) || !key.EndsWith(".cpus", StringComparison.Ordinal)) continue;
            var id = key[prefix.Length..^".cpus".Length];
            string? Value(string k) => values.GetValueOrDefault($"{prefix}{id}.{k}");
            int? Number(string k) => int.TryParse(Value(k), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
            var display = Value("display_name") is { Length: > 0 } d ? BluestacksConf.Utf8(d) : id;
            result.Add(new(id, display, Number("cpus"), Number("ram"), Number("max_fps"), Number("fb_width"),
                Number("fb_height"), Value("graphics_renderer"), Value("astc_decoding_mode"), Value("vulkan_supported") == "1"));
        }
        return result;
    }

    private List<EmulatorInstance> ReadV4(RegistryView view, string key)
    {
        var result = new List<EmulatorInstance>();
        foreach (var id in registry.SubKeyNames(RegistryHive.LocalMachine, view, $@"{key}\Guests"))
        {
            var guest = $@"{key}\Guests\{id}";
            if (Number(view, guest, "Memory") is not { } memory) continue;
            result.Add(new(id, id, Guest(view, guest, "VCPUs"), memory, Guest(view, guest, "FPS"),
                Number(view, $@"{guest}\FrameBuffer\0", "GuestWidth"), Number(view, $@"{guest}\FrameBuffer\0", "GuestHeight"),
                null, null, false));
        }
        return result;
    }

    /// <summary>VCPUs y FPS pueden estar en Config o directamente en la instancia.</summary>
    private int? Guest(RegistryView view, string guest, string name) =>
        Number(view, $@"{guest}\Config", name) ?? Number(view, guest, name);

    private int? Number(RegistryView view, string path, string name) =>
        registry.GetValue(RegistryHive.LocalMachine, view, path, name) as int?;

    private string? Text(RegistryView view, string path, string name) =>
        registry.GetValue(RegistryHive.LocalMachine, view, path, name) is string { Length: > 0 } s ? s : null;

    /// <summary>
    /// Ruta (vista de 64 bits) y valor actual de un DWORD de una instancia V4; null si no existe.
    /// </summary>
    public (string Path, int Value)? FindGuestValue(string installId, string instanceId, string name)
    {
        string[] relative = name is "GuestWidth" or "GuestHeight" ? [@"\FrameBuffer\0"] : name == "Memory" ? [""] : [@"\Config", ""];
        foreach (var view in Views)
        foreach (var sub in relative)
        {
            var key = $@"SOFTWARE\{installId}\Guests\{instanceId}{sub}";
            if (Number(view, key, name) is not { } value) continue;
            var path = view == RegistryView.Registry32 && Environment.Is64BitOperatingSystem
                ? $@"SOFTWARE\WOW6432Node\{installId}\Guests\{instanceId}{sub}"
                : key;
            return (path, value);
        }
        return null;
    }
}
