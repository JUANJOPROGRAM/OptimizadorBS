using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OptimizadorBS.Core;
using Windows.UI;

namespace OptimizadorBS.App.Views;

public sealed partial class HomeView : UserControl
{
    private readonly Dictionary<string, (TextBlock Icon, TextBlock Title, TextBlock Detail)> _rows = [];
    private AppState _state = null!;
    private bool _filling, _finished;
    private int _mhz;

    public HomeView() => InitializeComponent();

    public void Attach(AppState state)
    {
        _state = state;
        state.Changed += Fill;
        // Al volver de otra sección, el resumen refleja lo que se haya elegido allí.
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => { if (Visibility == Visibility.Visible && !_state.Busy && !_finished) Preview(); });
    }

    private void Fill()
    {
        _filling = true;
        Emulators.ItemsSource = _state.Targets;
        Emulators.SelectedItem = _state.Selected;
        Emulators.PlaceholderText = _state.Targets.Count == 0 ? "No encuentro BlueStacks 4 ni 5" : "";
        _filling = false;
        Detected.Text = _state.Selected is { } found ? "Detectado: " + found.Detected : "No detecto BlueStacks 4 ni 5 en este equipo.";
        ShowHardware();
        Enable(!_state.Busy);
        if (!_state.Busy && !_finished) Preview();
    }

    private void ShowHardware()
    {
        if (_state.Hardware is not { } h) return;
        string text = $"{h.CpuName.Trim()} · {h.PhysicalCores} núcleos\n{string.Join(" + ", h.Gpus)}\n{h.TotalRamMb / 1024.0:0} GB de RAM · pantalla a {h.RefreshHz} Hz";
        if (_mhz > 0) text += $"\nVelocidad medida: {_mhz / 1000.0:0.0} GHz";
        if (h.OnBattery) text += "\nEstás con batería: conecta el cargador para jugar.";
        Hardware.Text = text;
    }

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
        if (services.Length > 0) Row("p5", "\uE71A", "Detener servicios", services + ". Windows te pedirá permiso.");
        if (Steps.Children.Count == 0) Row("p0", "\uE946", "Nada seleccionado", "Elige algo en Emulador o en Programas.");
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
        return string.Join(" · ", parts);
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
        string failed = result.Failed > 0 ? $" {result.Failed} paso(s) no se pudieron hacer: míralos arriba." : "";
        Finished(result.Failed > 0 ? "Terminado con avisos" : "¡Listo para jugar!",
            $"{result.Done} pasos completados.{speed}{ram}{failed} Ya puedes cerrar el optimizador: los cambios se mantienen y así no gasta memoria.", _state.Selected is not null);
    });

    private void OnRestore(object sender, RoutedEventArgs e) => Work("Deshaciendo cambios…", async progress =>
    {
        OptimizationResult result = await _state.Optimizer.RestoreAsync(progress);
        await _state.RefreshAsync();
        Finished(result.Failed > 0 ? "Quedó algo sin deshacer" : "Todo como estaba",
            result.Failed > 0 ? "Revisa los avisos de arriba y vuelve a pulsar Deshacer." : "Los programas que se cerraron no se vuelven a abrir solos.", false);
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
    }

    private void Show(StepReport step)
    {
        (string icon, Color color) = step.State switch
        {
            StepState.Done => ("\uE73E", Color.FromArgb(255, 0x5B, 0xE5, 0x84)),
            StepState.Skipped => ("\uE738", Color.FromArgb(255, 0xFF, 0xD6, 0x5A)),
            StepState.Failed => ("\uE711", Color.FromArgb(255, 0xFF, 0x7B, 0x7B)),
            _ => ("\uE895", Colors.White),
        };
        Row(step.Id, icon, step.Title, step.Detail);
        _rows[step.Id].Icon.Foreground = new SolidColorBrush(color);
        Scroller.UpdateLayout();
        Scroller.ChangeView(null, Scroller.ScrollableHeight, null);
    }

    private void Row(string id, string icon, string title, string detail)
    {
        if (!_rows.TryGetValue(id, out var row))
        {
            row = (new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Margin = new Thickness(0, 3, 0, 0) },
                new TextBlock { FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Style = (Style)Application.Current.Resources["Hint"] });
            var line = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(20) }, new ColumnDefinition() } };
            var text = new StackPanel { Children = { row.Title, row.Detail } };
            Grid.SetColumn(text, 1);
            line.Children.Add(row.Icon);
            line.Children.Add(text);
            Steps.Children.Add(line);
            _rows[id] = row;
        }
        (row.Icon.Text, row.Title.Text, row.Detail.Text) = (icon, title, detail);
    }
}
