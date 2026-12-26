using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace OptimizadorBS.App.Views;

public sealed partial class ProcessesView : UserControl
{
    private AppState _state = null!;

    public ProcessesView() => InitializeComponent();

    public void Attach(AppState state)
    {
        _state = state;
        state.Changed += Fill;
    }

    private void Fill()
    {
        foreach (Panel list in new[] { Apps, Others, Services, OtherServices }) list.Children.Clear();
        foreach (var app in _state.Apps)
            Add(app.Recommended ? Apps : Others, app.Name, $"{app.RamMb} MB · {app.Reason}", _state.Wants(app), on => _state.Prefs.Apps[app.Id] = on);
        foreach (var service in _state.Services.Where(s => s.Running))
            Add(service.Recommended ? Services : OtherServices, service.DisplayName, service.Reason, _state.Wants(service), on => _state.Prefs.Services[service.Name] = on);
        if (Apps.Children.Count == 0) Empty(Apps, "Nada que cerrar: no hay ninguno abierto.");
        if (Others.Children.Count == 0) Empty(Others, "No hay más programas abiertos.");
        if (Services.Children.Count == 0) Empty(Services, "Ya están todos detenidos.");
        if (OtherServices.Children.Count == 0) Empty(OtherServices, "No hay ninguno en marcha.");
    }

    private void Add(Panel list, string name, string detail, bool on, Action<bool> save)
    {
        var box = new CheckBox
        {
            IsChecked = on,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 0, 0, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Children = { new TextBlock { Text = name, Style = (Style)Application.Current.Resources["Label"] }, new TextBlock { Text = detail, Style = (Style)Application.Current.Resources["Hint"] } } },
        };
        AutomationProperties.SetName(box, name);
        box.Click += (_, _) => { save(box.IsChecked == true); _state.Prefs.Save(); };
        HomeView.AddRow(list, box);
    }

    private static void Empty(Panel list, string text) => HomeView.AddRow(list, new TextBlock { Text = text, Style = (Style)Application.Current.Resources["Hint"], VerticalAlignment = VerticalAlignment.Center });

    private async void OnReload(object sender, RoutedEventArgs e)
    {
        if (_state.Busy) return;
        Reload.Enabled = false;
        try { await _state.RefreshAsync(); } finally { Reload.Enabled = true; }
    }
}
