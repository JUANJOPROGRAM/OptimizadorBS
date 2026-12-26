using OptimizadorBS.Core;

namespace OptimizadorBS.App;

/// <summary>Una máquina de Android concreta de una edición concreta.</summary>
public sealed record Target(EmulatorInstall Install, EmulatorInstance? Instance)
{
    public string Key => $"{Install.Id}/{Instance?.Id}";
    /// <summary>Edición, versión exacta y Android: "BlueStacks 5 · versión 5.21.0.1 · Android 9 (64 bits)".</summary>
    public string Detected => $"{Install.DisplayName} · {Details}";
    public string Details => string.Join(" · ", new[]
    {
        Install.Version.Length > 0 ? "versión " + Install.Version : "versión desconocida",
        Instance is null ? null : AndroidVersion.Describe(Instance.Id),
    }.OfType<string>());
    public override string ToString() => Instance is null ? $"{Install.DisplayName} · {Install.Version}" : $"{Install.DisplayName} · {Instance.DisplayName} ({Instance.Id})";
}

/// <summary>Estado común de las secciones.</summary>
public sealed class AppState
{
    public IOptimizer Optimizer { get; } = new Optimizer();
    public Preferences Prefs { get; } = Preferences.Load();
    public Updater Updater { get; } = new();
    public HardwareInfo? Hardware { get; private set; }
    public IReadOnlyList<Target> Targets { get; private set; } = [];
    public Target? Selected { get; private set; }
    public IReadOnlyList<ClosableApp> Apps { get; private set; } = [];
    public IReadOnlyList<StoppableService> Services { get; private set; } = [];
    public bool Busy { get; set; }

    /// <summary>Hay datos nuevos o se ha cambiado de emulador.</summary>
    public event Action? Changed;

    public async Task RefreshAsync()
    {
        var (hardware, installs, apps, services) = await Task.Run(() =>
            (Optimizer.ReadHardware(), Optimizer.DetectEmulators(), Optimizer.FindApps(), Optimizer.FindServices()));
        (Hardware, Apps, Services) = (hardware, apps, services);
        Targets = [.. installs.SelectMany(i => i.Instances.Count == 0 ? [new Target(i, null)] : i.Instances.Select(x => new Target(i, x)))];
        Selected = Targets.FirstOrDefault(t => t.Key == Prefs.InstallId) ?? Targets.FirstOrDefault();
        Changed?.Invoke();
    }

    /// <summary>El usuario ha elegido otro tema.</summary>
    public event Action? ThemeChanged;

    public void SetTheme(string theme)
    {
        Prefs.Theme = theme;
        Prefs.Save();
        ThemeChanged?.Invoke();
    }

    public void Select(Target target)
    {
        if (target == Selected) return;
        Selected = target;
        Prefs.InstallId = target.Key;
        Prefs.Save();
        Changed?.Invoke();
    }

    public EmulatorProfile? Profile =>
        Selected?.Instance is not { } instance || Hardware is null ? null
        : Prefs.Profiles.TryGetValue(Selected.Key, out EmulatorProfile? own) ? own
        : Optimizer.Recommend(Hardware, instance);

    public void SetProfile(EmulatorProfile? profile)
    {
        if (Selected is null) return;
        if (profile is null) Prefs.Profiles.Remove(Selected.Key); else Prefs.Profiles[Selected.Key] = profile;
        Prefs.Save();
    }

    public bool Wants(ClosableApp app) => Prefs.Apps.GetValueOrDefault(app.Id, app.Recommended);
    public bool Wants(StoppableService service) => Prefs.Services.GetValueOrDefault(service.Name, service.Recommended);

    public OptimizationPlan Plan() => new(
        Selected?.Install,
        Selected?.Instance is { } instance ? [instance.Id] : [],
        Prefs.TuneEmulator ? Profile : null,
        Prefs.Power, Prefs.Gpu && Hardware?.HasDedicatedGpu == true, Prefs.CloseEmulator,
        [.. Apps.Where(Wants).Select(a => a.Id)],
        [.. Services.Where(s => s.Running && Wants(s)).Select(s => s.Name)]);
}
