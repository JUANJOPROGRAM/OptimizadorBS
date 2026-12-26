using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OptimizadorBS.Core;

internal sealed class WindowsProcesses : IProcessControl
{
    public IReadOnlyList<ProcessEntry> List()
    {
        using var current = Process.GetCurrentProcess();
        var session = current.SessionId;
        var result = new List<ProcessEntry>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    result.Add(new(process.Id, process.ProcessName, PathOf(process.Id),
                        process.WorkingSet64, process.SessionId == session));
                }
                catch (InvalidOperationException) { } // terminó mientras se leía
            }
        }
        return result;
    }

    public void CloseMainWindow(int id) => OnProcess(id, p => p.CloseMainWindow());

    public void Kill(int id) => OnProcess(id, p => p.Kill());

    public void Start(string path, IReadOnlyList<string> args)
    {
        var info = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) ?? "" };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var _ = Process.Start(info);
    }

    private static void OnProcess(int id, Action<Process> action)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            action(process);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Ya no existe o no se puede tocar; quien llama comprueba después si sigue abierto.
        }
    }

    // Process.MainModule falla con procesos elevados; esta consulta limitada no.
    private static string? PathOf(int id)
    {
        var handle = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, id);
        if (handle == 0) return null;
        try
        {
            var buffer = new char[1024];
            var size = buffer.Length;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, size) : null;
        }
        finally { CloseHandle(handle); }
    }

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(int access, bool inherit, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(nint process, int flags, [Out] char[] path, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
