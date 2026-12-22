using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plugins;
using WayPoint.Core.Recording;
using WayPoint.Core.RealWorld;

namespace WayPoint.Tests;

internal sealed class ScriptedFr24 : IKeyedSource
{
    public RealSource Of { get; } = new("fr24", "Flightradar24");
    public int Calls, Lights, Tracks;
    public Action? OnCall { get; set; }
    public List<string> Windows { get; } = [];
    public Func<DateTimeOffset, IReadOnlyList<RealFlightSummary>> Light { get; set; } = _ => [];
    public RealReason? Fail { get; set; }
    public TimeSpan? Wait { get; set; }
    public WayPoint.Core.Outside.OutsideHold? Held { get; set; }
    private static readonly DateTimeOffset Stamp = DateTimeOffset.UnixEpoch;

    private RealRead<T> Answer<T>(T v) => Fail is { } f ? new RealRead<T>.NoAnswer(f, Wait, Held) : new RealRead<T>.Got(v, Stamp);

    public Task<RealRead<CreditUsage>> UsageAsync(SecretKey key, CancellationToken ct) { Calls++; return Task.FromResult(Answer(new CreditUsage(60, Stamp))); }
    public async Task<RealRead<IReadOnlyList<RealFlightSummary>>> LightAsync(SecretKey key, string o, string d, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct)
    {
        Calls++; Lights++; OnCall?.Invoke(); Windows.Add($"{from:yyyy-MM-dd}");
        await Task.Yield();
        return Answer(Light(from));
    }
    public int Fulls;
    public RealFlightSummary? FullAnswer { get; set; }
    public IReadOnlyList<RealTrackPoint> TrackAnswer { get; set; } = [];
    public async Task<RealRead<RealFlightSummary?>> FullAsync(SecretKey key, string id, CancellationToken ct) { Calls++; Fulls++; await Task.Yield(); return Answer(FullAnswer); }
    public Func<Task>? HoldTrack { get; set; }
    public async Task<RealRead<IReadOnlyList<RealTrackPoint>>> TrackAsync(SecretKey key, string id, CancellationToken ct) { Calls++; Tracks++; if (HoldTrack is { } hold) await hold(); await Task.Yield(); return Answer(TrackAnswer); }
}

internal sealed class ScriptedAdsb : IFreeSource
{
    public RealSource Of { get; } = new("adsblol", "adsb.lol", RealSources.Credit);
    public int Calls;
    public RealRoute? Route { get; set; }
    public RealLive? Live { get; set; }
    public RealReason? Fail { get; set; }
    public TimeSpan? Wait { get; set; }
    private RealRead<T> Answer<T>(T v) => Fail is { } f ? new RealRead<T>.NoAnswer(f, Wait) : new RealRead<T>.Got(v, DateTimeOffset.UnixEpoch);
    public Task<RealRead<RealRoute?>> RouteAsync(string c, double? a, double? b, CancellationToken ct) { Calls++; return Task.FromResult(Answer(Route)); }
    public Task<RealRead<RealLive?>> LiveAsync(string c, CancellationToken ct) { Calls++; return Task.FromResult(Answer(Live)); }
    public IReadOnlyList<RealTrackPoint> Trace { get; set; } = [];
    public Task<RealRead<IReadOnlyList<RealTrackPoint>>> RecentTraceAsync(string h, CancellationToken ct) { Calls++; return Task.FromResult(Answer(Trace)); }
}

internal sealed class MemoryKeys(SecretKey? key) : ISecretSlot
{
    public SecretKey? Key { get; set; } = key;
    public SecretKey? Load() => Key;
    public bool Save(SecretKey k) { Key = k; return true; }
    public bool Remove() { Key = null; return true; }
}

/// <summary>A store that refuses (closed) while <see cref="Closed"/> is set, and after <see cref="CloseAfter"/> uses.</summary>
internal sealed class FlakyStore(IRealStore inner) : IRealStore
{
    public bool Closed { get; set; }
    public int? CloseAfter { get; set; }
    private int _uses;
    public Task<RealRead<T>> Use<T>(Func<IFlightStore, T> work)
    {
        if (CloseAfter is { } n && ++_uses > n) Closed = true;
        return Closed ? Task.FromResult<RealRead<T>>(new RealRead<T>.NoAnswer(RealReason.StoreUnavailable)) : inner.Use(work);
    }
}

public sealed class RealWorldCallsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FlightStore _store;
    private readonly ManualClock _clock = new();
    private readonly ScriptedFr24 _fr24 = new();
    private readonly ScriptedAdsb _adsb = new();
    private int? _ceiling = 2000;
    private bool _key = true;

    public RealWorldCallsTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _fr24.OnCall = () => _clock.Advance(TimeSpan.FromSeconds(1));
    }
    public void Dispose() { _store.Dispose(); _folder.Dispose(); }

    private RealWorldCalls Calls() => new(_fr24, _adsb, new MemoryKeys(_key ? SecretKey.Parse("tok-abcdefghijklmnop-WXYZ") : null),
        new DirectRealStore(_store), () => _ceiling, _clock, _ => { });

    private Task<RealRead<IReadOnlyList<RealFlightSummary>>> Light(RealWorldCalls c, int daysBack = 0) =>
        c.LightAsync("XEXA", "XEXB", _clock.GetUtcNow().AddDays(-daysBack), _clock.GetUtcNow().AddDays(-daysBack).AddHours(1), default);

    private static RealFlightSummary Flight(string n = "FB1") => new("id" + n, n, null, "A320", null, "XEXA", "XEXB", null, null, null, null, null, null);

    [Fact]
    public async Task No_key_sends_nothing()
    {
        _key = false;
        Assert.Equal(RealReason.NoKey, ((RealRead<IReadOnlyList<RealFlightSummary>>.NoAnswer)await Light(Calls())).Why);
        Assert.Equal(0, _fr24.Calls);
    }

    [Fact]
    public async Task Unread_settings_make_no_paid_call()
    {
        _ceiling = null;
        Assert.Equal(RealReason.SettingsUnread, ((RealRead<IReadOnlyList<RealFlightSummary>>.NoAnswer)await Light(Calls())).Why);
        Assert.Equal(0, _fr24.Calls);
    }

    [Fact]
    public async Task A_call_that_would_pass_the_ceiling_is_never_sent()
    {
        _ceiling = 29;
        Assert.Equal(RealReason.Ceiling, ((RealRead<IReadOnlyList<RealFlightSummary>>.NoAnswer)await Light(Calls())).Why);
        Assert.Equal(0, _fr24.Calls);
    }

    [Fact]
    public async Task Answered_calls_are_recorded_at_their_actual_cost()
    {
        var c = Calls();
        await Light(c);                                     // empty: 1
        _clock.Advance(TimeSpan.FromSeconds(1));
        _fr24.Light = _ => [Flight("A"), Flight("B")];
        await Light(c);                                     // 2 rows today: 4
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Light(c, daysBack: 40);                       // 2 rows older than 30 days: 6
        Assert.Equal(11, _store.CreditsBetween("fr24", RealWorldBudget.Month(_clock.GetUtcNow()), _clock.GetUtcNow().AddMinutes(1)));
        Assert.Equal(11, c.MonthUsed);
    }

    [Fact]
    public async Task Two_lookups_at_once_cannot_both_pass_the_ceiling()
    {
        _ceiling = 30;
        var c = Calls();
        var both = await Task.WhenAll(Light(c), Light(c));
        Assert.Single(both.OfType<RealRead<IReadOnlyList<RealFlightSummary>>.Got>());
        Assert.Equal(1, _fr24.Lights);
    }

    [Fact]
    public async Task A_429_holds_until_retry_after_and_without_it_a_minute()
    {
        var c = Calls();
        _fr24.Fail = RealReason.RateLimited; _fr24.Wait = TimeSpan.FromMinutes(5);
        await Light(c);
        _fr24.Fail = null;
        var held = (RealRead<IReadOnlyList<RealFlightSummary>>.NoAnswer)await Light(c);
        Assert.Equal(RealReason.RateLimited, held.Why);
        Assert.Equal(1, _fr24.Lights);
        _clock.Advance(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));
        Assert.IsType<RealRead<IReadOnlyList<RealFlightSummary>>.Got>(await Light(c));
        _fr24.Fail = RealReason.RateLimited; _fr24.Wait = null;
        await Light(c);
        Assert.Equal(_clock.GetUtcNow().AddMinutes(1), _store.HeldUntil("fr24"));
    }

    [Fact]
    public async Task Bad_key_and_unreachable_are_not_charged()
    {
        var c = Calls();
        foreach (var why in new[] { RealReason.BadKey, RealReason.Unreachable, RealReason.Timeout })
        {
            _fr24.Fail = why;
            await Light(c);
        }
        Assert.Equal(0, _store.CreditsBetween("fr24", RealWorldBudget.Month(_clock.GetUtcNow()), _clock.GetUtcNow().AddMinutes(1)));
    }

    [Fact]
    public async Task The_501st_adsblol_request_of_the_day_is_not_sent_and_each_sent_one_counts()
    {
        var c = Calls();
        for (var i = 0; i < 500; i++) { await c.FreeAsync("live", (a, t) => a.LiveAsync("X", t), default); _clock.Advance(TimeSpan.FromSeconds(1)); }
        Assert.Equal(500, _adsb.Calls);
        var no = (RealRead<RealLive?>.NoAnswer)await c.FreeAsync("live", (a, t) => a.LiveAsync("X", t), default);
        Assert.Equal(RealReason.DailyLimit, no.Why);
        Assert.Equal(500, _adsb.Calls);
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.IsType<RealRead<RealLive?>.Got>(await c.FreeAsync("live", (a, t) => a.LiveAsync("X", t), default));
    }

    [Fact]
    public async Task Adsblol_429_holds_and_the_held_provider_is_not_called()
    {
        var c = Calls();
        _adsb.Fail = RealReason.RateLimited; _adsb.Wait = TimeSpan.FromSeconds(30);
        await c.FreeAsync("live", (a, t) => a.LiveAsync("X", t), default);
        _adsb.Fail = null;
        var no = (RealRead<RealLive?>.NoAnswer)await c.FreeAsync("live", (a, t) => a.LiveAsync("X", t), default);
        Assert.Equal(RealReason.RateLimited, no.Why);
        Assert.Equal(1, _adsb.Calls);
    }

    // --- twin finder
    private DateTimeOffset Planned => new(_clock.GetUtcNow().UtcDateTime.Date.AddHours(6.5), TimeSpan.Zero);

    private TwinAsk Ask(string? callsign = "XXA972") => new("f1", "XEXA", "XEXB", Planned, callsign, 1.5, 2.5);

    private TwinFinder Finder(RealWorldCalls c) => new(c, new DirectRealStore(_store), _clock);

    [Fact]
    public async Task A_found_twin_saves_the_raw_light_row_and_the_record_without_raw_values()
    {
        _fr24.Light = from => from.Date == Planned.Date
            ? [Flight("FAR") with { TakeOff = Planned.AddHours(3), Registration = "QQ-XXX" }, Flight("NEAR") with { TakeOff = Planned.AddMinutes(10), Registration = "QQ-YYY" }] : [];
        var found = await Finder(Calls()).FindAsync(Ask(), default);
        Assert.Equal(("found", "NEAR", "A320", DateOnly.FromDateTime(Planned.UtcDateTime)), (found.Record.Outcome, found.Record.Number, found.Record.Type, found.Record.Day!.Value));
        Assert.Equal(Planned.AddMinutes(10), found.OffAt);
        Assert.Equal("idNEAR", RealRows.Read<RealFlightSummary>(_store.LoadReal("f1", "light"))!.Id);
        var record = _store.LoadTwin("f1")!;
        Assert.Equal(("XEXA-XEXB", DateOnly.FromDateTime(Planned.UtcDateTime)), (record.Route, record.PlannedDay!.Value));
        var json = System.Text.Json.JsonSerializer.Serialize(record);
        Assert.DoesNotContain("QQ-", json);
        Assert.DoesNotContain("idNEAR", json);
    }

    [Fact]
    public async Task Found_on_an_earlier_day_sets_day_before_planned_day()
    {
        _fr24.Light = from => from.Date == Planned.Date.AddDays(-2) ? [Flight() with { TakeOff = from.AddHours(6) }] : [];
        var found = await Finder(Calls()).FindAsync(Ask(), default);
        Assert.Equal((DateOnly.FromDateTime(Planned.UtcDateTime).AddDays(-2), DateOnly.FromDateTime(Planned.UtcDateTime), false), (found.Record.Day!.Value, found.Record.PlannedDay!.Value, found.Record.RetryUsed));
    }

    [Fact]
    public async Task No_match_in_fifteen_days_is_none_with_exactly_fifteen_calls()
    {
        var found = await Finder(Calls()).FindAsync(Ask(), default);
        Assert.Equal(("none", 15), (found.Record.Outcome, _fr24.Lights));
    }

    [Fact]
    public async Task Ceiling_reached_midway_stops_with_cant_tell_ceiling()
    {
        _ceiling = 30;
        var found = await Finder(Calls()).FindAsync(Ask(), default);
        Assert.Equal(("cantTell", "ceiling"), (found.Record.Outcome, found.Record.Why));
        Assert.Equal(1, _fr24.Lights);
    }

    [Theory]
    [InlineData(RealReason.BadKey, "badKey")]
    [InlineData(RealReason.RateLimited, "rateLimited")]
    [InlineData(RealReason.Timeout, "unreachable")]
    [InlineData(RealReason.NoCredits, "noCredits")]
    [InlineData(RealReason.BadAnswer, "badAnswer")]
    public async Task A_refused_call_is_cant_tell_with_its_own_why(RealReason fail, string why)
    {
        _fr24.Fail = fail;
        Assert.Equal(("cantTell", why), ((await Finder(Calls()).FindAsync(Ask(), default)).Record is var r ? (r.Outcome, r.Why) : default));
    }

    [Fact]
    public async Task No_key_uses_adsblol_and_shows_a_twin_only_on_the_booked_route()
    {
        _key = false;
        _adsb.Route = new RealRoute("XXA972", "XEXA", "XEXB");
        _adsb.Live = new RealLive("abc123", "XXA972", "A320");
        var found = await Finder(Calls()).FindAsync(Ask(), default);
        Assert.Equal(("route", "adsblol", true, "A320", RealSources.Credit), (found.Record.Outcome, found.Record.Source, found.Record.LiveLooked, found.Record.Type, found.Attribution));
        Assert.Equal(RealSources.Credit, _store.LoadReal("f1", "adsblol-route")!.Attribution);
        Assert.Equal(0, _fr24.Calls);

        _adsb.Route = new RealRoute("XXA972", "XEXB", "XEXC");
        Assert.Equal("none", (await Finder(Calls()).FindAsync(Ask(), default)).Record.Outcome);
    }

    [Fact]
    public async Task No_key_and_no_callsign_is_cant_tell()
    {
        _key = false;
        var r = (await Finder(Calls()).FindAsync(Ask(null), default)).Record;
        Assert.Equal(("cantTell", "noCallsign", 0), (r.Outcome, r.Why, _adsb.Calls));
    }

    // --- a ledger write the store refused
    [Fact]
    public async Task A_ledger_write_refused_after_an_answered_call_is_kept_and_the_next_paid_call_waits_for_it()
    {
        var flaky = new FlakyStore(new DirectRealStore(_store)) { CloseAfter = 1 };
        var calls = new RealWorldCalls(_fr24, _adsb, new MemoryKeys(SecretKey.Parse("tok-abcdefghijklmnop-WXYZ")), flaky, () => _ceiling, _clock, _ => { });
        _fr24.Light = _ => [Flight()];
        Assert.IsType<RealRead<IReadOnlyList<RealFlightSummary>>.Got>(await Light(calls));
        Assert.Equal(0, _store.CreditsBetween("fr24", DateTimeOffset.UnixEpoch, DateTimeOffset.MaxValue));
        var before = _fr24.Calls;
        Assert.Equal(RealReason.StoreUnavailable, ((RealRead<IReadOnlyList<RealFlightSummary>>.NoAnswer)await Light(calls)).Why);
        Assert.Equal(before, _fr24.Calls);
        flaky.Closed = false; flaky.CloseAfter = null;
        Assert.IsType<RealRead<IReadOnlyList<RealFlightSummary>>.Got>(await Light(calls));
        Assert.True(_store.CreditsBetween("fr24", DateTimeOffset.UnixEpoch, DateTimeOffset.MaxValue) >= 2);
    }

    [Fact]
    public async Task A_save_refused_gives_cant_tell_store_unavailable_not_a_found_record()
    {
        _fr24.Light = from => from.Date == Planned.Date ? [Flight() with { TakeOff = Planned }] : [];
        var flaky = new FlakyStore(new DirectRealStore(_store));
        var calls = new RealWorldCalls(_fr24, _adsb, new MemoryKeys(SecretKey.Parse("tok-abcdefghijklmnop-WXYZ")), new DirectRealStore(_store), () => _ceiling, _clock, _ => { });
        var found = await new TwinFinder(calls, flaky, _clock).FindAsync(Ask(), default);
        Assert.Equal("found", found.Record.Outcome);
        flaky.Closed = true;
        found = await new TwinFinder(calls, flaky, _clock).FindAsync(Ask(), default);
        Assert.Equal(("cantTell", "storeUnavailable"), (found.Record.Outcome, found.Record.Why));
    }

    [Fact]
    public async Task The_route_compare_ignores_case()
    {
        _key = false;
        _adsb.Route = new RealRoute("XXA972", "xexa", "xexb");
        Assert.Equal("route", (await Finder(Calls()).FindAsync(Ask(), default)).Record.Outcome);
    }
}
