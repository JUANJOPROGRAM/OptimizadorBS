using Velopack;
using Velopack.Sources;

namespace OptimizadorBS.App;

/// <summary>Actualizaciones desde los lanzamientos de GitHub. Nunca instala nada sin que el usuario lo pulse.</summary>
public sealed class Updater
{
    public const string Repository = "https://github.com/JUANJOPROGRAM/OptimizadorBS";
    private readonly UpdateManager _manager = new(new GithubSource(Repository, null, false));
    private UpdateInfo? _found;

    public bool Installed => _manager.IsInstalled;
    public string Version => _manager.CurrentVersion?.ToString() ?? typeof(Updater).Assembly.GetName().Version!.ToString(3);

    /// <returns>La versión nueva, o null si ya es la última.</returns>
    public async Task<string?> CheckAsync()
    {
        if (!Installed) return null;
        _found = await _manager.CheckForUpdatesAsync();
        return _found?.TargetFullRelease.Version.ToString();
    }

    public async Task InstallAsync(Action<int> progress)
    {
        if (_found is null) return;
        await _manager.DownloadUpdatesAsync(_found, progress);
        _manager.ApplyUpdatesAndRestart(_found);
    }
}
