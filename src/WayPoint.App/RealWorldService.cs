using Microsoft.AspNetCore.Http;
using WayPoint.Core;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Plugins;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

public enum RealResult
{
    Ok, BadFormat, BadKey, Unreachable, NotSaved, NotRemoved, NoFlight, NoTwin, NotCompleted, Ceiling, RateLimited, DailyLimit,
    StoreUnavailable, Busy, SettingsUnread, NoKey, SetupChanged, NotInUse, PlanUnread,
}

/// <param name="WaitSeconds">For RateLimited and DailyLimit: how long until a call may be made.</param>
/// <param name="Words">For RateLimited: whose limit it is, and from when a call may be made.</param>
public readonly record struct RealOutcome(RealResult Result, int WaitSeconds = 0, string? Words = null)
{
    /// <summary>For NotInUse: the key of the source whose plugin it is.</summary>
    public string? Source { get; init; }
}

/// <summary>Where side work runs on the session's own thread: the worker's channel, or a test's direct call.</summary>
public interface ISessionCommands
{
    Task<T> Command<T>(Func<FlightSession, DateTimeOffset, T> run);

    /// <summary>For a look that may need a flight's plan: made again when plans were being read, after they are.</summary>
    Task<T> WithPlans<T>(Func<FlightSession, DateTimeOffset, T> look) => Command(look);
}

/// <summary>How side work reaches the flight store: as a command of the session, so its connection is used by one thread.</summary>
public sealed class WorkerRealStore(ISessionCommands worker, TimeProvider clock) : IRealStore
{
    public async Task<RealRead<T>> Use<T>(Func<IFlightStore, T> work)
    {
        try { return await worker.Command((s, now) => s.UseStore(work, clock.GetUtcNow())); }
        catch (OperationCanceledException) { return new RealRead<T>.NoAnswer(RealReason.StoreUnavailable); }
    }
}

/// <summary>
/// The real-world twin's side service: lookups and full summaries for the session, the account, the comparison, and the
/// purge of what may be kept for some days only, at start-up and hourly. It runs beside the session and reaches the store only through the worker.
/// </summary>
public sealed class RealWorldService(RealWorldCalls calls, TwinFinder finder, IRealStore store, ISessionCommands worker, SetupService setup,
    ISecretSlot keys, StoreBackup copies, TimeProvider system, Action<string> log) : IRealWorldJobs, IAsyncDisposable
{
    private static readonly TimeSpan RebuildAgain = TimeSpan.FromHours(24);
    private static readonly TimeSpan LookAtFlight = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan UsageFresh = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan SweepWindow = TimeSpan.FromDays(29);

    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly HashSet<string> _fulls = [];
    private readonly HashSet<string> _comparing = [];
    private readonly List<Task> _jobs = [];
    private Task _loop = Task.CompletedTask;
    private DateTimeOffset? _rebuildFailed, _copiesFailed;
    /// <summary>A flight is being recorded, as last seen: a copy being cleared is given up.</summary>
    private volatile bool _recording;
    private bool _swept;
    private CreditUsage? _usage;
    private int? _ledger;

    /// <summary>Purges once now, then every hour; a closed store or a purge that failed is tried again on the next hour.</summary>
    public void Start()
    {
        _loop = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
            try
            {
                do
                    try { await TickAsync(); }
                    // One bad hour must not end the clearing.
                    catch (Exception e) when (e is not OperationCanceledException) { log($"The hourly real-world step failed: {e.GetType().Name}"); }
                while (await timer.WaitForNextTickAsync(_stop.Token));
            }
            catch (OperationCanceledException) { }
        });
    }

    /// <summary>One hourly step: the purge, the flight file built anew if it still must be, the old copies of it cleared, and the sweep of full summaries once.</summary>
    public async Task TickAsync()
    {
        if (await PurgeOnceAsync() is not null)
        {
            await RebuildOnceAsync();
            await ClearCopiesAsync();
        }
        if (!_swept && await SweepFullAsync()) _swept = true;
    }

    /// <summary>How many raw rows and twins were cleared; null when the store could not do it (the next tick tries again).</summary>
    public async Task<int?> PurgeOnceAsync()
    {
        var now = system.GetUtcNow();
        if (await store.Use(s => s.PurgeReal(now)) is not RealRead<int>.Got got)
        {
            log("Real-world answers that are due could not be cleared; tried again in an hour.");
            return null;
        }
        if (got.Value == 0) return 0;
        await worker.Command((s, _) => { s.RealCleared(); return true; });
        log($"Real-world answers that were due cleared: {got.Value}.");
        return got.Value;
    }

    /// <summary>A flight file of an older wayPoint is built anew once, not during a flight; one that could not be is tried again a day later.</summary>
    private async Task RebuildOnceAsync()
    {
        var now = system.GetUtcNow();
        if (_rebuildFailed is { } failed && now >= failed && now - failed < RebuildAgain) return;
        _rebuildFailed = await worker.Command((s, _) => s.RebuildStore()) is false ? now : null;
        if (_rebuildFailed is not null) log("Your flights file was not rebuilt and is as it was. wayPoint tries again tomorrow.");
    }

    /// <summary>
    /// The copies of the flight file from before the rule are cleared once, not during a flight: one that begins ends it, and the
    /// next hour goes on. After a whole round with one that could not be cleared, a day passes.
    /// </summary>
    private async Task ClearCopiesAsync()
    {
        var now = system.GetUtcNow();
        if (_copiesFailed is { } failed && now >= failed && now - failed < RebuildAgain) return;
        async Task Look() => _recording = await worker.Command((s, _) => !s.NothingRecorded);
        await Look();
        if (_recording) return;
        // Beside the session: a copy takes a while.
        var work = Task.Run(() => copies.ClearOld(() => _recording || _stop.IsCancellationRequested));
        ClearedCopies done;
        try
        {
            while (await Task.WhenAny(work, Task.Delay(LookAtFlight)) != work) await Look();
        }
        finally
        {
            // Nothing goes on once nobody looks, and nothing is left running.
            _recording = true;
            done = await work;
        }
        if (done.Cleared > 0) log($"Old copies cleared of real-world details: {done.Cleared}.");
        // Stopped: the ones it did not come to are due at the next hour.
        _copiesFailed = done is { Failed: > 0, Stopped: false } ? now : null;
        if (_copiesFailed is not null) log("Some old copies were not cleared and are as they were. wayPoint tries again tomorrow.");
    }

    /// <summary>Full summaries of flights found 29 days back or less whose summary is still due. False while the store is closed.</summary>
    public async Task<bool> SweepFullAsync()
    {
        var since = system.GetUtcNow() - SweepWindow;
        if (await store.Use(s => s.TwinsAwaitingFull(since)) is not RealRead<IReadOnlyList<string>>.Got awaiting) return false;
        foreach (var id in awaiting.Value) await FullOnceAsync(id);
        return true;
    }

    /// <summary>The full summary of one flight: never twice at once, and never again once it was fetched or failed twice.</summary>
    public async Task FullOnceAsync(string flightId)
    {
        lock (_gate) if (!_fulls.Add(flightId)) return;
        try
        {
            var due = await store.Use(s => s.LoadTwin(flightId) is { Outcome: "found", FullFetched: false, FullTries: < 2 } twin && twin.Source == calls.Keyed.Key
                ? RealRows.Read<RealFlightSummary>(s.LoadReal(flightId, RealRows.Flight))?.Id : null);
            if (due is not RealRead<string?>.Got { Value: { } realId }) return;
            var answer = await calls.FullAsync(realId, _stop.Token);
            // Only a call that was made and failed counts as a try; a refusal costs nothing and is asked again.
            var counted = answer is RealRead<RealFlightSummary?>.Got
                || answer is RealRead<RealFlightSummary?>.NoAnswer { Why: RealReason.BadAnswer or RealReason.Timeout or RealReason.Unreachable };
            if (!counted) return;
            await store.Use(s =>
            {
                if (s.LoadTwin(flightId) is not { } twin || twin.FullFetched) return 0;
                if (answer is RealRead<RealFlightSummary?>.Got { Value: { } full } got)
                {
                    s.SaveReal(flightId, calls.Keyed.Key, RealRows.Summary, RealRows.Text(calls.Keyed.Key, full), calls.Keyed.Credit, got.ReceivedAt);
                    s.SaveTwin(flightId, twin with { FullFetched = true, FullTries = twin.FullTries + 1 });
                }
                else s.SaveTwin(flightId, twin with { FullTries = twin.FullTries + 1 });
                return 0;
            });
        }
        catch (OperationCanceledException) { }
        finally { lock (_gate) _fulls.Remove(flightId); }
    }

    private void Run(Func<Task> job)
    {
        var task = Task.Run(async () =>
        {
            try { await job(); }
            catch (OperationCanceledException) { }
            catch (Exception e) { log($"A real-world job failed: {e.GetType().Name}"); }
        });
        lock (_gate)
        {
            _jobs.RemoveAll(t => t.IsCompleted);
            _jobs.Add(task);
        }
    }

    public void Look(TwinTicket ticket) => Run(async () =>
    {
        var found = await finder.FindAsync(ticket.Ask, _stop.Token);
        await worker.Command((s, now) =>
        {
            s.TwinArrived(ticket, found, now);
            return true;
        });
    });

    public void Full(string flightId) => Run(() => FullOnceAsync(flightId));

    /// <summary>The source that is asked with the key, and the one without.</summary>
    public RealSource Keyed => calls.Keyed;
    public string FreeKey => calls.Free.Key;

    /// <summary>The account as last read; it never waits on the network.</summary>
    public RealAccountView View()
    {
        var ceiling = setup.CreditCeiling;
        var used = calls.MonthUsed ?? _ledger;
        return new(calls.HasKey, calls.Last4, ceiling, used, used is { } u && setup.Loaded ? Math.Max(0, ceiling - u) : null,
            _usage?.CreditsLast30Days, _usage?.ReadAt, (calls.HasKey ? calls.Keyed : calls.Free).Key);
    }

    /// <summary>Reads the ledger, and the source's own count when the last read is older than ten minutes.</summary>
    public async Task<RealAccountView> AccountAsync(bool readUsage)
    {
        var now = system.GetUtcNow();
        if (await store.Use(s => s.CreditsBetween(calls.Keyed.Key, RealWorldBudget.Month(now), now.AddMilliseconds(1))) is RealRead<int>.Got used)
            _ledger = used.Value;
        if (readUsage && calls.HasKey && (_usage is null || now - _usage.ReadAt > UsageFresh)
            && await calls.UsageAsync(_stop.Token) is RealRead<CreditUsage>.Got usage)
            _usage = usage.Value;
        return View();
    }

    /// <summary>A key is kept only after the source's usage answer accepts it; any other answer saves nothing.</summary>
    public async Task<(RealOutcome Outcome, RealAccountView View)> SaveKeyAsync(string? typed, string? shown)
    {
        if (!setup.IsCurrent(shown)) return (new(RealResult.SetupChanged), View());
        if (SecretKey.Parse(typed) is not { } key) return (new(RealResult.BadFormat), View());
        var check = await calls.UsageAsync(key, _stop.Token);
        if (check is RealRead<CreditUsage>.NoAnswer { Why: RealReason.RateLimited } limited)
        {
            var now = system.GetUtcNow();
            var held = limited.Held ?? OutsideHold.Refused(calls.Keyed.Name, now + (limited.RetryAfter ?? TimeSpan.FromSeconds(60)), now);
            return (new(RealResult.RateLimited, held.Seconds(now), held.Words + " Nothing was saved."), View());
        }
        if (check is RealRead<CreditUsage>.NoAnswer no)
            return (new(no.Why switch { RealReason.BadKey => RealResult.BadKey, RealReason.StoreUnavailable => RealResult.StoreUnavailable, _ => RealResult.Unreachable }), View());
        if (!keys.Save(key)) return (new(RealResult.NotSaved), View());
        calls.Reload();
        _usage = ((RealRead<CreditUsage>.Got)check).Value;
        await KeyOrCeilingChanged();
        return (new(RealResult.Ok), await AccountAsync(false));
    }

    public async Task<(RealOutcome Outcome, RealAccountView View)> RemoveKeyAsync(string? shown)
    {
        if (!setup.IsCurrent(shown)) return (new(RealResult.SetupChanged), View());
        if (!keys.Remove()) return (new(RealResult.NotRemoved), View());
        calls.Reload();
        _usage = null;
        await KeyOrCeilingChanged();
        return (new(RealResult.Ok), await AccountAsync(false));
    }

    /// <summary>A lookup that failed for want of a key or room is asked again, and the pages are told.</summary>
    public async Task KeyOrCeilingChanged()
    {
        try { await worker.Command((s, _) => { s.TwinAgain(); return true; }); }
        catch (OperationCanceledException) { }
        setup.Changed();
    }

    /// <summary>
    /// Fetches the real flight's track on the pilot's press, once, and stores the words. A second press while one runs is
    /// busy; once the words are stored nothing is asked or paid again.
    /// </summary>
    public async Task<RealOutcome> CompareAsync(string flightId)
    {
        lock (_gate) if (!_comparing.Add(flightId)) return new(RealResult.Busy);
        try
        {
            var (result, facts) = await worker.WithPlans((s, _) => s.CompareFacts(flightId));
            if (result != CommandResult.Ok || facts is null)
                return new(result switch
                {
                    CommandResult.NoFlight => RealResult.NoFlight,
                    CommandResult.NotCompleted => RealResult.NotCompleted,
                    CommandResult.PlanUnread => RealResult.PlanUnread,
                    _ => RealResult.StoreUnavailable,
                });
            var (freeLive, freeTrace) = (RealRows.Free(calls.Free.Key, RealRows.Live), RealRows.Free(calls.Free.Key, RealRows.Trace));
            var held = await store.Use(s => (Twin: s.LoadTwin(flightId), Light: s.LoadReal(flightId, RealRows.Flight), Full: s.LoadReal(flightId, RealRows.Summary),
                Track: s.LoadReal(flightId, RealRows.Track), Live: s.LoadReal(flightId, freeLive), Trace: s.LoadReal(flightId, freeTrace)));
            if (held is not RealRead<(TwinRecord? Twin, RealRow? Light, RealRow? Full, RealRow? Track, RealRow? Live, RealRow? Trace)>.Got got)
                return new(RealResult.StoreUnavailable);
            var (twin, light, fullRow, trackRow, liveRow, traceRow) = got.Value;
            if (twin is not { Outcome: "found" or "route" }) return new(RealResult.NoTwin);
            if (twin.Comparison is not null) return new(RealResult.Ok);

            var keyed = twin.Source == calls.Keyed.Key;
            var source = keyed ? calls.Keyed : calls.Free;
            var row = keyed ? trackRow : traceRow;
            IReadOnlyList<RealTrackPoint>? track = RealRows.Read<RealTrackPoint[]>(row);
            if (track is null)
            {
                RealRead<IReadOnlyList<RealTrackPoint>> answer;
                if (keyed)
                {
                    if (RealRows.Read<RealFlightSummary>(light)?.Id is not { } id) return new(RealResult.NoTwin);
                    answer = await calls.TrackAsync(id, _stop.Token);
                }
                else
                {
                    if (RealRows.Read<RealLive>(liveRow)?.Hex is not { } hex) return new(RealResult.NoTwin);
                    answer = await calls.FreeAsync("trace", (a, c) => a.RecentTraceAsync(hex, c), _stop.Token);
                }
                if (answer is RealRead<IReadOnlyList<RealTrackPoint>>.NoAnswer no) return Refused(no) with { Source = source.Key };
                var points = (RealRead<IReadOnlyList<RealTrackPoint>>.Got)answer;
                track = points.Value;
                var saved = await store.Use(s =>
                {
                    s.SaveReal(flightId, source.Key, keyed ? RealRows.Track : freeTrace, RealRows.Text(source.Key, points.Value), source.Credit, points.ReceivedAt);
                    return 0;
                });
                if (saved is not RealRead<int>.Got) return new(RealResult.StoreUnavailable);
            }
            var comparison = RealComparison.Make(facts, RealRows.Read<RealFlightSummary>(fullRow), track, system.GetUtcNow());
            var written = await store.Use(s =>
            {
                if (s.LoadTwin(flightId) is { } current) s.SaveTwin(flightId, current with { Comparison = comparison });
                return 0;
            });
            return new(written is RealRead<int>.Got ? RealResult.Ok : RealResult.StoreUnavailable);
        }
        catch (OperationCanceledException) { return new(RealResult.Unreachable); }
        finally { lock (_gate) _comparing.Remove(flightId); }
    }

    private static RealOutcome Refused(RealRead<IReadOnlyList<RealTrackPoint>>.NoAnswer no) => no.Why switch
    {
        RealReason.BadKey => new(RealResult.BadKey),
        RealReason.NoKey => new(RealResult.NoKey),
        RealReason.Ceiling => new(RealResult.Ceiling),
        RealReason.SettingsUnread => new(RealResult.SettingsUnread),
        RealReason.RateLimited => new(RealResult.RateLimited, (int)Math.Ceiling((no.RetryAfter ?? TimeSpan.FromSeconds(60)).TotalSeconds), no.Held?.Words),
        RealReason.DailyLimit => new(RealResult.DailyLimit, (int)Math.Ceiling((no.RetryAfter ?? TimeSpan.FromHours(1)).TotalSeconds)),
        RealReason.StoreUnavailable => new(RealResult.StoreUnavailable),
        RealReason.NotInUse => new(RealResult.NotInUse),
        _ => new(RealResult.Unreachable),
    };

    /// <summary>
    /// Both at once, the backups first: an old copy waits while a backup is made, so a backup that did not know yet that wayPoint
    /// closes would be made to its end.
    /// </summary>
    public static Task EndAsync(BackupService backups, RealWorldService realWorld) =>
        Task.WhenAll(backups.DisposeAsync().AsTask(), realWorld.DisposeAsync().AsTask());

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        Task[] jobs;
        lock (_gate) jobs = [.. _jobs];
        await Task.WhenAll(jobs.Append(_loop));
    }
}

/// <summary>Behind the paths the real flight's plugin declares. The key's are for the PC alone, whatever it declares: the token is a paid account's secret.</summary>
internal static class RealFlightRoutes
{
    private sealed record KeyBody(string? Token, string? Version);
    private sealed record VersionBody(string? Version);
    private sealed record CeilingBody(int? Ceiling, string? Version);

    private static PluginRoute Own(string key) => BuiltIn.KeyedFlights.Routes.Single(r => r.Key == key);

    /// <summary>The key that is saved while its plugin was refused or is missing, so that the pilot can still take it away. Nothing of the key itself.</summary>
    public static IEnumerable<CatalogueKept> Kept(WebServer.WebParts parts, Func<string, bool> mayUse)
    {
        var declared = BuiltIn.KeyedFlights;
        if (parts.Setup?.RealWorld?.Invoke() is not { HasKey: true } || parts.Plugins?.Find(declared.Id)?.Manifest is not null) yield break;
        var remove = Own("removeKey").Path;
        yield return new(declared.Id, declared.Name, declared.Settings.Single(s => s.Kind == SettingKind.Secret).Label, new(remove, null, null), mayUse(remove));
    }

    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        if (parts.Setup is not { } setup) yield break;
        var (apps, plugins) = (parts.Apps, parts.Plugins);
        // A refused plugin declares nothing: what is the core's of its paths goes by the source's own name.
        var (source, name) = plugins?.Find(BuiltIn.KeyedFlights.Id)?.Manifest is { } manifest ? (manifest.Id, manifest.Name)
            : parts.RealWorld?.Keyed is { } keyed ? (keyed.Key, keyed.Name) : default;
        if (source is null) yield break;
        var plugin = plugins?.Find(source)?.Manifest;
        bool Fits(string? token) => token is not null && (plugin?.Settings.Find(s => s.Kind == SettingKind.Secret) is not { } key || SettingCheck.Fits(plugin, key, token));
        IResult Refused(RealOutcome outcome, bool compare) => outcome is { Result: RealResult.NotInUse, Source: { } asked }
            ? Failure(409, "not-in-use", plugins?.Find(asked)?.NotUsed ?? PluginRoutes.NotInUse) : RealRefusal(outcome, setup.CreditCeiling, compare, (source, name), parts.RealWorld?.FreeKey);
        yield return new(source, "ceiling", RouteMethod.Post, async (HttpRequest request) =>
        {
            if (await Body<CeilingBody>(request) is not { Ceiling: { } ceiling } body) return BadRequest();
            var result = await setup.SaveAsync(plugin, plugin?.Settings.Find(s => s.Kind == SettingKind.Number), ceiling, body.Version, SetupResult.BadCeiling);
            if (result == SetupResult.Ok && parts.RealWorld is { } shown) await shown.KeyOrCeilingChanged();
            return SetupAnswers.Told(setup, apps, result);
        }) { Field = "ceiling" };
        if (parts.RealWorld is not { } real) yield break;
        yield return new(source, "key", RouteMethod.Post, async (HttpRequest request) =>
        {
            if (await Body<KeyBody>(request) is not { } body) return BadRequest();
            var (outcome, _) = await real.SaveKeyAsync(Fits(body.Token) ? body.Token! : "", body.Version);
            return outcome.Result == RealResult.Ok ? new SetupAnswer(setup, apps) : Refused(outcome, false);
        }, ThisPcOnly: true) { Field = "token" };
        yield return new(source, "removeKey", RouteMethod.Post, async (HttpRequest request) =>
        {
            if (await Body<VersionBody>(request) is not { } body) return BadRequest();
            var (outcome, _) = await real.RemoveKeyAsync(body.Version);
            return outcome.Result == RealResult.Ok ? new SetupAnswer(setup, apps) : Refused(outcome, false);
            // A key that is saved can be taken away whatever has become of the plugin.
        }, ThisPcOnly: true, Always: Own("removeKey"));
        yield return new(source, "usage", RouteMethod.Post, async () =>
        {
            await real.AccountAsync(true);
            return (IResult)new SetupAnswer(setup, apps);
        });
        yield return new(source, "compare", RouteMethod.Post, async (string id) =>
        {
            var outcome = await real.CompareAsync(id);
            return outcome.Result == RealResult.Ok ? Results.Json(new { ok = true }) : Refused(outcome, true);
            // The flight's own source decides whether it can be asked, and that may be the other one.
        }, Always: Own("compare"));
    }

    private static IResult RealRefusal(RealOutcome outcome, int ceiling, bool compare, (string Id, string Name) source, string? free) => outcome.Result switch
    {
        RealResult.BadFormat => Failure(400, $"{source.Id}-bad-format", $"That does not look like a {source.Name} key."),
        RealResult.BadKey when compare => Failure(400, $"{source.Id}-bad-key", $"{source.Name} did not accept the key. Nothing was fetched. Paste a new key in Settings, Accounts."),
        RealResult.BadKey => Failure(400, $"{source.Id}-bad-key", $"{source.Name} did not accept this key. Nothing was saved."),
        RealResult.Unreachable when compare => Failure(503, "real-unreachable", "The real flight's source didn't answer. Try again."),
        RealResult.Unreachable => Failure(503, $"{source.Id}-unreachable", $"{source.Name} didn't answer. Nothing was saved. Try again."),
        RealResult.NotSaved => Failure(503, $"{source.Id}-not-saved", "The key was not saved on this PC. Try again."),
        RealResult.NotRemoved => Failure(503, $"{source.Id}-not-removed", "The key was not removed. Try again."),
        RealResult.SetupChanged => Failure(409, "setup-changed",
            "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
        RealResult.NoFlight => Failure(404, "no-flight", "wayPoint has no such flight."),
        RealResult.NotCompleted => Failure(409, "not-completed", "This flight is not finished yet."),
        RealResult.PlanUnread => Failure(503, "real-plan-unread", "This flight's plan was not read. Nothing was fetched. Try again."),
        RealResult.NoTwin => Failure(409, "real-no-twin", "There is no real flight to compare with."),
        RealResult.NoKey => Failure(409, "real-no-key", $"Add a {source.Name} key in Settings, Accounts to compare with the real flight."),
        RealResult.SettingsUnread => Failure(409, "real-settings-unread", "wayPoint has not read your settings yet. Nothing was fetched. Try again in a moment."),
        RealResult.Ceiling => Failure(409, "real-ceiling", $"This would pass your monthly ceiling of {ceiling:N0} credits."),
        RealResult.Busy => Failure(409, "real-busy", "The comparison is being fetched already."),
        RealResult.RateLimited => Results.Json(new { error = new { code = "real-rate-limited", message = outcome.Words ?? "The source asked wayPoint to wait. Try again later." }, waitSeconds = outcome.WaitSeconds }, statusCode: 429),
        RealResult.DailyLimit => Results.Json(new { error = new { code = $"{free}-daily-limit", message = "The free source's daily limit is reached. Try again later." }, waitSeconds = outcome.WaitSeconds }, statusCode: 429),
        // Also where what was fetched could not be written.
        _ => Failure(503, "store-unavailable", compare
            ? "wayPoint can't use your flights file now. Try again later." : "wayPoint can't use your flights file now. Nothing was saved. Try again later."),
    };
}
