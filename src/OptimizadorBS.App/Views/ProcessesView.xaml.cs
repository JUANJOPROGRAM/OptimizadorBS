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
        Apps.Children.Clear();
        foreach (var app in _state.Apps)
            Add(Apps, app.Name, $"{app.RamMb} MB · {app.Reason}", _state.Wants(app), on => _state.Prefs.Apps[app.Id] = on);
        if (_state.Apps.Count == 0) Empty(Apps, "No hay ningún programa conocido que convenga cerrar.");
        Services.Children.Clear();
        foreach (var service in _state.Services.Where(s => s.Running).OrderByDescending(s => s.Recommended))
            Add(Services, service.DisplayName, service.Reason, _state.Wants(service), on => _state.Prefs.Services[service.Name] = on);
        if (Services.Children.Count == 0) Empty(Services, "No hay servicios que detener.");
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
