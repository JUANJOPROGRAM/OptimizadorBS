using OptimizadorBS.Core;

namespace OptimizadorBS.Tests;

public class OpenAppsTests
{
    private static readonly string Files = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    [Fact]
    public void Lists_open_programs_grouped_and_never_recommends_them()
    {
        using var world = new World();
        world.Processes.Add("agent", $@"{Files}\LGHUB\agent.exe");
        world.Processes.Add("tray", $@"{Files}\LGHUB\tray\tray.exe");
        world.Processes.Add("editor", @"D:\Cosas\Editor\editor.exe", window: true);
        world.Processes.Add("OneDrive");

        var found = world.Optimizer.FindApps();

        Assert.Equal(["app:editor", "app:lghub", "onedrive"], found.Select(a => a.Id).Order());
        Assert.Equal(["onedrive"], found.Where(a => a.Recommended).Select(a => a.Id));
        Assert.Equal((2, 100), found.Where(a => a.Id == "app:lghub").Select(a => (a.ProcessCount, a.RamMb)).Single());
    }

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData(@"C:\Program Files\Perplexity\Comet\Application\comet.exe")]
    [InlineData(@"C:\Users\x\AppData\Local\Discord\app-1.0\Discord.exe")]
    [InlineData(@"C:\Program Files\WindowsApps\SpotifyAB.SpotifyMusic_1.3_x64__z\Spotify.exe")]
    [InlineData(@"C:\Program Files\BlueStacks_nxt\HD-Player.exe")]
    [InlineData(@"C:\Users\x\AppData\Local\OptimizadorBS\current\OptimizadorBS.exe")]
    [InlineData(@"C:\Program Files\AMD\CNext\CNext\Radeonsoftware.exe")]
    [InlineData(@"C:\Program Files\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA Overlay.exe")]
    [InlineData(@"C:\Program Files\Riot Vanguard\vgtray.exe")]
    [InlineData(@"C:\Program Files\AVG\Antivirus\AVGUI.exe")]
    [InlineData(@"C:\Windows\explorer.exe")]
    public void Never_offers_protected_programs(string path)
    {
        using var world = new World();
        world.Processes.Add(Path.GetFileNameWithoutExtension(path), path, window: true);
        Assert.Empty(world.Optimizer.FindApps());
    }

    [Theory]
    [InlineData(@"C:\Apps\Search\search.exe")]
    [InlineData(@"C:\Apps\Planet\planet.exe")]
    public void Short_words_do_not_protect_by_accident(string path) =>
        Assert.False(OpenApps.IsProtected(new(1, "x", path, 0, true)));

    [Fact]
    public void Ids_have_no_personal_paths_or_versions()
    {
        Assert.Equal("app:claude", OpenApps.IdOf($@"{Files}\WindowsApps\Claude_1.2.3_x64__abc\app\claude.exe"));
        Assert.Equal("app:drive", OpenApps.IdOf($@"{Files}\Google\Drive\1.0\x.exe"));
        Assert.Equal("app:microsoft vs code", OpenApps.IdOf($@"{Local}\Programs\Microsoft VS Code\Code.exe"));
    }

    [Fact]
    public async Task An_app_that_keeps_its_window_is_never_killed()
    {
        using var world = new World();
        world.Processes.Add("editor", @"D:\Cosas\Editor\editor.exe", window: true);

        var result = await world.Optimize(World.Plan(null, apps: ["app:editor"]));

        Assert.Equal(1, result.Skipped);
        Assert.Single(world.Processes.Closed);
        Assert.Empty(world.Processes.Killed);
    }

    [Fact]
    public async Task Closes_windows_politely_and_ends_what_stays_in_the_background()
    {
        using var world = new World();
        world.Processes.ObeysClose.Add("editor");
        world.Processes.Add("editor", @"D:\Cosas\Editor\editor.exe", window: true);
        world.Processes.Add("helper", @"D:\Cosas\Editor\helper.exe");

        var result = await world.Optimize(World.Plan(null, apps: ["app:editor", "app:discord"]));

        Assert.Equal((1, 1), (result.Done, result.Skipped));
        Assert.Single(world.Processes.Killed);
        Assert.Empty(world.Processes.Running);
    }

    [Fact]
    public void Critical_services_are_never_in_the_catalog()
    {
        foreach (var name in new[] { "WinDefend", "mpssvc", "wscsvc", "Audiosrv", "Dhcp", "Dnscache", "WlanSvc", "RpcSs", "vgc", "UsoSvc", "wuauserv", "HvHost", "vmcompute", "NVDisplay.ContainerLocalSystem", "LenovoVantageService" })
            Assert.False(Catalog.IsCatalogService(name), name);
    }
}
