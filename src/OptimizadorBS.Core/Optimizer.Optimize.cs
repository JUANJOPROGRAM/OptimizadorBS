using System.Globalization;

namespace OptimizadorBS.Core;

public sealed partial class Optimizer
{
    private const string CloseYourself = "Ciérralo tú y vuelve a optimizar.";
    private const string NoPermission = "No diste permiso de administrador.";

    private sealed record Setting(string Key, string Label, string Value, string Unit = "");

    public Task<OptimizationResult> OptimizeAsync(OptimizationPlan plan, IProgress<StepReport> progress, CancellationToken ct = default) =>
        Exclusive(() => Optimize(plan, new Steps(progress, ct)), ct);

    private async Task<OptimizationResult> Exclusive(Func<OptimizationResult> work, CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try { return await Task.Run(work, ct).ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    private OptimizationResult Optimize(OptimizationPlan plan, Steps steps)
    {
        var before = AvailableRam();
        var data = store.Load();
        var batch = new AdminBatch();
        var install = plan.Install;

        if (plan.HighPerformancePower)
            steps.Run("power", "Activando alto rendimiento", () => ApplyPower(data));
        if (plan.PreferDedicatedGpu)
            steps.Run("gpu", "Eligiendo la gráfica de alto rendimiento", () => ApplyGpu(install, data));

        if (install is not null && plan.Profile is { } profile && plan.InstanceIds.Count > 0)
            ApplyInstances(plan, install, profile, data, steps, batch);

        foreach (var appId in plan.AppIds.Distinct())
        {
            var app = Catalog.Apps.FirstOrDefault(a => a.Id == appId);
            if (app is not null)
            {
                steps.Run($"app:{appId}", $"Cerrando {app.Name}", () => Close(app));
                continue;
            }
            // Se busca otra vez: así vuelve a pasar por las protecciones justo antes de cerrar.
            var other = FindOther(appId);
            steps.Run($"app:{appId}", $"Cerrando {other?.Name ?? appId.Replace("app:", "")}",
                () => other is null ? Outcome.Skipped("No estaba abierta.") : Close(other));
        }

        foreach (var name in plan.ServiceNames.Distinct(StringComparer.OrdinalIgnoreCase))
            PrepareStop(name, data, steps, batch);

        RunBatch(batch, data, steps);
        return steps.Result(Math.Max(0, AvailableRam() - before));
    }

    private int AvailableRam()
    {
        try { return env.Hardware.AvailableRamMb(); }
        catch (Exception) { return 0; }
    }

    private Outcome ApplyPower(RestoreData data)
    {
        if (env.Hardware.Read().OnBattery)
            return Outcome.Skipped("Estás usando la batería. Conecta el cargador y vuelve a optimizar.");
        var active = power.Active();
        var target = power.FindOrCreateHighPerformance();
        if (active == target) return Outcome.Done("Ya estaba activo.");
        var added = data.PowerPlan is null;
        data.PowerPlan ??= active;
        store.Save(data);
        try { power.Activate(target); }
        catch when (added)
        {
            data.PowerPlan = null;
            store.Save(data);
            throw;
        }
        return Outcome.Done("Plan de energía de alto rendimiento activado.");
    }

    private Outcome ApplyGpu(EmulatorInstall? install, RestoreData data)
    {
        if (install is null) return Outcome.Skipped("No se ha elegido ningún BlueStacks.");
        var previous = GpuValue(install.PlayerPath);
        var pairs = (previous ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.TrimStart().StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase));
        var value = string.Concat(pairs.Append("GpuPreference=2").Select(p => p + ";"));
        if (value == previous) return Outcome.Done("Ya estaba elegida.");
        if (!data.Gpu.Any(g => g.PlayerPath.Equals(install.PlayerPath, StringComparison.OrdinalIgnoreCase)))
            data.Gpu.Add(new() { PlayerPath = install.PlayerPath, Previous = previous });
        store.Save(data);
        SetGpuValue(install.PlayerPath, value);
        return Outcome.Done("BlueStacks usará la gráfica de alto rendimiento.");
    }

    private void ApplyInstances(OptimizationPlan plan, EmulatorInstall install, EmulatorProfile profile,
        RestoreData data, Steps steps, AdminBatch batch)
    {
        if (plan.CloseEmulatorIfRunning && RunningPlayers(install.PlayerPath).Count > 0)
            steps.Run("close-emulator", $"Cerrando {install.DisplayName}", () => CloseEmulator(install));

        var backedUp = false;
        foreach (var id in plan.InstanceIds.Distinct())
        {
            var instance = install.Instances.FirstOrDefault(i => i.Id == id);
            var stepId = $"instance:{id}";
            var title = $"Configurando {instance?.DisplayName ?? id}";
            if (install.Generation == EmulatorGeneration.V4)
                PrepareV4(install, id, stepId, title, profile, data, steps, batch);
            else
                steps.Run(stepId, title, () => ApplyV5(install, id, profile, data, ref backedUp));
        }
    }

    private Outcome CloseEmulator(EmulatorInstall install)
    {
        // Solo se pide el cierre: matarlo podría corromper el disco de Android.
        foreach (var player in RunningPlayers(install.PlayerPath)) env.Processes.CloseMainWindow(player.Id);
        return WaitUntil(() => RunningPlayers(install.PlayerPath).Count == 0, 20)
            ? Outcome.Done("BlueStacks cerrado.")
            : Outcome.Failed($"BlueStacks sigue abierto. {CloseYourself}");
    }

    /// <summary>Ajustes pedidos que están dentro de rango; los rechazados se explican en <paramref name="notes"/>.</summary>
    private List<Setting> Requested(EmulatorProfile profile, EmulatorGeneration generation, List<string> notes)
    {
        var logical = env.Hardware.Read().LogicalCores is > 0 and var n ? n : Environment.ProcessorCount;
        var v5 = generation == EmulatorGeneration.V5;
        var result = new List<Setting>();
        void Add(int? value, string v4Name, string v5Name, string label, string unit = "")
        {
            if (value is not { } number) return;
            var (min, max) = AdminTasks.Range(v4Name, false, logical)!.Value;
            if (number < min || number > max) notes.Add($"{label}: {number} está fuera de rango ({min}-{max})");
            else result.Add(new(v5 ? v5Name : v4Name, label, number.ToString(CultureInfo.InvariantCulture), unit));
        }
        Add(profile.Cpus, "VCPUs", "cpus", "Núcleos");
        Add(profile.RamMb, "Memory", "ram", "RAM", " MB");
        Add(profile.MaxFps, "FPS", "max_fps", "FPS");
        Add(profile.Width, "GuestWidth", "fb_width", "Ancho");
        Add(profile.Height, "GuestHeight", "fb_height", "Alto");
        return result;
    }

    private Outcome ApplyV5(EmulatorInstall install, string id, EmulatorProfile profile, RestoreData data, ref bool backedUp)
    {
        if (install.ConfigPath is not { } path) return Outcome.Failed("No se encontró bluestacks.conf.");
        if (RunningPlayers(install.PlayerPath).Count > 0) return Outcome.Failed($"BlueStacks está abierto. {CloseYourself}");

        var text = BluestacksConf.Read(path);
        var values = BluestacksConf.Parse(text);
        var prefix = $"bst.instance.{id}.";
        if (!values.ContainsKey(prefix + "cpus")) return Outcome.Failed("Esa instancia ya no existe en la configuración.");

        var notes = new List<string>();
        var settings = Requested(profile, install.Generation, notes);
        if (profile.MaxFps > 60 && settings.Any(s => s.Key == "max_fps") && values.ContainsKey(prefix + "enable_high_fps"))
            settings.Add(new("enable_high_fps", "FPS altos", "1"));
        if (profile.Renderer is { } renderer)
        {
            if (renderer == "vlcn" && values.GetValueOrDefault(prefix + "vulkan_supported") != "1")
                notes.Add("Vulkan no es compatible con esta instancia, se deja el renderizador actual");
            else if (renderer is "gl" or "vlcn") settings.Add(new("graphics_renderer", "Renderizador", renderer));
            else notes.Add("Renderizador desconocido, no se cambia");
        }
        if (profile.HardwareAstc) settings.Add(new("astc_decoding_mode", "ASTC", "hardware"));

        var changes = new Dictionary<string, string>();
        var described = new List<string>();
        foreach (var setting in settings)
        {
            var key = prefix + setting.Key;
            if (!values.TryGetValue(key, out var old)) notes.Add($"{setting.Label}: tu versión no tiene este ajuste");
            else if (old != setting.Value)
            {
                changes[key] = setting.Value;
                described.Add($"{setting.Label} {old} → {setting.Value}{setting.Unit}");
            }
        }
        if (changes.Count == 0)
            return notes.Count == 0 ? Outcome.Done("Ya tenía estos valores.") : Outcome.Skipped(string.Join(". ", notes) + ".");

        if (!backedUp)
        {
            store.BackupConf(install.Id, path);
            backedUp = true;
        }
        var backup = data.Conf.FirstOrDefault(c => c.ConfigPath.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (backup is null) data.Conf.Add(backup = new() { ConfigPath = path, PlayerPath = install.PlayerPath });
        var added = changes.Keys.Where(k => backup.Values.TryAdd(k, values[k])).ToList();
        store.Save(data);
        try { BluestacksConf.WriteAtomic(path, BluestacksConf.Replace(text, changes)); }
        catch
        {
            foreach (var key in added) backup.Values.Remove(key);
            if (backup.Values.Count == 0) data.Conf.Remove(backup);
            store.Save(data);
            throw;
        }
        return Outcome.Done(string.Join(", ", described.Concat(notes)));
    }
}
