namespace OptimizadorBS.Core;

/// <summary>Un programa abierto que no está en el catálogo. Nunca se recomienda cerrarlo: lo decide el usuario.</summary>
internal sealed record OtherApp(string Id, string Name, bool HasWindow, IReadOnlyList<ProcessEntry> Processes);

/// <summary>Busca lo que hay abierto fuera del catálogo y descarta lo que no se debe cerrar.</summary>
internal static class OpenApps
{
    private const int MinimumMb = 40; // sin ventana y por debajo de esto no compensa enseñarlo

    /// <summary>Lo que el usuario usa mientras juega, controladores, seguridad, antitrampas y el propio BlueStacks.</summary>
    private static readonly string[] Protected =
    [
        "discord", "spotify",
        "chrome", "comet", "msedge", "edgewebview", "firefox", "brave", "opera", "vivaldi", "arc", "zen browser", "chromium", "waterfox", "librewolf", "duckduckgo",
        "bluestacks", "hd-player", "hd-multiinstance", "optimizadorbs", "optimizador bs",
        "nvidia", "nvcontainer", "\\amd\\", "radeon", "intel", "realtek", "nahimic", "a-volute", "dolby", "lenovo", "armoury", "asus", "alienware", "omen", "synaptics", "elan",
        "vanguard", "easyanticheat", "battleye", "faceit",
        "defender", "avast", "avg", "kaspersky", "bitdefender", "eset", "malwarebytes", "mcafee", "norton", "sophos", "avira",
        "microsoftwindows.", "microsoft.windows.", "startexperiences", "widgetsplatform",
    ];

    /// <summary>Fabricantes que meten varios programas en la misma carpeta: ahí se mira un nivel más.</summary>
    private static readonly HashSet<string> Vendors = new(StringComparer.OrdinalIgnoreCase)
        { "Microsoft", "Google", "Adobe", "Common Files", "JetBrains", "Java", "Apple", "Logitech", "Corsair", "Programs", "WindowsApps", "Packages" };

    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string[] Bases = new[]
    {
        Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
        Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
    }.Select(Environment.GetFolderPath).Where(p => p.Length > 0).ToArray();

    public static List<OtherApp> Find(IEnumerable<ProcessEntry> processes, Func<string, string?> describe)
    {
        var known = Catalog.Apps.SelectMany(a => a.Processes).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<OtherApp>();
        // Sin ruta suele ser del sistema o de administrador: no se toca.
        foreach (var group in processes.Where(p => p.CurrentSession && p.Path is not null).GroupBy(p => IdOf(p.Path!), StringComparer.OrdinalIgnoreCase))
        {
            var all = group.ToList();
            if (all.Any(p => known.Contains(p.Name) || IsProtected(p))) continue;
            var window = all.Any(p => p.HasWindow);
            if (!window && all.Sum(p => p.WorkingSet) >> 20 < MinimumMb) continue;
            var main = all.OrderByDescending(p => p.HasWindow).ThenByDescending(p => p.WorkingSet).First();
            var name = describe(main.Path!)?.Trim();
            result.Add(new(group.Key, string.IsNullOrEmpty(name) ? main.Name : name, window, all));
        }
        return result;
    }

    internal static bool IsProtected(ProcessEntry process) =>
        process.Path!.StartsWith(Windows + "\\", StringComparison.OrdinalIgnoreCase)
        || Protected.Any(word => word.Length <= 5
            ? Words(process.Path).Contains(word.Trim('\\'), StringComparer.OrdinalIgnoreCase)
            : process.Path.Contains(word, StringComparison.OrdinalIgnoreCase));

    // Las palabras cortas se comparan enteras: "arc" no debe proteger a "Search".
    private static string[] Words(string path) => path.Split(['\\', ' ', '.', '_', '-', '(', ')'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>La carpeta del programa, para juntar todos sus procesos. Sin rutas personales ni versiones.</summary>
    internal static string IdOf(string path)
    {
        var root = Bases.Where(b => path.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase)).MaxBy(b => b.Length);
        var parts = (root is null ? path : path[(root.Length + 1)..]).Split('\\');
        string folder;
        if (root is null) folder = parts.Length > 1 ? parts[^2] : parts[0];
        else
        {
            var i = 0;
            while (i < parts.Length - 2 && Vendors.Contains(parts[i])) i++;
            folder = parts[i];
            if (i > 0 && parts[i - 1].Equals("WindowsApps", StringComparison.OrdinalIgnoreCase)) folder = folder.Split('_')[0];
        }
        return "app:" + folder.ToLowerInvariant();
    }
}
