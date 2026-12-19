namespace WayPoint.Core.Updates;

/// <summary>Where a newer wayPoint comes from. The app's own reads GitHub releases through Velopack; tests use a fake.</summary>
public interface IUpdateSource
{
    /// <summary>Installed by the installer. A zip or a dev build is not, and is never updated.</summary>
    bool Installed { get; }

    /// <summary>The newer version there is, or null when this one is the newest.</summary>
    Task<string?> FindAsync(CancellationToken ct);

    /// <summary>Fetches the version <see cref="FindAsync"/> found, ready for a restart.</summary>
    Task DownloadAsync(CancellationToken ct);

    /// <summary>Starts the updater, which waits for wayPoint to close, puts the new version in and starts it again.</summary>
    void Apply();
}

/// <summary>What Settings › About and the header say. <paramref name="Ready"/> is the version waiting for a restart.</summary>
public sealed record UpdateView(bool Installed, string? Ready);

/// <summary>
/// Looks for a newer wayPoint 60 s after the start and then every 6 h, never during a flight, and fetches it in the
/// background. It is put in only when the pilot restarts, and a restart is refused during a flight.
/// </summary>
public sealed class Updater(IUpdateSource source, Func<bool> flightOpen, TimeProvider time, Action<string> log) : IAsyncDisposable
{
    public static readonly TimeSpan First = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan Every = TimeSpan.FromHours(6);
    /// <summary>A look put off by a flight is tried again this much later.</summary>
    public static readonly TimeSpan AfterFlight = TimeSpan.FromMinutes(1);
    public const string FlightOpenReason = "wayPoint updates after the flight. Finish or cancel the flight first.";
    public const string NothingReadyReason = "No update is ready.";

    public enum Result { Restarting, FlightOpen, NothingReady }

    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;
    private UpdateView _view = new(source.Installed, null);

    /// <summary>Raised when the view changes: an update became ready.</summary>
    public event Action<UpdateView>? Changed;

    public UpdateView View => Volatile.Read(ref _view);

    public void Start()
    {
        if (!source.Installed)
        {
            log("Updates: not installed by the installer; updates come with the installer.");
            return;
        }
        _loop = Task.Run(async () =>
        {
            try
            {
                var wait = First;
                while (true)
                {
                    await Task.Delay(wait, time, _stop.Token);
                    wait = await LookAsync(_stop.Token) ? Every : AfterFlight;
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    /// <summary>One look: false when a flight put it off. A failed look waits for the next one.</summary>
    public async Task<bool> LookAsync(CancellationToken ct)
    {
        if (flightOpen()) return false;
        try
        {
            if (await source.FindAsync(ct) is not { } version) return true;
            if (View.Ready == version) return true;
            log($"Updates: version {version} found; fetching it.");
            await source.DownloadAsync(ct);
            Set(new(true, version));
            log($"Updates: version {version} is ready; it is put in at the next restart.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) { log($"Updates: the look failed ({e.GetType().Name}); tried again later."); }
        return true;
    }

    /// <summary>Restart to update: refused during a flight and when nothing is ready.</summary>
    /// <param name="exit">Closes wayPoint the normal way, after the updater was started.</param>
    public Result Restart(Action exit)
    {
        if (flightOpen()) return Result.FlightOpen;
        if (View.Ready is null) return Result.NothingReady;
        log($"Updates: restarting to put in version {View.Ready}.");
        source.Apply();
        exit();
        return Result.Restarting;
    }

    private void Set(UpdateView view)
    {
        Volatile.Write(ref _view, view);
        Changed?.Invoke(view);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }
}
