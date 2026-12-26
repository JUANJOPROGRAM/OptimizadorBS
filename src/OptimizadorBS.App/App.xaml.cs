using Microsoft.UI.Xaml;

namespace OptimizadorBS.App;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Log(e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception error)
        {
            Log(error);
            throw;
        }
    }

    /// <summary>Último fallo, para poder adjuntarlo al avisar de un problema.</summary>
    private static void Log(Exception error)
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OptimizadorBS");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "error.txt"), $"{DateTime.Now:s}\n{error}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* sin registro, nada más */ }
    }
}
