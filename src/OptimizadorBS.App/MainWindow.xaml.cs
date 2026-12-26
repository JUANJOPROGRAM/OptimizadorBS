using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using OptimizadorBS.App.Glass;
using Windows.Graphics;

namespace OptimizadorBS.App;

public sealed partial class MainWindow : Window
{
    private readonly AppState _state = new();
    private const double Folded = 64, Unfolded = 232, DesignWidth = 1000, DesignHeight = 720;
    private readonly Spring _side = new(0);
    private readonly FrameLoop _sideLoop;
    private double _scale;
    private bool _open, _dragging;
    private double _pull;

    public MainWindow()
    {
        InitializeComponent();
        ApplyTheme();
        _state.ThemeChanged += ApplyTheme;
        Root.ActualThemeChanged += (_, _) => DispatcherQueue.TryEnqueue(PaintTheme);
        GlassScene.Default = Backdrop;
        GlassCapture.Of(Backdrop).Static = true;
        GlassLevel.Clarity = _state.Prefs.Clarity;
        Side.Source = Scene;
        GlassCapture.Of(Scene).Static = true; // plegada no tapa nada: no hace falta copiar la ventana
        _sideLoop = new FrameLoop(StepSide);
        Root.SizeChanged += (_, _) => Resize();
        // Tocar el contenido recoge la barra, como cualquier panel que lo tapa.
        Scene.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => Open(false)), true);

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
            Fold.Focus(FocusState.Pointer); // el foco inicial, sin su recuadro: ya saldrá al usar el teclado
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
        GlassCapture.Of(Scene).Invalidate();
    }

    /// <summary>Al crecer la ventana crece todo: letra, controles y márgenes. A saltos, para no redibujar en cada píxel.</summary>
    private void Resize()
    {
        double fit = Math.Min(Root.ActualWidth / DesignWidth, Root.ActualHeight / DesignHeight);
        double zoom = Math.Clamp(Math.Floor(fit * 20) / 20, 1, 2.5);
        Zoom.ScaleX = Zoom.ScaleY = zoom;
        (Zoomed.Width, Zoomed.Height) = (Root.ActualWidth / zoom, Root.ActualHeight / zoom);
        TitleArea.Margin = new Thickness(100 * zoom, 0, 0, 0);
        GlassScene.Scale = zoom;
    }

    // ---- Barra lateral ----

    private void Open(bool open)
    {
        if (open == _open && !_dragging) return;
        _open = open;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Fold, open ? "Cerrar la barra lateral" : "Abrir la barra lateral");
        if (open) GlassCapture.Of(Scene).Invalidate();
        _sideLoop.Run();
    }

    private bool StepSide(double seconds)
    {
        double target = _dragging ? _pull : _open ? 1 : 0;
        bool done = true;
        if (GlassKit.Animations) done = _side.Step(target, seconds, _dragging ? 2000 : 380, _dragging ? 0.9 : 0.86); else _side.Snap(target);
        double at = Math.Clamp(_side.Value, 0, 1.03);
        Side.Width = Folded + (Unfolded - Folded) * at;
        SideShadow.Width = Side.Width - 4;
        SideShadow.Opacity = Math.Clamp(at * 3, 0, 1);
        double text = Math.Clamp((at - 0.45) / 0.5, 0, 1);
        foreach (TextBlock label in new[] { SideTitle, NavHomeText, NavProcessesText, NavSettingsText, NavAboutText }) label.Opacity = text;
        // Abierta y quieta sigue el contenido en vivo; mientras se mueve basta la última copia.
        if (done && !_dragging) GlassCapture.Of(Scene).Static = !_open;
        return done && !_dragging;
    }

    private void OnFold(object sender, RoutedEventArgs e) => Open(!_open);

    private void OnKey(object sender, KeyRoutedEventArgs e) { if (e.Key == Windows.System.VirtualKey.Escape) Open(false); }

    private void OnGripStart(object sender, ManipulationStartedRoutedEventArgs e)
    {
        (_dragging, _pull) = (true, _side.Value);
        GlassCapture.Of(Scene).Invalidate();
        _sideLoop.Run();
    }

    private void OnGrip(object sender, ManipulationDeltaRoutedEventArgs e) =>
        _pull = Math.Clamp(_pull + e.Delta.Translation.X / (Unfolded - Folded), 0, 1);

    private void OnGripEnd(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        double speed = e.Velocities.Linear.X; // un gesto rápido decide aunque sea corto
        Open(Math.Abs(speed) > 0.4 ? speed > 0 : _pull > 0.5);
        _dragging = false;
        _sideLoop.Run();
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
        Open(false);
        foreach (var (nav, page) in pages) page.Visibility = ReferenceEquals(nav, sender) ? Visibility.Visible : Visibility.Collapsed;
    }
}
