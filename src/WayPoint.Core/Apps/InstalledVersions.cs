using System.Threading.Channels;
using WayPoint.Core.Updates;

namespace WayPoint.Core.Apps;

/// <summary>
/// Holds the installed version of the apps on this PC. They are read with the first look for the list, whether that list can be
/// had or not, and again after every scan. From then on it is seen once a minute whether one of the files has changed, and only
/// such a one is read again. Nothing is read before the first look or while a flight is open, and all of it on a thread of its own.
/// </summary>
public sealed class InstalledVersions : IAsyncDisposable
{
    private sealed record Kept(AppVersionFile? File, string? Text, bool Failed = false);

    private readonly IAppVersions _files;
    private readonly IInstalledApps _apps;
    private readonly Func<AppVersionWays> _ways;
    private readonly Func<bool> _flightOpen;
    private readonly TimeProvider _time;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private ITimer? _timer;
    private Task _loop = Task.CompletedTask;
    private volatile bool _begun, _looked = true;
    private volatile IReadOnlyDictionary<string, string?> _all = new Dictionary<string, string?>();
    private volatile IReadOnlySet<string> _gone = new HashSet<string>();
    private IReadOnlyList<AppPlace> _places = [];
    private Dictionary<string, Kept> _kept = [];

    /// <param name="ways">Asked at the first look, not before: the table is made then.</param>
    public InstalledVersions(IAppVersions files, IInstalledApps apps, Func<AppVersionWays> ways, Func<bool> flightOpen, TimeProvider time, Action<string> log) =>
        (_files, _apps, _ways, _flightOpen, _time, _log) = (files, apps, ways, flightOpen, time, log);

    /// <summary>
    /// The installed text by the app's id, as it stands on the PC: nothing is taken off, and it may still not fit the app's pattern.
    /// Null for an app whose version could not be read. An app is missing until it was looked at.
    /// </summary>
    public IReadOnlyDictionary<string, string?> All => _all;

    /// <summary>The ids of the apps whose program was not there at the last look. One can still have a version: the uninstall list may name it.</summary>
    public IReadOnlySet<string> Gone => _gone;

    /// <summary><see cref="All"/> or <see cref="Gone"/> is another one than before. Raised on the thread of the readings.</summary>
    public event Action? Changed;

    public void Start()
    {
        _apps.Looked += Again;
        _loop = Task.Run(async () =>
        {
            try
            {
                await foreach (var _ in _wake.Reader.ReadAllAsync(_stop.Token)) await LookAsync(_stop.Token);
            }
            catch (OperationCanceledException) { }
        });
        _timer = _time.CreateTimer(_ =>
        {
            _begun = true;
            _wake.Writer.TryWrite(true);
        }, null, AppVersions.First, AppVersions.Again);
    }

    private void Again()
    {
        _looked = true;
        if (_begun) _wake.Writer.TryWrite(true);
    }

    /// <summary>One look. The loop alone calls it, one after the other.</summary>
    private async Task LookAsync(CancellationToken ct)
    {
        try
        {
            if (_flightOpen()) return;
            // Only the pages and a missing app make a scan: without one no app is known yet.
            if (!_apps.Scanned) await _apps.ScanAsync().WaitAsync(ct);
            if (_looked)
            {
                // First, so that a scan that ends meanwhile counts for the next look.
                _looked = false;
                _places = _apps.Places();
            }
            var ways = _ways();
            Dictionary<string, Kept> kept = [];
            HashSet<string> gone = [];
            foreach (var app in _places)
            {
                // One that opens meanwhile ends the look; the first minute after it goes on.
                if (_flightOpen()) return;
                ct.ThrowIfCancellationRequested();
                kept[app.Id] = Tried(app, ways.Find(app.Id));
                if (!_apps.IsThere(app.Program)) gone.Add(app.Id);
            }
            _kept = kept;
            var all = kept.ToDictionary(k => k.Key, k => k.Value.Text);
            if (all.Count == _all.Count && all.All(a => _all.TryGetValue(a.Key, out var before) && before == a.Value) && gone.SetEquals(_gone)) return;
            (_all, _gone) = (all, gone);
            Changed?.Invoke();
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested) { _log($"App versions: the installed ones were not read ({e.GetType().Name})."); }
    }

    /// <summary>What goes wrong with one app costs that app its version and no other one, and is logged once, not every minute.</summary>
    private Kept Tried(AppPlace app, AppVersionWay? way)
    {
        try { return Reading(app, way); }
        catch (Exception e)
        {
            if (!(_kept.TryGetValue(app.Id, out var before) && before.Failed)) _log($"App versions: an installed one was not read ({e.GetType().Name}).");
            return new(null, null, true);
        }
    }

    private Kept Reading(AppPlace app, AppVersionWay? way)
    {
        if (way is { Read: AppVersionRead.UninstallEntry }) return new(null, Entry(app.Known));
        if (_files.Find(way, app.Program) is not { } file) return new(null, null);
        if (_kept.TryGetValue(app.Id, out var before) && before.File == file) return before;
        try { return new(file, Plain(_files.Read(way, file))); }
        // Held by an update that is under way: read again at the next look.
        catch (IOException) { return new(null, null); }
    }

    /// <summary>The version of the app's entry in the uninstall list. Two entries that say different things say nothing.</summary>
    private string? Entry(KnownApp? app)
    {
        if (app is null) return null;
        var said = _apps.Records.Where(r => r.DisplayName is { } name && AppScan.Named(app, name)).Select(r => Plain(r.DisplayVersion)).Distinct().ToList();
        return said.Count == 1 ? said[0] : null;
    }

    /// <summary>A text without a number above 0 is no version, nor is a long one or one with signs no version has.</summary>
    private static string? Plain(string? text) =>
        text?.Trim() is { Length: > 0 and <= VersionPattern.MostText } plain && plain.All(c => c is >= ' ' and <= '~') && plain.Any(c => c is >= '1' and <= '9') ? plain : null;

    public async ValueTask DisposeAsync()
    {
        _apps.Looked -= Again;
        if (_timer is not null) await _timer.DisposeAsync();
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }
}
