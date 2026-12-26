using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OptimizadorBS.Core;
using Windows.UI;

namespace OptimizadorBS.App.Views;

public sealed partial class HomeView : UserControl
{
    private readonly Dictionary<string, (TextBlock Icon, TextBlock Title, TextBlock Detail)> _rows = [];
    private readonly Dictionary<string, StepState> _states = [];
    private AppState _state = null!;
    private bool _filling, _finished;
    private int _mhz;

    public HomeView() => InitializeComponent();

    public void Attach(AppState state)
    {
        _state = state;
        Bar.Source = Content1;
        state.Changed += Fill;
        ActualThemeChanged += (_, _) => { foreach (string id in _states.Keys) Tone(id); };
        // Al volver de otra sección, el resumen refleja lo que se haya elegido allí.
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => { if (Visibility == Visibility.Visible && !_state.Busy && !_finished) Preview(); });
    }

    private void Fill()
    {
        _filling = true;
        Emulators.ItemsSource = _state.Targets;
        Emulators.SelectedItem = _state.Selected;
        Emulators.Visibility = _state.Targets.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _filling = false;
        Detected.Text = _state.Selected?.Install.DisplayName ?? "No encuentro BlueStacks";
        DetectedInfo.Text = _state.Selected is { } found ? char.ToUpper(found.Details[0]) + found.Details[1..] : "Instala BlueStacks 4 o 5. Mientras tanto se puede optimizar solo Windows.";
        ShowHardware();
        Enable(!_state.Busy);
        if (!_state.Busy && !_finished) Preview();
    }

    private void ShowHardware()
    {
        if (_state.Hardware is not { } h) return;
        Hardware.Children.Clear();
        Fact("Procesador", $"{h.CpuName.Trim()} · {h.PhysicalCores} núcleos");
        Fact("Gráfica", string.Join("\n", h.Gpus));
        Fact("Memoria", $"{h.TotalRamMb / 1024.0:0} GB");
        Fact("Pantalla", $"{h.RefreshHz} Hz");
        if (_mhz > 0) Fact("Velocidad medida", $"{_mhz / 1000.0:0.0} GHz");
        if (h.OnBattery) Fact("Batería", "Conecta el cargador para jugar.");
    }

    private void Fact(string name, string value)
    {
        var text = new TextBlock { Text = value, Style = (Style)Application.Current.Resources["Hint"], FontSize = 14, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var line = new Grid { ColumnSpacing = 24, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() } };
        line.Children.Add(new TextBlock { Text = name, Style = (Style)Application.Current.Resources["Label"] });
        Grid.SetColumn(text, 1);
        line.Children.Add(text);
        AddRow(Hardware, line);
    }

    /// <summary>Fila de una tarjeta, con su línea de separación si no es la primera.</summary>
    internal static void AddRow(Panel list, UIElement content) => list.Children.Add(new Border
    {
        Style = (Style)Application.Current.Resources[list.Children.Count == 0 ? "RowFirst" : "Row"],
        Child = content,
    });

    private void Enable(bool on)
    {
        bool ready = on && _state.Hardware is not null;
        Go.Enabled = Speed.Enabled = ready;
        Undo.Enabled = ready && _state.Optimizer.HasRestorePoint;
        Emulators.IsEnabled = on;
        Ring.IsActive = !on;
    }

    private void OnEmulator(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Emulators.SelectedItem is not Target target) return;
        _finished = false;
        _state.Select(target);
    }

    // ---- Resumen antes de empezar ----

    private void Preview()
    {
        Clear("Qué se va a hacer");
        if (_state.Hardware is null) return;
        OptimizationPlan plan = _state.Plan();
        if (plan.HighPerformancePower) Row("p1", "\uE945", "Activar el plan de alto rendimiento", "Suele ser lo que más se nota si la CPU va frenada.");
        if (plan.PreferDedicatedGpu) Row("p2", "\uE7F4", "Usar la gráfica dedicada", "Windows la elegirá siempre para BlueStacks.");
        if (plan.Profile is { } p && _state.Selected?.Instance is { } now) Row("p3", "\uE7FC", "Ajustar BlueStacks", Describe(p, now));
        else if (_state.Selected is null) Row("p3", "\uE7BA", "No encuentro BlueStacks", "Se optimizará solo Windows.");
        string apps = string.Join(", ", _state.Apps.Where(_state.Wants).Select(a => a.Name));
        if (apps.Length > 0) Row("p4", "\uE711", "Cerrar programas", apps);
        string services = string.Join(", ", _state.Services.Where(s => s.Running && _state.Wants(s)).Select(s => s.DisplayName));
        if (services.Length > 0) Row("p5", "\uE769", "Detener servicios", services + ". Windows te pedirá permiso.");
        if (Steps.Children.Count == 0) Row("p0", "\uE946", "Nada seleccionado", "Elige algo en Ajustes o en Programas.");
    }

    private static string Describe(EmulatorProfile p, EmulatorInstance now)
    {
        List<string> parts = [];
        void Add(string name, object? before, object? after) { if (after is not null) parts.Add(Equals(before, after) || before is null ? $"{name}: {after}" : $"{name}: {before} → {after}"); }
        Add("núcleos", now.Cpus, p.Cpus);
        Add("RAM (MB)", now.RamMb, p.RamMb);
        Add("FPS máximos", now.MaxFps, p.MaxFps);
        if (p.Width is not null) Add("resolución", $"{now.Width}×{now.Height}", $"{p.Width}×{p.Height}");
        if (p.Renderer is not null) Add("gráficos", SettingsView.RendererName(now.Renderer), SettingsView.RendererName(p.Renderer));
        if (p.HardwareAstc && now.AstcMode is not null) parts.Add("texturas por hardware");
        string text = string.Join(" · ", parts);
        return text.Length == 0 ? text : char.ToUpper(text[0]) + text[1..];
    }

    // ---- Acciones ----

    private void OnOptimize(object sender, RoutedEventArgs e) => Work("Optimizando…", async progress =>
    {
        // Lo que está abierto puede haber cambiado desde que se abrió la ventana.
        await _state.RefreshAsync();
        OptimizationPlan plan = _state.Plan();
        int before = await MeasureStep("cpu1", "Midiendo tu CPU", progress);
        OptimizationResult result = await _state.Optimizer.OptimizeAsync(plan, progress);
        int after = await MeasureStep("cpu2", "Comprobando el resultado", progress);
        string speed = before > 0 && after > before * 1.15 ? $" Tu CPU pasó de {before / 1000.0:0.0} a {after / 1000.0:0.0} GHz." : "";
        string ram = result.FreedRamMb > 50 ? $" Se liberaron {result.FreedRamMb} MB de RAM." : "";
        string failed = result.Failed > 0 ? $" {result.Failed} paso(s) no se pudieron hacer: míralos abajo." : "";
        Finished(result.Failed > 0 ? "Terminado con avisos" : "¡Listo para jugar!",
            $"{result.Done} pasos completados.{speed}{ram}{failed} Ya puedes cerrar el optimizador: los cambios se mantienen y así no gasta memoria.", _state.Selected is not null);
    });

    private void OnRestore(object sender, RoutedEventArgs e) => Work("Deshaciendo cambios…", async progress =>
    {
        OptimizationResult result = await _state.Optimizer.RestoreAsync(progress);
        await _state.RefreshAsync();
        Finished(result.Failed > 0 ? "Quedó algo sin deshacer" : "Todo como estaba",
            result.Failed > 0 ? "Revisa los avisos de abajo y vuelve a pulsar Deshacer." : "Los programas que se cerraron no se vuelven a abrir solos.", false);
    });

    private void OnMeasure(object sender, RoutedEventArgs e) => Work("Midiendo la CPU…", async progress =>
    {
        int mhz = await MeasureStep("cpu", "Midiendo tu CPU", progress);
        int nominal = _state.Hardware!.MaxClockMhz;
        bool slow = mhz > 0 && mhz < nominal * 0.8;
        Finished(mhz == 0 ? "No se pudo medir" : slow ? "Tu CPU va frenada" : "Tu CPU va bien",
            mhz == 0 ? "Windows no dio los datos de velocidad."
            : slow ? $"Va a {mhz / 1000.0:0.0} GHz y su base es {nominal / 1000.0:0.0} GHz. Pulsa Optimizar. Si sigue igual, revisa el cargador y el modo de rendimiento de tu portátil."
            : $"Va a {mhz / 1000.0:0.0} GHz con un núcleo cargado; su base es {nominal / 1000.0:0.0} GHz.", false);
    });

    private async Task<int> MeasureStep(string id, string title, IProgress<StepReport> progress)
    {
        progress.Report(new(id, title, "Un par de segundos…", StepState.Running));
        int mhz = await _state.Optimizer.MeasureCpuMhzAsync();
        if (mhz > 0) _mhz = mhz;
        progress.Report(new(id, title, mhz > 0 ? $"{mhz / 1000.0:0.0} GHz" : "Windows no dio el dato", mhz > 0 ? StepState.Done : StepState.Skipped));
        return mhz;
    }

    private async void Work(string heading, Func<IProgress<StepReport>, Task> job)
    {
        if (_state.Busy) return;
        _state.Busy = true;
        Enable(false);
        Clear(heading);
        try
        {
            await job(new Progress<StepReport>(Show));
        }
        catch (Exception error)
        {
            Finished("Algo salió mal", error.Message, false);
        }
        finally
        {
            _state.Busy = false;
            ShowHardware();
            Enable(true);
        }
    }

    public void SayBusy() => Heading.Text = "Espera a que termine…";

    private void Finished(string heading, string text, bool play)
    {
        _finished = true;
        Heading.Text = heading;
        FinishText.Text = text;
        Play.Visibility = play ? Visibility.Visible : Visibility.Collapsed;
        Finish.Visibility = Visibility.Visible;
        Go.Primary = !play; // solo una acción principal a la vez
        Scroller.UpdateLayout();
        Scroller.ChangeView(null, 0, null);
    }

    private void OnPlay(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_state.Selected is { } target) _state.Optimizer.LaunchEmulator(target.Install, target.Instance?.Id);
            Application.Current.Exit();
        }
        catch (Exception error)
        {
            FinishText.Text = "No se pudo abrir BlueStacks: " + error.Message;
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Application.Current.Exit();

    // ---- Lista de pasos ----

    private void Clear(string heading)
    {
        Heading.Text = heading;
        Finish.Visibility = Visibility.Collapsed;
        Steps.Children.Clear();
        _rows.Clear();
        _states.Clear();
        Go.Primary = true;
    }

    private void Show(StepReport step)
    {
        string icon = step.State switch { StepState.Done => "\uE73E", StepState.Skipped => "\uE738", StepState.Failed => "\uE711", _ => "\uE895" };
        bool added = !_rows.ContainsKey(step.Id);
        Row(step.Id, icon, step.Title, step.Detail);
        _states[step.Id] = step.State;
        Tone(step.Id);
        // A media altura: abajo lo taparía la barra.
        if (added) _rows[step.Id].Title.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5 });
    }

    private void Tone(string id)
    {
        bool light = ActualTheme == ElementTheme.Light;
        TextBlock icon = _rows[id].Icon;
        Color? color = _states[id] switch
        {
            StepState.Done => light ? Color.FromArgb(255, 0x24, 0x8A, 0x3D) : Color.FromArgb(255, 0x30, 0xD1, 0x58),
            StepState.Skipped => light ? Color.FromArgb(255, 0x9A, 0x67, 0x00) : Color.FromArgb(255, 0xFF, 0xD6, 0x0A),
            StepState.Failed => light ? Color.FromArgb(255, 0xD7, 0x00, 0x15) : Color.FromArgb(255, 0xFF, 0x69, 0x61),
            _ => null,
        };
        if (color is { } c) icon.Foreground = new SolidColorBrush(c); else icon.ClearValue(TextBlock.ForegroundProperty);
    }

    private void Row(string id, string icon, string title, string detail)
    {
        if (!_rows.TryGetValue(id, out var row))
        {
            row = (new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Margin = new Thickness(0, 3, 0, 0) },
                new TextBlock { Style = (Style)Application.Current.Resources["Label"] },
                new TextBlock { Style = (Style)Application.Current.Resources["Hint"] });
            var line = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(20) }, new ColumnDefinition() } };
            var text = new StackPanel { Children = { row.Title, row.Detail } };
            Grid.SetColumn(text, 1);
            line.Children.Add(row.Icon);
            line.Children.Add(text);
            AddRow(Steps, line);
            _rows[id] = row;
        }
        (row.Icon.Text, row.Title.Text, row.Detail.Text) = (icon, title, detail);
    }
}
