namespace OptimizadorBS.Core;

public sealed partial class Optimizer
{
    private List<ProcessEntry> Open(AppDefinition app) =>
        Matching(env.Processes.List().Where(p => p.CurrentSession), app);

    private Outcome Close(AppDefinition app)
    {
        var processes = Open(app);
        if (processes.Count == 0) return Outcome.Skipped("No estaba abierta.");
        var freed = processes.Sum(p => p.WorkingSet) >> 20;

        if (app.Id == Catalog.SteamId)
        {
            // Steam tiene su propia orden de cierre; no se fuerza.
            var steam = processes.FirstOrDefault(p => p.Name.Equals("steam", StringComparison.OrdinalIgnoreCase) && p.Path is not null);
            if (steam is null) return Outcome.Skipped("No se pudo pedir el cierre a Steam. Ciérralo tú.");
            env.Processes.Start(steam.Path!, ["-shutdown"]);
            return WaitUntil(() => Open(app).Count == 0, 15)
                ? Outcome.Done($"Cerrada: {freed} MB de RAM en uso → 0.")
                : Outcome.Failed("Steam sigue abierto. Ciérralo tú.");
        }

        foreach (var p in processes) env.Processes.CloseMainWindow(p.Id);
        if (!WaitUntil(() => Open(app).Count == 0, 3))
        {
            foreach (var p in Open(app)) env.Processes.Kill(p.Id);
            if (!WaitUntil(() => Open(app).Count == 0, 2)) return Outcome.Failed("No se pudo cerrar del todo.");
        }
        return Outcome.Done($"Cerrada: {freed} MB de RAM en uso → 0.");
    }
}
