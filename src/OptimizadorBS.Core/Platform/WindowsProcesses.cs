using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OptimizadorBS.Core;

internal sealed class WindowsProcesses : IProcessControl
{
    public IReadOnlyList<ProcessEntry> List()
    {
        using var current = Process.GetCurrentProcess();
        var session = current.SessionId;
        var windows = WithWindow();
        var result = new List<ProcessEntry>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    result.Add(new(process.Id, process.ProcessName, PathOf(process.Id),
                        process.WorkingSet64, process.SessionId == session, windows.Contains(process.Id)));
                }
                catch (InvalidOperationException) { } // terminó mientras se leía
            }
        }
        return result;
    }

    public void CloseMainWindow(int id) => OnProcess(id, p => p.CloseMainWindow());

    public void Kill(int id) => OnProcess(id, p => p.Kill());

    public string? Describe(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).FileDescription; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Procesos con alguna ventana principal a la vista, también los de la Tienda, que viven dentro de otra.</summary>
    private static HashSet<int> WithWindow()
    {
        var result = new HashSet<int>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || GetWindow(window, 4 /* GW_OWNER */) != 0 || GetWindowTextLength(window) == 0) return true;
            GetWindowThreadProcessId(window, out var id);
            result.Add(id);
            EnumChildWindows(window, (child, _) =>
            {
                GetWindowThreadProcessId(child, out var inner);
                result.Add(inner);
                return true;
            }, 0);
            return true;
        }, 0);
        return result;
    }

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

    private delegate bool WindowCallback(nint window, nint data);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowCallback callback, nint data);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(nint parent, WindowCallback callback, nint data);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint command);

    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
    private static extern int GetWindowTextLength(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int processId);

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(int access, bool inherit, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(nint process, int flags, [Out] char[] path, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
