using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace OptimizadorBS.App.Views;

public sealed partial class AboutView : UserControl
{
    private AppState _state = null!;

    public AboutView() => InitializeComponent();

    public void Attach(AppState state)
    {
        _state = state;
        Version.Text = "Versión " + state.Updater.Version;
        Auto.IsOn = state.Prefs.CheckUpdates;
        Status.Text = state.Updater.Installed ? "Busca si hay una versión nueva." : "Copia sin instalar: para actualizar desde aquí, usa el instalador de GitHub.";
        Check.Enabled = state.Updater.Installed;
    }

    public Task CheckAtStartAsync() => _state.Prefs.CheckUpdates && _state.Updater.Installed ? CheckAsync() : Task.CompletedTask;

    private async void OnCheck(object sender, RoutedEventArgs e) => await CheckAsync();

    private async Task CheckAsync()
    {
        Check.Enabled = false;
        Status.Text = "Buscando…";
        try
        {
            string? version = await _state.Updater.CheckAsync();
            Status.Text = version is null ? "Tienes la última versión." : $"Hay una versión nueva: {version}";
            Install.Visibility = version is null ? Visibility.Collapsed : Visibility.Visible;
        }
        catch (Exception error)
        {
            Status.Text = "No se pudo buscar. Revisa tu conexión. " + error.Message;
        }
        finally
        {
            Check.Enabled = true;
        }
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        if (_state.Busy) { Status.Text = "Espera a que termine la optimización."; return; }
        Install.Enabled = Check.Enabled = false;
        _state.Busy = true;
        Progress.Visibility = Visibility.Visible;
        try
        {
            await _state.Updater.InstallAsync(done => DispatcherQueue.TryEnqueue(() => { Progress.Value = done; Status.Text = $"Descargando… {done} %"; }));
        }
        catch (Exception error)
        {
            Status.Text = "No se pudo actualizar: " + error.Message;
        }
        finally
        {
            _state.Busy = false;
            Progress.Visibility = Visibility.Collapsed;
            Install.Enabled = Check.Enabled = true;
        }
    }

    private void OnAuto(object? sender, EventArgs e)
    {
        _state.Prefs.CheckUpdates = Auto.IsOn;
        _state.Prefs.Save();
    }
}
