namespace OptimizadorBS.Core;

public sealed partial class Optimizer
{
    /// <summary>Todo lo que necesita administrador se junta para pedir permiso una sola vez.</summary>
    private sealed class AdminBatch
    {
        public List<AdminOp> Operations { get; } = [];
        /// <summary>Se llaman tras el intento, con el motivo si no se pudo elevar.</summary>
        public List<Action<string?>> Verifications { get; } = [];
    }

    private void RunBatch(AdminBatch batch, RestoreData data, Steps steps)
    {
        string? problem = null;
        if (batch.Operations.Count > 0)
        {
            ElevationOutcome outcome;
            try { outcome = env.Elevator.Run(batch.Operations); }
            catch (Exception) { outcome = ElevationOutcome.Failed; }
            problem = outcome switch
            {
                ElevationOutcome.Denied => NoPermission,
                ElevationOutcome.Failed => "No se pudo ejecutar como administrador.",
                _ => null,
            };
        }
        foreach (var verify in batch.Verifications) verify(problem);
        store.Save(data);
    }

    private void PrepareV4(EmulatorInstall install, string id, string stepId, string title, EmulatorProfile profile,
        RestoreData data, Steps steps, AdminBatch batch)
    {
        steps.Start(stepId, title);
        try
        {
            if (RunningPlayers(install.PlayerPath).Count > 0)
            {
                steps.Finish(stepId, title, Outcome.Failed($"BlueStacks está abierto. {CloseYourself}"));
                return;
            }
            var notes = new List<string>();
            var changes = new List<(AdminOp Op, int Old, string Text)>();
            var found = 0;
            foreach (var setting in Requested(profile, install.Generation, notes))
            {
                if (detection.FindGuestValue(install.Id, id, setting.Key) is not var (path, old))
                {
                    notes.Add($"{setting.Label}: tu versión no tiene este ajuste");
                    continue;
                }
                found++;
                var value = int.Parse(setting.Value, System.Globalization.CultureInfo.InvariantCulture);
                if (old != value)
                    changes.Add((new(AdminKind.SetDword, path, setting.Key, value), old, $"{setting.Label} {old} → {value}{setting.Unit}"));
            }
            if (changes.Count == 0)
            {
                steps.Finish(stepId, title, found > 0 && notes.Count == 0 ? Outcome.Done("Ya tenía estos valores.")
                    : Outcome.Skipped(notes.Count > 0 ? string.Join(". ", notes) + "." : "No hay nada que cambiar."));
                return;
            }

            var added = new List<RegistryBackup>();
            foreach (var (op, old, _) in changes)
            {
                if (data.Registry.Any(r => SameValue(r, op.Target, op.Name!))) continue;
                var backup = new RegistryBackup { Path = op.Target, Name = op.Name!, Value = old, PlayerPath = install.PlayerPath };
                data.Registry.Add(backup);
                added.Add(backup);
            }
            store.Save(data);
            batch.Operations.AddRange(changes.Select(c => c.Op));
            batch.Verifications.Add(problem =>
            {
                // Lo que no llegó a cambiar no necesita restaurarse.
                foreach (var backup in added)
                    if (Dword(backup.Path, backup.Name) == backup.Value) data.Registry.Remove(backup);
                var applied = changes.Where(c => Dword(c.Op.Target, c.Op.Name!) == c.Op.Value).ToList();
                var summary = string.Join(", ", applied.Select(c => c.Text).Concat(notes));
                steps.Finish(stepId, title,
                    applied.Count == changes.Count ? Outcome.Done(summary)
                    : problem == NoPermission ? Outcome.Skipped(problem)
                    : Outcome.Failed(problem ?? "Windows no guardó todos los cambios."));
            });
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            steps.Finish(stepId, title, Outcome.Failed(Steps.Explain(e)));
        }
    }

    private static bool SameValue(RegistryBackup backup, string path, string name) =>
        backup.Path.Equals(path, StringComparison.OrdinalIgnoreCase) && backup.Name.Equals(name, StringComparison.OrdinalIgnoreCase);

    private void PrepareStop(string name, RestoreData data, Steps steps, AdminBatch batch)
    {
        var stepId = $"service:{name}";
        var title = $"Deteniendo {name}";
        ServiceEntry? entry = null;
        Outcome? early = null;
        try
        {
            if (!Catalog.IsCatalogService(name)) early = Outcome.Failed("No está en la lista de servicios permitidos.");
            else
            {
                entry = env.Services.Get(name);
                if (entry is null) early = Outcome.Skipped("No existe en este equipo.");
                else
                {
                    title = $"Deteniendo {entry.DisplayName}";
                    if (!entry.Running) early = Outcome.Skipped("Ya estaba detenido.");
                    else if (entry.HasRunningDependents) early = Outcome.Skipped("Otros servicios en marcha dependen de él; se deja como está.");
                }
            }
        }
        catch (Exception e) { early = Outcome.Failed(Steps.Explain(e)); }

        steps.Start(stepId, title);
        if (early is { } outcome)
        {
            steps.Finish(stepId, title, outcome);
            return;
        }

        var added = !data.StoppedServices.Contains(name, StringComparer.OrdinalIgnoreCase);
        try
        {
            if (added) data.StoppedServices.Add(name);
            store.Save(data);
        }
        catch (Exception e)
        {
            // Sin punto de restauración no se toca.
            steps.Finish(stepId, title, Outcome.Failed(Steps.Explain(e)));
            return;
        }
        batch.Operations.Add(new(AdminKind.StopService, name));
        batch.Verifications.Add(problem =>
        {
            var stopped = false;
            try { stopped = env.Services.Get(name) is { Running: false }; }
            catch (Exception) { }
            if (!stopped && added) data.StoppedServices.Remove(name);
            steps.Finish(stepId, title,
                stopped ? Outcome.Done("En marcha → detenido (temporalmente).")
                : problem == NoPermission ? Outcome.Skipped(problem)
                : Outcome.Failed(problem ?? "El servicio no se detuvo."));
        });
    }
}
