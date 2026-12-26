namespace OptimizadorBS.Core;

/// <summary>Resultado final de un paso.</summary>
internal readonly record struct Outcome(StepState State, string Detail)
{
    public static Outcome Done(string detail) => new(StepState.Done, detail);
    public static Outcome Skipped(string detail) => new(StepState.Skipped, detail);
    public static Outcome Failed(string detail) => new(StepState.Failed, detail);
}

/// <summary>Emite los avisos y cuenta los resultados.</summary>
internal sealed class Steps(IProgress<StepReport> progress, CancellationToken ct)
{
    private int done, skipped, failed;

    public void Start(string id, string title, string detail = "")
    {
        ct.ThrowIfCancellationRequested();
        progress.Report(new(id, title, detail, StepState.Running));
    }

    public void Finish(string id, string title, Outcome outcome)
    {
        if (outcome.State == StepState.Done) done++;
        else if (outcome.State == StepState.Skipped) skipped++;
        else failed++;
        progress.Report(new(id, title, outcome.Detail, outcome.State));
    }

    /// <summary>Un fallo se informa y no detiene los demás pasos.</summary>
    public void Run(string id, string title, Func<Outcome> action)
    {
        Start(id, title);
        Outcome outcome;
        try { outcome = action(); }
        catch (Exception e) when (e is not OperationCanceledException) { outcome = Outcome.Failed(Explain(e)); }
        Finish(id, title, outcome);
    }

    public OptimizationResult Result(int freedRamMb = 0) => new(done, skipped, failed, freedRamMb);

    public static string Explain(Exception e) => e switch
    {
        UnauthorizedAccessException or System.Security.SecurityException => "Windows no permitió el cambio (acceso denegado).",
        FileNotFoundException or DirectoryNotFoundException => "No se encontró el archivo.",
        IOException => "No se pudo leer o escribir el archivo; puede que otro programa lo esté usando.",
        InvalidOperationException or TimeoutException => e.Message,
        _ => $"Error inesperado: {e.Message}",
    };
}
