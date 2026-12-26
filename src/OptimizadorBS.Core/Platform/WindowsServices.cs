using System.ServiceProcess;

namespace OptimizadorBS.Core;

internal sealed class WindowsServices : IServiceControl
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public IReadOnlyList<ServiceEntry> List()
    {
        var result = new List<ServiceEntry>();
        foreach (var service in ServiceController.GetServices())
        {
            using (service)
            {
                // Solo interesa el catálogo; consultar dependientes de todos sería lento.
                if (!Catalog.IsCatalogService(service.ServiceName)) continue;
                if (Describe(service) is { } entry) result.Add(entry);
            }
        }
        return result;
    }

    public ServiceEntry? Get(string name)
    {
        using var service = new ServiceController(name);
        return Describe(service);
    }

    public void Stop(string name)
    {
        using var service = new ServiceController(name);
        service.Stop(stopDependentServices: false);
        service.WaitForStatus(ServiceControllerStatus.Stopped, Timeout);
    }

    public void Start(string name)
    {
        using var service = new ServiceController(name);
        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, Timeout);
    }

    private static ServiceEntry? Describe(ServiceController service)
    {
        try
        {
            var running = service.Status != ServiceControllerStatus.Stopped;
            var dependents = false;
            foreach (var dependent in service.DependentServices)
                using (dependent)
                    dependents |= dependent.Status != ServiceControllerStatus.Stopped;
            return new(service.ServiceName, service.DisplayName, running, dependents);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null; // no existe
        }
    }
}
