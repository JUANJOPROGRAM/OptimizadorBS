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

#if DEBUG
        const string name = "OptimizadorBS.Desarrollo"; // puede abrirse junto a la instalada
#else
        const string name = "OptimizadorBS.UnaSolaVentana";
#endif
        using var single = new Mutex(true, name, out bool first);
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
