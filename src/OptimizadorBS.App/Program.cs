using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using OptimizadorBS.Core;
using Velopack;

namespace OptimizadorBS.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Copia con permisos de administrador: hace solo lo de su lista blanca y termina, sin ventana.
        if (AdminTasks.TryHandle(args, out int code)) return code;
        VelopackApp.Build().Run();

        using var single = new Mutex(true, "OptimizadorBS.UnaSolaVentana", out bool first);
        if (!first) return 0;

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(start =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
        return 0;
    }
}
