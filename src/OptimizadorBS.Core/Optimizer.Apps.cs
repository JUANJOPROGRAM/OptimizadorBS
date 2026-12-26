namespace OptimizadorBS.Core;

public sealed partial class Optimizer
{
    private List<ProcessEntry> Open(AppDefinition app) =>
        Matching(env.Processes.List().Where(p => p.CurrentSession), app);

    private OtherApp? FindOther(string id) =>
        OpenApps.Find(env.Processes.List(), env.Processes.Describe).FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Se pide el cierre como al pulsar la X. Si la ventana sigue ahí, puede estar preguntando si guardas: no se fuerza.
    /// Solo se termina lo que queda sin ninguna ventana.
    /// </summary>
    private Outcome Close(OtherApp app)
    {
        var freed = app.Processes.Sum(p => p.WorkingSet) >> 20;
        foreach (var p in app.Processes.Where(p => p.HasWindow)) env.Processes.CloseMainWindow(p.Id);
        WaitUntil(() => FindOther(app.Id) is not { HasWindow: true }, 6);
        // Un respiro para que termine de guardar lo suyo antes de mirar qué queda.
        var ids = app.Processes.Select(p => p.Id).ToHashSet();
        List<ProcessEntry> Left() => env.Processes.List().Where(p => ids.Contains(p.Id) && app.Processes.Any(a => a.Id == p.Id && a.Name == p.Name)).ToList();
        if (app.HasWindow) WaitUntil(() => Left().Count == 0, 3);
        var left = Left();
        if (left.Any(p => p.HasWindow)) return Outcome.Skipped("Sigue abierta: quizá te pide guardar. Ciérrala tú.");
        foreach (var p in left) env.Processes.Kill(p.Id);
        return WaitUntil(() => Left().Count == 0, 2)
            ? Outcome.Done($"Cerrada: {freed} MB de RAM en uso → 0.")
            : Outcome.Failed("No se pudo cerrar del todo.");
    }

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
