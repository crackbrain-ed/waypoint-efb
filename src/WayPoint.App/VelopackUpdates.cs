using System.Reflection;
using Velopack;
using GithubSource = Velopack.Sources.GithubSource;
using WayPoint.Core.Updates;

namespace WayPoint.App;

/// <summary>Updates from wayPoint's GitHub releases through Velopack. A public repository: no token.</summary>
internal sealed class VelopackUpdates : IUpdateSource
{
    public const string Releases = "https://github.com/crackbrain-ed/waypoint-efb";

    /// <summary>This program's version and build, from its own file.</summary>
    public static ProgramBuild ThisBuild()
    {
        var program = typeof(VelopackUpdates).Assembly;
        return ProgramBuild.Own(program.GetName().Version, program.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version);
    }

    private readonly UpdateManager? _manager;
    private UpdateInfo? _found;

    public VelopackUpdates(Action<string> log)
    {
        try { _manager = new UpdateManager(new GithubSource(Releases, null, false)); }
        catch (Exception e) { log($"Updates: Velopack could not start ({e.GetType().Name})."); }
    }

    public bool Installed => _manager?.IsInstalled == true;

    public async Task<string?> FindAsync(CancellationToken ct)
    {
        _found = await _manager!.CheckForUpdatesAsync().WaitAsync(ct);
        return _found?.TargetFullRelease.Version.ToString();
    }

    public Task DownloadAsync(CancellationToken ct) => _manager!.DownloadUpdatesAsync(_found!, null, ct);

    /// <summary>The updater waits for wayPoint to close the normal way, then puts the new version in and starts it.</summary>
    public void Apply() => _manager!.WaitExitThenApplyUpdates(_found?.TargetFullRelease, silent: false, restart: true);
}
