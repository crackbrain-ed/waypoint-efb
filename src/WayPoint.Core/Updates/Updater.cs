namespace WayPoint.Core.Updates;

/// <summary>Puts in a newer wayPoint. The app's own reads GitHub releases through Velopack; tests use a fake. Called only after the pilot's press.</summary>
public interface IUpdateSource
{
    /// <summary>Installed by the installer. A zip or a dev build is not, and is never updated from within.</summary>
    bool Installed { get; }

    /// <summary>The number of the newest package (tools/release/pack.ps1), or null when this one is the newest.</summary>
    Task<string?> FindAsync(CancellationToken ct);

    /// <summary>Fetches the version <see cref="FindAsync"/> found, ready for a restart.</summary>
    /// <param name="moved">Told of each part that came: true while more is waited for, false once the rest is this PC's own work.</param>
    Task DownloadAsync(Action<bool> moved, CancellationToken ct);

    /// <summary>Starts the updater, which waits for wayPoint to close, puts the new version in and starts it again.</summary>
    void Apply();
}

public enum UpdateState
{
    /// <summary>Nothing is known: not looked yet, or the last look was not answered.</summary>
    None,
    Latest,
    /// <summary>This one is newer than the published one.</summary>
    Ahead,
    Newer,
    Installing,
    /// <summary>Fetched, but a flight was opened meanwhile: put in at the pilot's next press.</summary>
    Ready,
}

/// <summary>What the prompt, Settings › About and the header say.</summary>
/// <param name="Version">The newer one's version, and its build.</param>
/// <param name="NewBuild">The same version as this one, built again.</param>
/// <param name="InApp">wayPoint can put it in by itself; else the pilot gets Setup.exe from the download page.</param>
/// <param name="Prompt">Not closed with Later. During a flight nobody shows it.</param>
/// <param name="Failed">The press did not work: the update could not be fetched.</param>
/// <param name="CheckedAt">When the published version was last read.</param>
/// <param name="CouldNotCheck">The pilot pressed Check now and there was no answer.</param>
public sealed record UpdateView(UpdateState State, string? Version = null, int? Build = null, bool NewBuild = false, bool InApp = false,
    bool Prompt = false, bool Failed = false, DateTimeOffset? CheckedAt = null, bool CouldNotCheck = false);

/// <summary>
/// Reads which wayPoint is the latest 60 s after the start, then every 6 h and when the pilot asks; by itself never
/// during a flight. Nothing is fetched or put in without a press, and that press is refused during a flight.
/// </summary>
/// <param name="latest">Null: nothing is read, as on the fake sim.</param>
/// <param name="held">Why GitHub may not be asked now; null: it may.</param>
public sealed class Updater(IUpdateSource source, ILatestSource? latest, ProgramBuild own, Func<bool> flightOpen, TimeProvider time, Action<string> log,
    Func<Outside.OutsideHold?>? held = null) : IAsyncDisposable
{
    public static readonly TimeSpan First = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan Every = TimeSpan.FromHours(6);
    /// <summary>A download ends when nothing came for this long, however slow it was before. The next look offers the update again.</summary>
    public static readonly TimeSpan Silent = TimeSpan.FromSeconds(60);
    /// <summary>A look put off by a flight is tried again this much later.</summary>
    public static readonly TimeSpan AfterFlight = TimeSpan.FromMinutes(1);
    /// <summary>An answer this young serves again: the limiter lets no second read through.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1);
    public const string FlightOpenReason = "wayPoint updates after the flight. Finish it, or end it on Fly, under More.";
    public const string NothingReadyReason = "No update is ready.";

    public enum Result { Started, FlightOpen, NothingReady }

    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly object _gate = new();
    private Task _loop = Task.CompletedTask, _install = Task.CompletedTask;
    private UpdateView _view = new(UpdateState.None);
    private ProgramBuild? _found, _closed;

    /// <summary>Raised when the view changes.</summary>
    public event Action<UpdateView>? Changed;

    public UpdateView View { get { lock (_gate) return _view; } }

    public void Start()
    {
        if (latest is null) return;
        _loop = Task.Run(async () =>
        {
            try
            {
                var wait = First;
                while (true)
                {
                    await Task.Delay(wait, time, _stop.Token);
                    wait = await LookAsync(false, _stop.Token) ? Every : AfterFlight;
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    /// <summary>The pilot pressed Check now.</summary>
    /// <returns>Null, or why GitHub can't be asked now and from when it can.</returns>
    public async Task<Outside.OutsideHold?> CheckAsync(CancellationToken ct)
    {
        // What is known stays known.
        if (!Young(View) && held?.Invoke() is { } hold) return hold;
        await LookAsync(true, ct);
        return View.CouldNotCheck ? held?.Invoke() : null;
    }

    private bool Young(UpdateView v) =>
        v.State != UpdateState.None && time.GetUtcNow() - v.CheckedAt is { } age && age >= TimeSpan.Zero && age < Fresh;

    /// <summary>One look: false when a flight put it off. One that fails by itself is silent and waits for the next.</summary>
    /// <param name="asked">The pilot pressed Check now.</param>
    public async Task<bool> LookAsync(bool asked, CancellationToken ct)
    {
        if (!asked && flightOpen()) return false;
        await _one.WaitAsync(ct);
        try
        {
            var before = View;
            if (Busy(before)) return true;
            if (Young(before)) return true;
            ProgramBuild? found = null;
            try { found = latest is null ? null : await latest.ReadAsync(ct); }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested) { log($"Updates: the look failed ({e.GetType().Name})."); }
            Change(v => Busy(v) ? v : found is null ? Unanswered(v, asked) : Judge(found));
        }
        finally { _one.Release(); }
        return true;
    }

    private static bool Busy(UpdateView v) => v.State is UpdateState.Installing or UpdateState.Ready;

    /// <summary>"The latest" stands only as long as the last look was answered; a newer one that was read is still out.</summary>
    private static UpdateView Unanswered(UpdateView v, bool asked) =>
        v with { State = v.State == UpdateState.Newer ? v.State : UpdateState.None, CouldNotCheck = asked };

    // Called under _gate.
    private UpdateView Judge(ProgramBuild found)
    {
        var now = time.GetUtcNow();
        var order = found.CompareTo(own);
        if (order <= 0) return new(order == 0 ? UpdateState.Latest : UpdateState.Ahead, CheckedAt: now);
        _found = found;
        return Named(new(UpdateState.Newer, InApp: source.Installed, Prompt: found.CompareTo(_closed) > 0, CheckedAt: now), found);
    }

    /// <summary>Closes the prompt until the next start, or until a still newer one is out.</summary>
    public void Later() => Change(v =>
    {
        if (v.State != UpdateState.Newer) return v;
        _closed = _found;
        return v with { Prompt = false };
    });

    /// <summary>Update and restart: fetches the newer version, puts it in and starts wayPoint again. The view says how it goes.</summary>
    /// <param name="exit">Closes wayPoint the normal way, after the updater was started.</param>
    public Result Install(Action exit)
    {
        if (flightOpen()) return Result.FlightOpen;
        lock (_gate)
        {
            var ready = _view.State == UpdateState.Ready;
            if (!ready && _view is not { State: UpdateState.Newer, InApp: true }) return Result.NothingReady;
            Change(v => v with { State = UpdateState.Installing, CouldNotCheck = false });
            _install = Task.Run(() => InstallAsync(ready, exit));
        }
        return Result.Started;
    }

    private async Task InstallAsync(bool ready, Action exit)
    {
        var ct = _stop.Token;
        try
        {
            if (!ready)
            {
                if (await source.FindAsync(ct).WaitAsync(Silent, time, ct) is not { } package)
                {
                    log("Updates: the newer version was not found to fetch.");
                    Change(Fail);
                    return;
                }
                // A newer one may be out since latest.json was read, and what is named is what is put in.
                if (ProgramBuild.OfPackage(package) is { } found)
                    Change(v => Named(v, _found = found));
                var told = View;
                log($"Updates: fetching version {told.Version} build {told.Build}.");
                await FetchAsync(ct);
            }
            ct.ThrowIfCancellationRequested();
            if (flightOpen())
            {
                log("Updates: fetched; a flight is open, so it waits.");
                Change(v => v with { State = UpdateState.Ready });
                return;
            }
            log("Updates: restarting to put it in.");
            source.Apply();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            log($"Updates: the update failed ({e.GetType().Name}).");
            Change(Fail);
            return;
        }
        exit();
    }

    /// <exception cref="TimeoutException">Nothing came for <see cref="Silent"/>.</exception>
    private async Task FetchAsync(CancellationToken ct)
    {
        var (last, waits) = (time.GetTimestamp(), true);
        var gate = new object();
        var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var fetching = source.DownloadAsync(more => { lock (gate) (last, waits) = (time.GetTimestamp(), more); }, stop.Token);
        // One that is ended here may fail later, when nobody waits for it.
        _ = fetching.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        for (var left = Silent; ;)
            try
            {
                await fetching.WaitAsync(left, time, ct);
                return;
            }
            catch (TimeoutException)
            {
                if (fetching.IsCompleted)
                {
                    await fetching;
                    return;
                }
                lock (gate) left = waits ? Silent - time.GetElapsedTime(last) : Silent;
                if (left > TimeSpan.Zero)
                {
                    left = TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds));
                    continue;
                }
                _ = stop.CancelAsync();
                throw;
            }
    }

    private UpdateView Named(UpdateView v, ProgramBuild found) =>
        v with { Version = found.Number.ToString(3), Build = found.Build, NewBuild = found.Number == own.Number };

    private static UpdateView Fail(UpdateView v) => v with { State = UpdateState.Newer, InApp = false, Failed = true, Prompt = true };

    private void Change(Func<UpdateView, UpdateView> to)
    {
        lock (_gate)
        {
            var view = to(_view);
            if (view == _view) return;
            _view = view;
            Changed?.Invoke(view);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        await _install;
        _stop.Dispose();
    }
}
