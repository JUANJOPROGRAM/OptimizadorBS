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
        GlassScene.Default = Backdrop;
        GlassCapture.Of(Backdrop).Static = true;
        GlassLevel.Clarity = _state.Prefs.Clarity;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleArea);
        AppWindow.TitleBar.ButtonForegroundColor = Microsoft.UI.Colors.White;
        string icon = Path.Combine(AppContext.BaseDirectory, "Assets", "icono.ico");
        if (File.Exists(icon)) AppWindow.SetIcon(icon);

        Home.Attach(_state);
        Settings.Attach(_state);
        Processes.Attach(_state);
        About.Attach(_state);
        Root.Loaded += async (_, _) =>
        {
            Fit();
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

    private void Fit()
    {
        double scale = Root.XamlRoot.RasterizationScale;
        RectInt32 area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min((int)(1060 * scale), area.Width), height = Math.Min((int)(720 * scale), area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        if (AppWindow.Presenter is OverlappedPresenter window)
        {
            window.PreferredMinimumWidth = Math.Min((int)(900 * scale), area.Width);
            window.PreferredMinimumHeight = Math.Min((int)(600 * scale), area.Height);
        }
    }

    private void OnTab(object? sender, EventArgs e)
    {
        UIElement[] pages = [Home, Settings, Processes, About];
        for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == Bar.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
    }
}
