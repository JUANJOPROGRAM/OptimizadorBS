using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OptimizadorBS.App.Glass;
using OptimizadorBS.Core;

namespace OptimizadorBS.App.Views;

public sealed partial class SettingsView : UserControl
{
    private static readonly int[] RamValues = [2048, 3072, 4096, 6144, 8192];
    private static readonly (int W, int H)?[] Sizes = [null, (1280, 720), (1600, 900), (1920, 1080)];
    private static readonly string?[] Renderers = [null, "gl", "vlcn"];
    private static readonly string[] Themes = ["Default", "Light", "Dark"];
    private AppState _state = null!;
    private bool _filling = true;

    public SettingsView() => InitializeComponent();

    public static string RendererName(string? value) => value switch { "gl" => "OpenGL", "vlcn" => "Vulkan", "dx" => "DirectX", null => "—", _ => value };

    public void Attach(AppState state)
    {
        _state = state;
        Clarity.Value = state.Prefs.Clarity;
        Look.SelectedIndex = Math.Max(0, Array.IndexOf(Themes, state.Prefs.Theme));
        state.Changed += Fill;
    }

    private int ScreenFps => _state.Hardware is { RefreshHz: >= 100 } h ? Math.Min(h.RefreshHz - 3, 240) : 60;
    private int[] FpsValues => [60, 72, 90, 120, ScreenFps];

    private void Fill()
    {
        _filling = true;
        Preferences prefs = _state.Prefs;
        HardwareInfo hardware = _state.Hardware!;
        (Tune.IsOn, Power.IsOn, Gpu.IsOn, CloseIt.IsOn) = (prefs.TuneEmulator, prefs.Power, prefs.Gpu && hardware.HasDedicatedGpu, prefs.CloseEmulator);
        Gpu.Enabled = hardware.HasDedicatedGpu;
        GpuHint.Text = hardware.HasDedicatedGpu ? "Solo para BlueStacks." : "Este equipo no tiene gráfica dedicada.";
        Which.Text = _state.Selected?.Detected ?? "No encuentro BlueStacks en este equipo.";
        SafetyText.Visibility = hardware.MemoryIntegrityEnabled || hardware.HypervisorPresent ? Visibility.Visible : Visibility.Collapsed;
        SafetyText.Text = "Windows usa virtualización" + (hardware.MemoryIntegrityEnabled ? " e integridad de memoria" : "") +
            ". Puede restar algo de rendimiento, pero protege tu equipo: esta app no lo desactiva.";

        EmulatorProfile? profile = _state.Profile;
        Options.Visibility = Tune.IsOn && profile is not null ? Visibility.Visible : Visibility.Collapsed;
        if (profile is not null && _state.Selected?.Instance is { } instance)
        {
            bool modern = _state.Selected.Install.Generation == EmulatorGeneration.V5;
            Cpus.Maximum = Math.Clamp(hardware.LogicalCores, 2, 8);
            Cpus.Value = profile.Cpus ?? 2;
            CpusText.Text = Cpus.Value.ToString("0");
            Ram.SelectedIndex = Nearest(RamValues, profile.RamMb ?? 4096);
            Fps.SelectedIndex = Array.LastIndexOf(FpsValues, FpsValues[Nearest(FpsValues, profile.MaxFps ?? 60)]);
            Size.SelectedIndex = Math.Max(0, Array.FindIndex(Sizes, s => s?.H == profile.Height && s?.W == profile.Width));
            Render.SelectedIndex = Math.Max(0, Array.IndexOf(Renderers, profile.Renderer));
            Astc.IsOn = profile.HardwareAstc;
            RendererRow.Visibility = AstcRow.Visibility = modern ? Visibility.Visible : Visibility.Collapsed;
            // Vulkan solo donde BlueStacks dice que funciona.
            if (instance.VulkanSupported != (Render.Tabs.Count == 3))
                if (instance.VulkanSupported) Render.Tabs.Add(new GlassTab { Text = "Vulkan" }); else Render.Tabs.RemoveAt(2);
        }
        _filling = false;
    }

    private static int Nearest(int[] values, int value) => Array.IndexOf(values, values.MinBy(v => Math.Abs(v - value)));

    private void OnSwitch(object? sender, EventArgs e)
    {
        if (_filling) return;
        Preferences prefs = _state.Prefs;
        (prefs.TuneEmulator, prefs.Power, prefs.CloseEmulator) = (Tune.IsOn, Power.IsOn, CloseIt.IsOn);
        if (Gpu.Enabled) prefs.Gpu = Gpu.IsOn;
        Options.Visibility = Tune.IsOn && _state.Profile is not null ? Visibility.Visible : Visibility.Collapsed;
        prefs.Save();
        if (ReferenceEquals(sender, Astc)) SaveProfile();
    }

    private void OnCpus(object? sender, EventArgs e) => CpusText.Text = Cpus.Value.ToString("0");
    private void OnCommit(object? sender, EventArgs e) => SaveProfile();
    private void OnChoice(object? sender, EventArgs e) => SaveProfile();

    private void SaveProfile()
    {
        if (_filling || _state.Profile is null) return;
        var size = Sizes[Size.SelectedIndex];
        _state.SetProfile(new EmulatorProfile((int)Cpus.Value, RamValues[Ram.SelectedIndex], FpsValues[Fps.SelectedIndex],
            size?.W, size?.H, Renderers[Render.SelectedIndex], Astc.IsOn));
    }

    private void OnRecommended(object sender, RoutedEventArgs e)
    {
        _state.SetProfile(null);
        Fill();
    }

    private void OnLook(object? sender, EventArgs e) { if (!_filling) _state.SetTheme(Themes[Look.SelectedIndex]); }

    private void OnClarity(object? sender, EventArgs e) => GlassLevel.Clarity = Clarity.Value;

    private void OnClarityDone(object? sender, EventArgs e)
    {
        _state.Prefs.Clarity = Clarity.Value;
        _state.Prefs.Save();
    }
}
