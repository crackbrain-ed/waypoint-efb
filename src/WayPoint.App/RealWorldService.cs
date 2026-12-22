using System.Text.Json;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

public enum RealResult
{
    Ok, BadFormat, BadKey, Unreachable, NotSaved, NotRemoved, NoFlight, NoTwin, NotCompleted, Ceiling, RateLimited, DailyLimit,
    StoreUnavailable, Busy, SettingsUnread, NoKey, SetupChanged, PlanUnread,
}

/// <param name="WaitSeconds">For RateLimited and DailyLimit: how long until a call may be made.</param>
/// <param name="Words">For RateLimited: whose limit it is, and from when a call may be made.</param>
public readonly record struct RealOutcome(RealResult Result, int WaitSeconds = 0, string? Words = null);

/// <summary>The Flightradar24 account as the settings page shows it. The token itself never leaves the PC.</summary>
/// <param name="Left">The ceiling less what wayPoint's own ledger counts this month; null while that is not read.</param>
/// <param name="Fr24Last30Days">Flightradar24's own count from the last usage read; null reads "can't tell".</param>
/// <param name="Source">fr24 with a key, adsblol without.</param>
public sealed record RealAccountView(
    bool HasKey, string? Last4, int Ceiling, int? MonthUsed, int? Left, int? Fr24Last30Days, DateTimeOffset? UsageReadAt, string Source);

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
/// purge of what may be kept for 30 days only, at start-up and hourly. It runs beside the session and reaches the store only through the worker.
/// </summary>
public sealed class RealWorldService(RealWorldCalls calls, TwinFinder finder, IRealStore store, ISessionCommands worker, SetupService setup,
    IFr24KeyStore keys, TimeProvider system, Action<string> log) : IRealWorldJobs, IAsyncDisposable
{
    private static readonly TimeSpan RebuildAgain = TimeSpan.FromHours(24);
    private static readonly TimeSpan UsageFresh = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan SweepWindow = TimeSpan.FromDays(29);

    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly HashSet<string> _fulls = [];
    private readonly HashSet<string> _comparing = [];
    private readonly List<Task> _jobs = [];
    private Task _loop = Task.CompletedTask;
    private DateTimeOffset? _rebuildFailed;
    private bool _swept;
    private Fr24Usage? _usage;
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

    /// <summary>One hourly step: the purge, the flight file built anew if it still must be, and the sweep of full summaries once.</summary>
    public async Task TickAsync()
    {
        if (await PurgeOnceAsync() is not null) await RebuildOnceAsync();
        if (!_swept && await SweepFullAsync()) _swept = true;
    }

    /// <summary>How many raw rows and twins were cleared; null when the store could not do it (the next tick tries again).</summary>
    public async Task<int?> PurgeOnceAsync()
    {
        var now = system.GetUtcNow();
        if (await store.Use(s => s.PurgeReal(now)) is not RealRead<int>.Got got)
        {
            log("Real-world answers older than 30 days could not be cleared; tried again in an hour.");
            return null;
        }
        if (got.Value == 0) return 0;
        await worker.Command((s, _) => { s.RealCleared(); return true; });
        log($"Real-world answers older than 30 days cleared: {got.Value}.");
        return got.Value;
    }

    /// <summary>A flight file of an older wayPoint is built anew once, not during a flight; one that could not be is tried again a day later.</summary>
    private async Task RebuildOnceAsync()
    {
        var now = system.GetUtcNow();
        if (_rebuildFailed is { } failed && now >= failed && now - failed < RebuildAgain) return;
        _rebuildFailed = await worker.Command((s, _) => s.RebuildStore()) is false ? now : null;
        if (_rebuildFailed is not null) log("The flight file could not be built anew; it is as it was, and tried again tomorrow.");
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
            var due = await store.Use(s => s.LoadTwin(flightId) is { Source: "fr24", Outcome: "found", FullFetched: false, FullTries: < 2 }
                ? Read<RealFlightSummary>(s.LoadReal(flightId, "light"))?.Fr24Id : null);
            if (due is not RealRead<string?>.Got { Value: { } fr24Id }) return;
            var answer = await calls.FullAsync(fr24Id, _stop.Token);
            // Only a call that was made and failed counts as a try; a refusal costs nothing and is asked again.
            var counted = answer is RealRead<RealFlightSummary?>.Got
                || answer is RealRead<RealFlightSummary?>.NoAnswer { Why: RealReason.BadAnswer or RealReason.Timeout or RealReason.Unreachable };
            if (!counted) return;
            await store.Use(s =>
            {
                if (s.LoadTwin(flightId) is not { } twin || twin.FullFetched) return 0;
                if (answer is RealRead<RealFlightSummary?>.Got { Value: { } full } got)
                {
                    s.SaveReal(flightId, "fr24", "full", JsonSerializer.Serialize(full), null, got.ReceivedAt);
                    s.SaveTwin(flightId, twin with { FullFetched = true, FullTries = twin.FullTries + 1 });
                }
                else s.SaveTwin(flightId, twin with { FullTries = twin.FullTries + 1 });
                return 0;
            });
        }
        catch (OperationCanceledException) { }
        finally { lock (_gate) _fulls.Remove(flightId); }
    }

    private static T? Read<T>(RealRow? row) where T : class
    {
        if (row is null) return null;
        try { return JsonSerializer.Deserialize<T>(row.Body); }
        catch (JsonException) { return null; }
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

    /// <summary>The account as last read; it never waits on the network.</summary>
    public RealAccountView View()
    {
        var ceiling = setup.Settings.Fr24Ceiling;
        var used = calls.MonthUsed ?? _ledger;
        return new(calls.HasKey, calls.Last4, ceiling, used, used is { } u && setup.Loaded ? Math.Max(0, ceiling - u) : null,
            _usage?.CreditsLast30Days, _usage?.ReadAt, calls.HasKey ? "fr24" : "adsblol");
    }

    /// <summary>Reads the ledger, and Flightradar24's own count when the last read is older than ten minutes.</summary>
    public async Task<RealAccountView> AccountAsync(bool readUsage)
    {
        var now = system.GetUtcNow();
        if (await store.Use(s => s.CreditsBetween("fr24", RealWorldBudget.Month(now), now.AddMilliseconds(1))) is RealRead<int>.Got used)
            _ledger = used.Value;
        if (readUsage && calls.HasKey && (_usage is null || now - _usage.ReadAt > UsageFresh)
            && await calls.UsageAsync(_stop.Token) is RealRead<Fr24Usage>.Got usage)
            _usage = usage.Value;
        return View();
    }

    /// <summary>A key is kept only after Flightradar24's usage answer accepts it; any other answer saves nothing.</summary>
    public async Task<(RealOutcome Outcome, RealAccountView View)> SaveKeyAsync(string? typed, string? shown)
    {
        if (!setup.IsCurrent(shown)) return (new(RealResult.SetupChanged), View());
        if (Fr24Key.Parse(typed) is not { } key) return (new(RealResult.BadFormat), View());
        var check = await calls.UsageAsync(key, _stop.Token);
        if (check is RealRead<Fr24Usage>.NoAnswer { Why: RealReason.RateLimited } limited)
        {
            var now = system.GetUtcNow();
            var held = limited.Held ?? OutsideHold.Refused("Flightradar24", now + (limited.RetryAfter ?? TimeSpan.FromSeconds(60)), now);
            return (new(RealResult.RateLimited, held.Seconds(now), held.Words + " Nothing was saved."), View());
        }
        if (check is RealRead<Fr24Usage>.NoAnswer no)
            return (new(no.Why switch { RealReason.BadKey => RealResult.BadKey, RealReason.StoreUnavailable => RealResult.StoreUnavailable, _ => RealResult.Unreachable }), View());
        if (!keys.Save(key)) return (new(RealResult.NotSaved), View());
        calls.Reload();
        _usage = ((RealRead<Fr24Usage>.Got)check).Value;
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
            var held = await store.Use(s => (Twin: s.LoadTwin(flightId), Light: s.LoadReal(flightId, "light"), Full: s.LoadReal(flightId, "full"),
                Track: s.LoadReal(flightId, "track"), Live: s.LoadReal(flightId, "adsblol-live"), Trace: s.LoadReal(flightId, "adsblol-trace")));
            if (held is not RealRead<(TwinRecord? Twin, RealRow? Light, RealRow? Full, RealRow? Track, RealRow? Live, RealRow? Trace)>.Got got)
                return new(RealResult.StoreUnavailable);
            var (twin, light, fullRow, trackRow, liveRow, traceRow) = got.Value;
            if (twin is not { Outcome: "found" or "route" }) return new(RealResult.NoTwin);
            if (twin.Comparison is not null) return new(RealResult.Ok);

            var fr24 = twin.Source == "fr24";
            var row = fr24 ? trackRow : traceRow;
            IReadOnlyList<RealTrackPoint>? track = Read<RealTrackPoint[]>(row);
            if (track is null)
            {
                RealRead<IReadOnlyList<RealTrackPoint>> answer;
                if (fr24)
                {
                    if (Read<RealFlightSummary>(light)?.Fr24Id is not { } id) return new(RealResult.NoTwin);
                    answer = await calls.TrackAsync(id, _stop.Token);
                }
                else
                {
                    if (Read<AdsbLive>(liveRow)?.Hex is not { } hex) return new(RealResult.NoTwin);
                    answer = await calls.AdsbAsync("trace", (a, c) => a.RecentTraceAsync(hex, c), _stop.Token);
                }
                if (answer is RealRead<IReadOnlyList<RealTrackPoint>>.NoAnswer no) return Refused(no);
                var points = (RealRead<IReadOnlyList<RealTrackPoint>>.Got)answer;
                track = points.Value;
                var saved = await store.Use(s =>
                {
                    s.SaveReal(flightId, fr24 ? "fr24" : "adsblol", fr24 ? "track" : "adsblol-trace", JsonSerializer.Serialize(points.Value),
                        fr24 ? null : AdsbLol.Attribution, points.ReceivedAt);
                    return 0;
                });
                if (saved is not RealRead<int>.Got) return new(RealResult.StoreUnavailable);
            }
            var comparison = RealComparison.Make(facts, Read<RealFlightSummary>(fullRow), track, system.GetUtcNow());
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
        _ => new(RealResult.Unreachable),
    };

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
    private const string Id = "fr24";

    private sealed record KeyBody(string? Token, string? Version);
    private sealed record VersionBody(string? Version);
    private sealed record CeilingBody(int? Ceiling, string? Version);

    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        if (parts.Setup is not { } setup) yield break;
        var (apps, plugins) = (parts.Apps, parts.Plugins);
        yield return new(Id, "ceiling", RouteMethod.Post, async (HttpRequest request) =>
        {
            if (await Body<CeilingBody>(request) is not { Ceiling: { } ceiling } body) return BadRequest();
            var result = await setup.Fr24CeilingAsync(SetupAnswers.Fits(plugins, SavedSettings.Fr24Ceiling, ceiling) ? ceiling : -1, body.Version);
            if (result == SetupResult.Ok && parts.RealWorld is { } shown) await shown.KeyOrCeilingChanged();
            return SetupAnswers.Told(setup, apps, result);
        });
        if (parts.RealWorld is not { } real) yield break;
        yield return new(Id, "key", RouteMethod.Post, async (HttpRequest request) =>
        {
            if (await Body<KeyBody>(request) is not { } body) return BadRequest();
            var (outcome, _) = await real.SaveKeyAsync(SetupAnswers.Checked(plugins, SavedSettings.Fr24Key, body.Token), body.Version);
            return outcome.Result == RealResult.Ok ? new SetupAnswer(setup, apps) : RealRefusal(outcome, setup.Settings.Fr24Ceiling, false);
        }, ThisPcOnly: true);
        yield return new(Id, "removeKey", RouteMethod.Post, async (HttpRequest request) =>
        {
            if (await Body<VersionBody>(request) is not { } body) return BadRequest();
            var (outcome, _) = await real.RemoveKeyAsync(body.Version);
            return outcome.Result == RealResult.Ok ? new SetupAnswer(setup, apps) : RealRefusal(outcome, setup.Settings.Fr24Ceiling, false);
        }, ThisPcOnly: true);
        yield return new(Id, "usage", RouteMethod.Post, async () =>
        {
            await real.AccountAsync(true);
            return (IResult)new SetupAnswer(setup, apps);
        });
        yield return new(Id, "compare", RouteMethod.Post, async (string id) =>
        {
            var outcome = await real.CompareAsync(id);
            return outcome.Result == RealResult.Ok ? Results.Json(new { ok = true }) : RealRefusal(outcome, setup.Settings.Fr24Ceiling, true);
        });
    }

    private static IResult RealRefusal(RealOutcome outcome, int ceiling, bool compare) => outcome.Result switch
    {
        RealResult.BadFormat => Failure(400, "fr24-bad-format", "That does not look like a Flightradar24 token."),
        RealResult.BadKey when compare => Failure(400, "fr24-bad-key", "Flightradar24 did not accept the key. Nothing was fetched."),
        RealResult.BadKey => Failure(400, "fr24-bad-key", "Flightradar24 did not accept this token. Nothing was saved."),
        RealResult.Unreachable when compare => Failure(503, "real-unreachable", "The real flight's source did not answer. Try again."),
        RealResult.Unreachable => Failure(503, "fr24-unreachable", "Flightradar24 did not answer. Nothing was saved; try again."),
        RealResult.NotSaved => Failure(503, "fr24-not-saved", "The key could not be saved on this PC."),
        RealResult.NotRemoved => Failure(503, "fr24-not-removed", "The key could not be removed. Try again."),
        RealResult.SetupChanged => Failure(409, "setup-changed",
            "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
        RealResult.NoFlight => Failure(404, "no-flight", "wayPoint has no such flight."),
        RealResult.NotCompleted => Failure(409, "not-completed", "This flight is not finished yet."),
        RealResult.PlanUnread => Failure(503, "real-plan-unread", "wayPoint can't read this flight's plan now. Nothing was fetched; try again."),
        RealResult.NoTwin => Failure(409, "real-no-twin", "There is no real flight to compare with."),
        RealResult.NoKey => Failure(409, "real-no-key", "Add a Flightradar24 key in Settings, Plugins to compare with the real flight."),
        RealResult.SettingsUnread => Failure(409, "real-settings-unread", "wayPoint has not read your settings yet. Nothing was fetched."),
        RealResult.Ceiling => Failure(409, "real-ceiling", $"This would pass your monthly ceiling of {ceiling:N0} credits."),
        RealResult.Busy => Failure(409, "real-busy", "The comparison is being fetched already."),
        RealResult.RateLimited => Results.Json(new { error = new { code = "real-rate-limited", message = outcome.Words ?? "The source asked wayPoint to wait. Try again later." }, waitSeconds = outcome.WaitSeconds }, statusCode: 429),
        RealResult.DailyLimit => Results.Json(new { error = new { code = "adsblol-daily-limit", message = "The free source's daily limit is reached. Try again later." }, waitSeconds = outcome.WaitSeconds }, statusCode: 429),
        _ => Failure(503, "store-unavailable", "wayPoint can't read the flight file."),
    };
}
