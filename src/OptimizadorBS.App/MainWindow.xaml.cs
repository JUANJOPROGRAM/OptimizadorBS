using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OptimizadorBS.App.Glass;
using Windows.Graphics;

namespace OptimizadorBS.App;

public sealed partial class MainWindow : Window
{
    private readonly AppState _state = new();
    private double _scale;

    public MainWindow()
    {
        InitializeComponent();
        ApplyTheme();
        _state.ThemeChanged += ApplyTheme;
        Root.ActualThemeChanged += (_, _) => DispatcherQueue.TryEnqueue(PaintTheme);
        GlassScene.Default = Backdrop;
        GlassCapture.Of(Backdrop).Static = true;
        GlassLevel.Clarity = _state.Prefs.Clarity;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleArea);
        string icon = Path.Combine(AppContext.BaseDirectory, "Assets", "icono.ico");
        if (File.Exists(icon)) AppWindow.SetIcon(icon);

        Home.Attach(_state);
        Settings.Attach(_state);
        Processes.Attach(_state);
        About.Attach(_state);
        Root.Loaded += async (_, _) =>
        {
            Fit();
            PaintTheme();
            _scale = Root.XamlRoot.RasterizationScale;
            Root.XamlRoot.Changed += (_, _) =>
            {
                if (_scale == Root.XamlRoot.RasterizationScale) return;
                _scale = Root.XamlRoot.RasterizationScale;
                GlassCapture.Of(Backdrop).Invalidate();
            };
            await _state.RefreshAsync();
            await About.CheckAtStartAsync();
        };
        AppWindow.Closing += (_, e) =>
        {
            if (!_state.Busy) return;
            e.Cancel = true; // cerrar a mitad dejaría cambios sin terminar
            Home.SayBusy();
        };
    }

    private void ApplyTheme() => Root.RequestedTheme = Enum.TryParse(_state.Prefs.Theme, out ElementTheme theme) ? theme : ElementTheme.Default;

    private void PaintTheme()
    {
        bool light = Root.ActualTheme == ElementTheme.Light;
        AppWindow.TitleBar.PreferredTheme = light ? TitleBarTheme.Light : TitleBarTheme.Dark;
        GlassScene.Light = light;
        GlassCapture.Of(Backdrop).Invalidate();
    }

    private void Fit()
    {
        double scale = Root.XamlRoot.RasterizationScale;
        RectInt32 area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min((int)(1000 * scale), area.Width), height = Math.Min((int)(720 * scale), area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        if (AppWindow.Presenter is OverlappedPresenter window)
        {
            window.PreferredMinimumWidth = Math.Min((int)(860 * scale), area.Width);
            window.PreferredMinimumHeight = Math.Min((int)(600 * scale), area.Height);
        }
    }

    private void OnNav(object sender, RoutedEventArgs e)
    {
        if (About is null) return; // aún se está creando la ventana
        (RadioButton Nav, UIElement Page)[] pages = [(NavHome, Home), (NavProcesses, Processes), (NavSettings, Settings), (NavAbout, About)];
        foreach (var (nav, page) in pages) page.Visibility = ReferenceEquals(nav, sender) ? Visibility.Visible : Visibility.Collapsed;
    }
}
