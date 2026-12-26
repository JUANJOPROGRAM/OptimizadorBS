using System.Diagnostics;

namespace OptimizadorBS.Core;

internal sealed class WindowsCommands : ICommandRunner
{
    public (int ExitCode, string Output) Run(string fileName, params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, fileName))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"No se pudo ejecutar {fileName}.");
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(30_000))
        {
            process.Kill(); // es nuestro propio proceso hijo
            throw new TimeoutException($"{fileName} no respondió a tiempo.");
        }
        return (process.ExitCode, output.GetAwaiter().GetResult());
    }
}
