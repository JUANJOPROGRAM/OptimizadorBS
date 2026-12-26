namespace OptimizadorBS.Core;

public sealed partial class Optimizer
{
    private const string CloseToRestore = "BlueStacks está abierto. Ciérralo y vuelve a restaurar.";

    public Task<OptimizationResult> RestoreAsync(IProgress<StepReport> progress, CancellationToken ct = default) =>
        Exclusive(() => Restore(new Steps(progress, ct)), ct);

    /// <summary>Cada parte restaurada se quita de restore.json; lo que falla se conserva.</summary>
    private OptimizationResult Restore(Steps steps)
    {
        var data = store.Load();
        if (data.IsEmpty) return steps.Result();

        if (data.PowerPlan is { } plan)
            steps.Run("restore:power", "Recuperando tu plan de energía", () =>
            {
                power.Activate(plan);
                data.PowerPlan = null;
                store.Save(data);
                return Outcome.Done("Plan de energía anterior activado.");
            });

        foreach (var (gpu, i) in data.Gpu.ToList().Select((g, i) => (g, i)))
            steps.Run($"restore:gpu:{i}", "Recuperando la preferencia de gráfica", () =>
            {
                SetGpuValue(gpu.PlayerPath, gpu.Previous);
                data.Gpu.Remove(gpu);
                store.Save(data);
                return Outcome.Done("Preferencia anterior recuperada.");
            });

        foreach (var (conf, i) in data.Conf.ToList().Select((c, i) => (c, i)))
            steps.Run($"restore:conf:{i}", "Recuperando la configuración de BlueStacks", () => RestoreConf(conf, data));

        var batch = new AdminBatch();
        PrepareRestoreRegistry(data, steps, batch);
        foreach (var name in data.StoppedServices.ToList())
            PrepareStart(name, data, steps, batch);
        RunBatch(batch, data, steps);

        steps.Run("restore:apps", "Aplicaciones cerradas",
            () => Outcome.Skipped("Las aplicaciones cerradas no se vuelven a abrir; ábrelas tú si las necesitas."));
        return steps.Result();
    }

    private Outcome RestoreConf(ConfBackup conf, RestoreData data)
    {
        if (RunningPlayers(conf.PlayerPath).Count > 0) return Outcome.Failed(CloseToRestore);
        var text = BluestacksConf.Read(conf.ConfigPath);
        var restored = BluestacksConf.Replace(text, conf.Values);
        if (restored != text) BluestacksConf.WriteAtomic(conf.ConfigPath, restored);
        data.Conf.Remove(conf);
        store.Save(data);
        return Outcome.Done("Valores originales recuperados.");
    }

    private void PrepareRestoreRegistry(RestoreData data, Steps steps, AdminBatch batch)
    {
        if (data.Registry.Count == 0) return;
        const string id = "restore:registry", title = "Recuperando la configuración de BlueStacks 4";
        steps.Start(id, title);
        List<RegistryBackup> pending;
        try
        {
            if (data.Registry.Any(r => RunningPlayers(r.PlayerPath).Count > 0))
            {
                steps.Finish(id, title, Outcome.Failed(CloseToRestore));
                return;
            }
            // Los valores que ya no existen (BlueStacks desinstalado) se descartan.
            data.Registry.RemoveAll(r => Dword(r.Path, r.Name) is null);
            pending = data.Registry.ToList();
            batch.Operations.AddRange(pending.Where(r => Dword(r.Path, r.Name) != r.Value)
                .Select(r => new AdminOp(AdminKind.SetDword, r.Path, r.Name, r.Value, Restoring: true)));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            steps.Finish(id, title, Outcome.Failed(Steps.Explain(e)));
            return;
        }
        batch.Verifications.Add(problem =>
        {
            foreach (var r in pending)
                if (Dword(r.Path, r.Name) == r.Value) data.Registry.Remove(r);
            var left = pending.Count(data.Registry.Contains);
            steps.Finish(id, title,
                left == 0 ? Outcome.Done("Valores originales recuperados.")
                : problem == NoPermission ? Outcome.Skipped(problem)
                : Outcome.Failed(problem ?? "No se pudieron recuperar todos los valores."));
        });
    }

    private void PrepareStart(string name, RestoreData data, Steps steps, AdminBatch batch)
    {
        var id = $"restore:service:{name}";
        var title = $"Iniciando {name}";
        steps.Start(id, title);
        try
        {
            var entry = env.Services.Get(name);
            if (entry is null || entry.Running)
            {
                data.StoppedServices.Remove(name);
                store.Save(data);
                steps.Finish(id, title, entry is null ? Outcome.Skipped("Ya no existe en este equipo.") : Outcome.Done("Ya estaba en marcha."));
                return;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            steps.Finish(id, title, Outcome.Failed(Steps.Explain(e)));
            return;
        }
        batch.Operations.Add(new(AdminKind.StartService, name));
        batch.Verifications.Add(problem =>
        {
            var running = false;
            try { running = env.Services.Get(name) is { Running: true }; }
            catch (Exception) { }
            if (running) data.StoppedServices.Remove(name);
            steps.Finish(id, title,
                running ? Outcome.Done("Detenido → en marcha.")
                : problem == NoPermission ? Outcome.Skipped(problem)
                : Outcome.Failed(problem ?? "El servicio no se pudo iniciar."));
        });
    }
}
