using System.Text.RegularExpressions;

namespace OptimizadorBS.Core;

internal sealed partial class PowerPlans(ICommandRunner commands)
{
    internal const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    private static readonly string[] Names = ["alto rendimiento", "high performance", "alto desempenho"];

    [GeneratedRegex(@"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();

    public string Active() => FirstGuid(Run("/getactivescheme"))
        ?? throw new InvalidOperationException("No se pudo leer el plan de energía actual.");

    public string FindOrCreateHighPerformance()
    {
        var plans = Run("/list").Split('\n')
            .Select(line => (Id: FirstGuid(line), Line: line))
            .Where(p => p.Id is not null).ToList();
        return plans.FirstOrDefault(p => p.Id == HighPerformance).Id
            ?? plans.FirstOrDefault(p => Names.Any(n => p.Line.Contains(n, StringComparison.OrdinalIgnoreCase))).Id
            ?? FirstGuid(Run("-duplicatescheme", HighPerformance))
            ?? throw new InvalidOperationException("No se pudo crear el plan de alto rendimiento.");
    }

    public void Activate(string id)
    {
        Run("/setactive", id);
        if (Active() != id.ToLowerInvariant())
            throw new InvalidOperationException("Windows no dejó activar el plan de energía.");
    }

    private string Run(params string[] args)
    {
        var (code, output) = commands.Run("powercfg.exe", args);
        return code == 0 ? output : throw new InvalidOperationException("powercfg no pudo completar la orden.");
    }

    private static string? FirstGuid(string text) =>
        GuidPattern().Match(text) is { Success: true } m ? m.Value.ToLowerInvariant() : null;
}
