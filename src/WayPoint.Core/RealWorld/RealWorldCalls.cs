using WayPoint.Core.Recording;

namespace WayPoint.Core.RealWorld;

/// <summary>
/// The one gate every outside call passes through: the budget is read, the call is made, the ledger is written and a 429
/// is held, all under one lock, so two jobs cannot both pass a ceiling that fits only one. The log carries the kind of
/// call and the reason, never the key.
/// </summary>
public sealed class RealWorldCalls(IFr24Source fr24, IAdsbLolSource adsb, IFr24KeyStore keys, IRealStore store,
    Func<int?> ceiling, TimeProvider system, Action<string> log)
{
    private static readonly TimeSpan NoRetryAfter = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _one = new(1, 1);
    private Fr24Key? _key = keys.Load();
    private int? _monthUsed;
    // Writes of answered calls the store refused (it was closed): kept here and written before any further outside call.
    private readonly List<Func<IFlightStore, int>> _owed = [];

    /// <summary>
    /// Writes what an earlier answered call owes the store, one at a time: each is dropped as it is written, so a failure
    /// part-way never writes the same ledger row twice. False while the store cannot take it.
    /// </summary>
    private async Task<bool> Settle()
    {
        while (_owed.Count > 0)
        {
            if (await store.Use(_owed[0]) is not RealRead<int>.Got) return false;
            _owed.RemoveAt(0);
        }
        return true;
    }

    private async Task Write(Func<IFlightStore, int> work)
    {
        if (await store.Use(work) is not RealRead<int>.Got) _owed.Add(work);
    }

    public bool HasKey => _key is not null;
    public string? Last4 => _key?.Last4;
    /// <summary>The credits wayPoint's own ledger counts this month, as of the last read; null before one.</summary>
    public int? MonthUsed => _monthUsed;

    /// <summary>Called after the key was saved or removed.</summary>
    public void Reload() => _key = keys.Load();

    /// <summary>The check of a typed key: the key is passed in, not loaded. Costs nothing.</summary>
    public Task<RealRead<Fr24Usage>> UsageAsync(Fr24Key key, CancellationToken ct) =>
        Paid(Fr24Call.Usage, key, k => fr24.UsageAsync(k, ct), _ => 0, false, ct);

    /// <summary>The same check of the key that is saved. Costs nothing.</summary>
    public Task<RealRead<Fr24Usage>> UsageAsync(CancellationToken ct) =>
        Paid(Fr24Call.Usage, null, k => fr24.UsageAsync(k, ct), _ => 0, false, ct);

    public Task<RealRead<IReadOnlyList<RealFlightSummary>>> LightAsync(string origin, string destination, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        Paid(Fr24Call.Light, null, k => fr24.LightAsync(k, origin, destination, from, to, Fr24Costs.Limit, ct), r => r.Count,
            from < system.GetUtcNow().AddDays(-30), ct);

    public Task<RealRead<RealFlightSummary?>> FullAsync(string fr24Id, CancellationToken ct) =>
        Paid(Fr24Call.Full, null, k => fr24.FullAsync(k, fr24Id, ct), r => r is null ? 0 : 1, false, ct);

    public Task<RealRead<IReadOnlyList<RealTrackPoint>>> TrackAsync(string fr24Id, CancellationToken ct) =>
        Paid(Fr24Call.Track, null, k => fr24.TrackAsync(k, fr24Id, ct), r => r.Count, false, ct);

    private async Task<RealRead<T>> Paid<T>(Fr24Call call, Fr24Key? given, Func<Fr24Key, Task<RealRead<T>>> ask, Func<T, int> rows, bool old, CancellationToken ct)
    {
        static RealRead<T> No(RealReason why, TimeSpan? after = null) => new RealRead<T>.NoAnswer(why, after);
        await _one.WaitAsync(ct);
        try
        {
            var key = given ?? _key;
            if (key is null) return No(RealReason.NoKey);
            if (!await Settle()) return No(RealReason.StoreUnavailable);
            var limit = ceiling();
            if (limit is null && call != Fr24Call.Usage) return No(RealReason.SettingsUnread);
            var now = system.GetUtcNow();
            // The store's range end is exclusive: a call stamped at this very moment still counts.
            var seen = await store.Use(s => (Used: s.CreditsBetween("fr24", RealWorldBudget.Month(now), now.AddMilliseconds(1)), Held: s.HeldUntil("fr24")));
            if (seen is not RealRead<(int Used, DateTimeOffset? Held)>.Got g) return No(RealReason.StoreUnavailable);
            _monthUsed = g.Value.Used;
            if (RealWorldBudget.Fr24(g.Value.Used, limit ?? int.MaxValue, call, g.Value.Held, now) is { } refused)
            {
                log($"Flightradar24 {Name(call)} not sent: {refused.Why}");
                return refused.Why == "ceiling" ? No(RealReason.Ceiling) : No(RealReason.RateLimited, (refused.Until ?? now) - now);
            }
            var answer = await ask(key);
            now = system.GetUtcNow();
            switch (answer)
            {
                case RealRead<T>.Got got:
                    var cost = Fr24Costs.Actual(call, rows(got.Value), old);
                    await Write(s => { s.SaveCall("fr24", Name(call), cost, now); return 0; });
                    _monthUsed = (_monthUsed ?? 0) + cost;
                    break;
                // wayPoint's own limit keeps itself: it is not the source's.
                case RealRead<T>.NoAnswer { Why: RealReason.RateLimited, RetryAfter: var after, Held: null or { Why: Outside.OutsideWhy.Refused } }:
                    await Write(s => { s.Hold("fr24", now + (after ?? NoRetryAfter)); return 0; });
                    break;
            }
            if (answer is RealRead<T>.NoAnswer no) log($"Flightradar24 {Name(call)}: {no.Why}");
            return answer;
        }
        finally { _one.Release(); }
    }

    /// <summary>A call to the free source: counted against the 500 a day whatever the answer, a 429 held.</summary>
    public async Task<RealRead<T>> AdsbAsync<T>(string call, Func<IAdsbLolSource, CancellationToken, Task<RealRead<T>>> ask, CancellationToken ct)
    {
        static RealRead<T> No(RealReason why, TimeSpan? after = null) => new RealRead<T>.NoAnswer(why, after);
        await _one.WaitAsync(ct);
        try
        {
            if (!await Settle()) return No(RealReason.StoreUnavailable);
            var now = system.GetUtcNow();
            var seen = await store.Use(s => (Today: s.CallsBetween("adsblol", RealWorldBudget.Day(now), now.AddMilliseconds(1)), Held: s.HeldUntil("adsblol")));
            if (seen is not RealRead<(int Today, DateTimeOffset? Held)>.Got g) return No(RealReason.StoreUnavailable);
            if (RealWorldBudget.AdsbLol(g.Value.Today, g.Value.Held, now) is { } refused)
            {
                log($"adsblol {call} not sent: {refused.Why}");
                return No(refused.Why == "dailyLimit" ? RealReason.DailyLimit : RealReason.RateLimited, (refused.Until ?? now) - now);
            }
            var answer = await ask(adsb, ct);
            now = system.GetUtcNow();
            await Write(s =>
            {
                s.SaveCall("adsblol", call, 0, now);
                if (answer is RealRead<T>.NoAnswer { Why: RealReason.RateLimited, RetryAfter: var after, Held: null or { Why: Outside.OutsideWhy.Refused } }) s.Hold("adsblol", now + (after ?? NoRetryAfter));
                return 0;
            });
            if (answer is RealRead<T>.NoAnswer no) log($"adsblol {call}: {no.Why}");
            return answer;
        }
        finally { _one.Release(); }
    }

    private static string Name(Fr24Call call) => char.ToLowerInvariant(call.ToString()[0]) + call.ToString()[1..];
}
