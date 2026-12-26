using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace OptimizadorBS.Core;

internal sealed class WindowsElevator(IRegistry registry, IServiceControl services) : IElevator
{
    public ElevationOutcome Run(IReadOnlyList<AdminOp> operations)
    {
        using (var identity = WindowsIdentity.GetCurrent())
        {
            if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            {
                AdminTasks.Execute(operations, registry, services, Environment.ProcessorCount);
                return ElevationOutcome.Completed;
            }
        }

        var path = Environment.ProcessPath;
        if (path is null) return ElevationOutcome.Failed;
        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        info.ArgumentList.Add(AdminTasks.Switch);
        info.ArgumentList.Add(AdminTasks.Encode(operations));
        try
        {
            using var process = Process.Start(info);
            if (process is null) return ElevationOutcome.Failed;
            return process.WaitForExit(180_000) ? ElevationOutcome.Completed : ElevationOutcome.Failed;
        }
        catch (Win32Exception e)
        {
            return e.NativeErrorCode == 1223 ? ElevationOutcome.Denied : ElevationOutcome.Failed;
        }
    }
}
