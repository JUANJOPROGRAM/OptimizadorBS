using System.Diagnostics;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace OptimizadorBS.App.Glass;

/// <summary>Colores compartidos y plantilla vacía: el dibujo lo pone el cristal; el teclado y el lector de pantalla, el control real.</summary>
internal static class GlassKit
{
    public static Color Accent => GlassScene.Light ? Color.FromArgb(255, 0x00, 0x71, 0xE3) : Color.FromArgb(255, 0x0A, 0x84, 0xFF);
    public static readonly Brush KnobEdge = new SolidColorBrush(Color.FromArgb(0x1F, 0, 0, 0));

    public static Style Bare(string type) => (Style)XamlReader.Load($$"""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="{{type}}">
          <Setter Property="MinWidth" Value="0" /><Setter Property="MinHeight" Value="0" />
          <Setter Property="HorizontalAlignment" Value="Stretch" /><Setter Property="VerticalAlignment" Value="Stretch" />
          <Setter Property="UseSystemFocusVisuals" Value="True" />
          <Setter Property="Template"><Setter.Value>
            <ControlTemplate TargetType="{{type}}">
              <Grid Background="Transparent"><ContentPresenter Content="{TemplateBinding Content}" HorizontalAlignment="Center" VerticalAlignment="Center" /></Grid>
            </ControlTemplate>
          </Setter.Value></Setter>
        </Style>
        """);

    public static bool Animations => new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
}

/// <summary>Reloj de fotogramas que solo corre mientras algo se mueve: en reposo no gasta nada.</summary>
internal sealed class FrameLoop(Func<double, bool> step)
{
    private bool _running;
    private long _last;

    public void Run()
    {
        if (_running) return;
        _running = true;
        _last = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnFrame;
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, object e)
    {
        long now = Stopwatch.GetTimestamp();
        double seconds = (now - _last) / (double)Stopwatch.Frequency;
        _last = now;
        if (step(seconds)) Stop();
    }
}

/// <summary>Botón de cristal con tinte opcional.</summary>
public sealed partial class GlassButton : LiquidGlass
{
    private readonly Border _tint = new() { IsHitTestVisible = false };
    private readonly Button _button = new() { Style = GlassKit.Bare("Button") };
    private readonly TextBlock _icon = new() { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly TextBlock _text = new() { FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _stack = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(18, 0, 18, 0) };
    private readonly ScaleTransform _scale = new();
    private readonly Spring _press = new(0);
    private readonly FrameLoop _loop;
    private bool _down, _over;

    public event RoutedEventHandler? Click;

    public GlassButton()
    {
        Height = 36;
        Radius = 18;
        Edge = 16;
        Bend = 26;
        _stack.Children.Add(_icon);
        _stack.Children.Add(_text);
        _button.Content = _stack;
        Children.Add(_tint);
        Children.Add(_button);
        RenderTransform = _scale;
        RenderTransformOrigin = new Point(0.5, 0.5);
        TextSize = 14;
        _loop = new FrameLoop(Step);
        _button.Click += (_, e) => Click?.Invoke(this, e);
        _button.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => Set(true, _over)), true);
        _button.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => Set(false, _over)), true);
        _button.PointerEntered += (_, _) => Set(_down, true);
        _button.PointerExited += (_, _) => Set(false, false);
        _button.PointerCaptureLost += (_, _) => Set(false, _over);
        SizeChanged += (_, _) => Paint();
        Loaded += (_, _) => { GlassScene.ThemeChanged += Paint; Paint(); };
        Unloaded += (_, _) => { GlassScene.ThemeChanged -= Paint; _loop.Stop(); };
    }

    public string Text { get => _text.Text; set { _text.Text = value; AutomationProperties.SetName(_button, value); } }
    public string Icon { get => _icon.Text; set { _icon.Text = value; _icon.Visibility = value.Length == 0 ? Visibility.Collapsed : Visibility.Visible; } }
    public double TextSize { get => _text.FontSize; set { _text.FontSize = value; _icon.FontSize = value + 3; } }
    public double IconSize { get => _icon.FontSize; set => _icon.FontSize = value; }
    public Orientation Layout { get => _stack.Orientation; set => _stack.Orientation = value; }


    /// <summary>La acción principal: azul y con texto blanco.</summary>
    public bool Primary { get => _primary; set { _primary = value; Paint(); } }
    private bool _primary;

    public bool Enabled { get => _button.IsEnabled; set { _button.IsEnabled = value; Opacity = value ? 1 : 0.45; } }

    private void Set(bool down, bool over)
    {
        (_down, _over) = (down, over);
        Paint();
        _loop.Run();
    }

    private bool Step(double seconds)
    {
        double target = _down ? 1 : 0;
        bool done = true;
        if (GlassKit.Animations) done = _press.Step(target, seconds, 420, 0.55); else _press.Snap(target);
        _scale.ScaleX = _scale.ScaleY = 1 - 0.045 * _press.Value;
        return done;
    }

    private void Paint()
    {
        _tint.CornerRadius = new CornerRadius(Math.Min(Radius, Math.Min(ActualWidth, ActualHeight) / 2));
        double light = _down ? 0.16 : _over ? 0.08 : 0;
        _text.Foreground = _icon.Foreground = new SolidColorBrush(Primary ? Colors.White : GlassScene.Ink);
        Color fill = GlassScene.Fill;
        // Sobre blanco se oscurece al pasar por encima; sobre negro se aclara.
        byte shade = (byte)(GlassScene.Light && !Primary ? 0 : 255);
        _tint.Background = new SolidColorBrush(Primary
            ? Color.FromArgb(255, (byte)(255 * light * 0.5), (byte)(0x71 + (255 - 0x71) * light * 0.5), (byte)(0xE3 + (255 - 0xE3) * light * 0.5))
            : Color.FromArgb((byte)(fill.A * 0.7 + 255 * light * 0.6), (byte)(fill.R + (shade - fill.R) * light), (byte)(fill.G + (shade - fill.G) * light), (byte)(fill.B + (shade - fill.B) * light)));
    }
}

/// <summary>Interruptor: la pista es un panel de cristal y el botón se vuelve gota al tocarlo.</summary>
public sealed partial class GlassToggle : Grid
{
    private const double W = 48, H = 26, KnobW = 26, KnobH = 20, Pad = 3, Space = 18;
    private readonly LiquidGlass _track = new() { Radius = H / 2, Edge = 12, Bend = 16, Width = W, Height = H };
    private readonly Border _off = new() { CornerRadius = new CornerRadius(H / 2), IsHitTestVisible = false };
    private readonly Border _on = new() { CornerRadius = new CornerRadius(H / 2), Background = new SolidColorBrush(Color.FromArgb(255, 0x30, 0xD1, 0x58)), IsHitTestVisible = false };
    private readonly TranslateTransform _move = new();
    private readonly Border _knob;
    private readonly Canvas _stage = new() { IsHitTestVisible = false };
    private readonly ToggleButton _button = new() { Style = GlassKit.Bare("ToggleButton") };
    private readonly Spring _position = new(0);
    private readonly Spring _lift = new(0);
    private readonly FrameLoop _loop;
    private LensLayer? _drop;
    private Pointer? _pointer;
    private bool _pressed, _dragging, _quiet;
    private double _pressX, _finger;

    public event EventHandler? Toggled;

    public GlassToggle()
    {
        (Width, Height) = (W, H);
        _knob = new Border { Width = KnobW, Height = KnobH, CornerRadius = new CornerRadius(KnobH / 2), Background = new SolidColorBrush(Colors.White), BorderBrush = GlassKit.KnobEdge, BorderThickness = new Thickness(0.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _move, IsHitTestVisible = false };
        _track.Children.Add(_off);
        _track.Children.Add(_on);
        foreach (UIElement part in new UIElement[] { _track, _knob, _stage, _button }) Children.Add(part);
        _button.CornerRadius = new CornerRadius(H / 2);
        _loop = new FrameLoop(Step);
        ManipulationMode = ManipulationModes.None;
        _button.Checked += (_, _) => Changed();
        _button.Unchecked += (_, _) => Changed();
        Loaded += (_, _) => { GlassScene.ThemeChanged += Rebuild; Rebuild(); _position.Snap(IsOn ? 1 : 0); Draw(); };
        Unloaded += (_, _) => { GlassScene.ThemeChanged -= Rebuild; _pressed = _dragging = false; _loop.Stop(); };
        AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (!Enabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            (_pointer, _pressed, _pressX) = (e.Pointer, true, e.GetCurrentPoint(this).Position.X);
            _loop.Run();
        }), true);
        AddHandler(PointerMovedEvent, new PointerEventHandler((_, e) =>
        {
            if (!_pressed) return;
            double x = e.GetCurrentPoint(this).Position.X;
            _finger = Math.Clamp((x - Pad - KnobW / 2) / (W - 2 * Pad - KnobW), 0, 1);
            if (_dragging || Math.Abs(x - _pressX) < 5) return;
            _dragging = true;
            CapturePointer(_pointer); // el botón pierde el puntero y no cuenta además como clic
        }), true);
        AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => Release(false)), true);
        PointerCaptureLost += (_, e) => { if (ReferenceEquals(e.OriginalSource, this)) Release(true); };
        _button.PointerExited += (_, _) => { if (!_dragging) { _pressed = false; _loop.Run(); } };
    }

    public bool IsOn { get => _button.IsChecked == true; set { if (value == IsOn) return; _quiet = true; _button.IsChecked = value; _quiet = false; } }
    public string Label { get => AutomationProperties.GetName(_button); set => AutomationProperties.SetName(_button, value); }
    public bool Enabled { get => _button.IsEnabled; set { _button.IsEnabled = value; Opacity = value ? 1 : 0.4; } }

    private void Changed()
    {
        if (IsLoaded) _loop.Run(); else _position.Snap(IsOn ? 1 : 0);
        if (!_quiet) Toggled?.Invoke(this, EventArgs.Empty);
    }

    private void Release(bool cancel)
    {
        if (!_pressed) return;
        bool dragged = _dragging;
        _pressed = _dragging = false;
        if (dragged)
        {
            ReleasePointerCaptures();
            if (!cancel) _button.IsChecked = _finger > 0.5;
        }
        _loop.Run();
    }

    private void Rebuild()
    {
        _stage.Children.Clear();
        _off.Background = new SolidColorBrush(GlassScene.Fill);
        _drop = LiquidGlass.Allowed ? new LensLayer(false, () => GlassScene.Card, _track) : null;
        if (_drop is not null) _stage.Children.Add(_drop);
    }

    private bool Step(double seconds)
    {
        double target = _dragging ? _finger : IsOn ? 1 : 0;
        bool still = !GlassKit.Animations;
        if (still) _position.Snap(target);
        bool arrived = still || _position.Step(target, seconds, _dragging ? 2000 : 420, _dragging ? 0.9 : 0.72);
        bool up = _pressed || (!still && Math.Abs(_position.Value - target) > 0.06);
        bool settled = _lift.Step(up ? 1 : 0, seconds, 520, still ? 1 : 0.6);
        Draw();
        return arrived && settled && !_pressed;
    }

    private void Draw()
    {
        double shown = _drop is null ? 0 : Math.Clamp(_lift.Value, 0, 1);
        double at = Pad + (W - 2 * Pad - KnobW) * _position.Value;
        _on.Opacity = Math.Clamp(_position.Value, 0, 1);
        _move.X = at;
        _knob.Opacity = 1 - 0.85 * shown;
        if (_drop is null) return;
        _drop.Opacity = shown > 0.01 ? Math.Min(shown / 0.3, 1) : 0;
        if (shown <= 0.01) return;
        GlassCapture.Of(_track).Invalidate(); // el verde cambia sin recolocar nada
        double stretch = Math.Min(Math.Abs(_position.Velocity) * 0.02, 0.2);
        double w = (KnobW + 8 * shown) * (1 + stretch), h = (KnobH + 10 * shown) * (1 - stretch * 0.45);
        Canvas.SetLeft(_drop, -Space);
        Canvas.SetTop(_drop, -Space);
        _drop.Look(this, new Rect(-Space, -Space, W + 2 * Space, H + 2 * Space));
        _drop.Shape(new Vector2((float)(Space + at + KnobW / 2), (float)(Space + H / 2)), new Vector2((float)w / 2, (float)h / 2), h / 2, 11, 13 * shown, 0.42, magnify: 0.12 * shown);
    }
}

/// <summary>Deslizador: pista de cristal y mando que se vuelve gota al arrastrarlo. Debajo hay un Slider real.</summary>
public sealed partial class GlassSlider : Grid
{
    private const double H = 34, KnobW = 28, KnobH = 18, TrackH = 6, Space = 18;
    private readonly LiquidGlass _track = new() { Height = TrackH, Radius = TrackH / 2, Edge = 3, Bend = 4, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _rest = new() { CornerRadius = new CornerRadius(TrackH / 2), IsHitTestVisible = false };
    private readonly Border _fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(TrackH / 2), IsHitTestVisible = false };
    private readonly TranslateTransform _move = new();
    private readonly Border _knob;
    private readonly Border _focus = new() { BorderBrush = new SolidColorBrush(GlassKit.Accent), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(H / 2), Opacity = 0, IsHitTestVisible = false };
    private readonly Canvas _stage = new() { IsHitTestVisible = false };
    private readonly Slider _slider = new() { Opacity = 0, VerticalAlignment = VerticalAlignment.Center, IsThumbToolTipEnabled = false };
    private readonly Spring _position = new(0);
    private readonly Spring _lift = new(0);
    private readonly FrameLoop _loop;
    private LensLayer? _drop;
    private bool _pressed, _quiet;

    public event EventHandler? ValueChanged;
    /// <summary>Al soltar o usar el teclado: momento de guardar.</summary>
    public event EventHandler? Committed;

    public GlassSlider()
    {
        Height = H;
        _knob = new Border { Width = KnobW, Height = KnobH, CornerRadius = new CornerRadius(KnobH / 2), Background = new SolidColorBrush(Colors.White), BorderBrush = GlassKit.KnobEdge, BorderThickness = new Thickness(0.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _move, IsHitTestVisible = false };
        _track.Children.Add(_rest);
        _track.Children.Add(_fill);
        foreach (UIElement part in new UIElement[] { _focus, _track, _knob, _stage, _slider }) Children.Add(part);
        _loop = new FrameLoop(Step);
        _slider.ValueChanged += (_, _) =>
        {
            if (!IsLoaded) return; // Minimum y Maximum también mueven el valor al crearse
            _loop.Run();
            if (!_quiet) ValueChanged?.Invoke(this, EventArgs.Empty);
        };
        _slider.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => { _pressed = true; _loop.Run(); }), true);
        _slider.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => Up()), true);
        _slider.PointerCaptureLost += (_, _) => Up();
        _slider.KeyUp += (_, _) => Committed?.Invoke(this, EventArgs.Empty);
        _slider.GotFocus += (_, _) => _focus.Opacity = _slider.FocusState == FocusState.Keyboard ? 1 : 0;
        _slider.LostFocus += (_, _) => _focus.Opacity = 0;
        SizeChanged += (_, _) => { _position.Snap(Fraction); Draw(); };
        Loaded += (_, _) => { GlassScene.ThemeChanged += Rebuild; Rebuild(); _position.Snap(Fraction); Draw(); };
        Unloaded += (_, _) => { GlassScene.ThemeChanged -= Rebuild; _pressed = false; _loop.Stop(); };
    }

    public double Minimum { get => _slider.Minimum; set => _slider.Minimum = value; }
    public double Maximum { get => _slider.Maximum; set => _slider.Maximum = value; }
    public double Step1 { get => _slider.StepFrequency; set => _slider.StepFrequency = _slider.SmallChange = value; }
    public double Value { get => _slider.Value; set { _quiet = true; _slider.Value = value; _quiet = false; } }
    public string Label { get => AutomationProperties.GetName(_slider); set => AutomationProperties.SetName(_slider, value); }

    private double Fraction => Maximum > Minimum ? (Value - Minimum) / (Maximum - Minimum) : 0;

    private void Up()
    {
        if (!_pressed) return;
        _pressed = false;
        _loop.Run();
        Committed?.Invoke(this, EventArgs.Empty);
    }

    private void Rebuild()
    {
        _stage.Children.Clear();
        _rest.Background = new SolidColorBrush(GlassScene.Fill);
        _fill.Background = new SolidColorBrush(GlassKit.Accent);
        _drop = LiquidGlass.Allowed ? new LensLayer(false, () => GlassScene.Card, _track) : null;
        if (_drop is not null) _stage.Children.Add(_drop);
    }

    private bool Step(double seconds)
    {
        bool still = !GlassKit.Animations;
        if (still) _position.Snap(Fraction);
        bool arrived = still || _position.Step(Fraction, seconds, 2000, 0.9);
        bool settled = _lift.Step(_pressed ? 1 : 0, seconds, 520, still ? 1 : 0.6);
        Draw();
        return arrived && settled;
    }

    private void Draw()
    {
        if (ActualWidth <= KnobW) return;
        double shown = _drop is null ? 0 : Math.Clamp(_lift.Value, 0, 1);
        double at = (ActualWidth - KnobW) * Math.Clamp(_position.Value, 0, 1);
        _fill.Width = at + KnobW / 2;
        _move.X = at;
        _knob.Opacity = 1 - 0.85 * shown;
        if (_drop is null) return;
        _drop.Opacity = shown > 0.01 ? Math.Min(shown / 0.3, 1) : 0;
        if (shown <= 0.01) return;
        double w = KnobW + 10 * shown, h = KnobH + 10 * shown;
        Canvas.SetLeft(_drop, -Space);
        Canvas.SetTop(_drop, -Space);
        _drop.Look(this, new Rect(-Space, -Space, ActualWidth + 2 * Space, H + 2 * Space));
        _drop.Shape(new Vector2((float)(Space + at + KnobW / 2), (float)(Space + H / 2)), new Vector2((float)w / 2, (float)h / 2), h / 2, 11, 13 * shown, 0.42, magnify: 0.12 * shown);
    }
}
