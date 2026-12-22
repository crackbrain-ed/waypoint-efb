using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.RealWorld;

/// <summary>The one place a reason becomes the word the twin record keeps.</summary>
public static class RealWhy
{
    public static string Of(RealReason why) => why switch
    {
        RealReason.BadKey => "badKey",
        RealReason.NoCredits => "noCredits",
        RealReason.RateLimited => "rateLimited",
        RealReason.Timeout or RealReason.Unreachable => "unreachable",
        RealReason.BadAnswer => "badAnswer",
        // No record keeps it.
        RealReason.NotInUse => "notInUse",
        RealReason.Ceiling => "ceiling",
        RealReason.DailyLimit => "dailyLimit",
        RealReason.SettingsUnread => "settingsUnread",
        RealReason.StoreUnavailable => "storeUnavailable",
        _ => "noKey",
    };
}

/// <summary>What to look for: the booked route and the planned take-off (UTC), and the plan's callsign and origin position.</summary>
public sealed record TwinAsk(string FlightId, string Origin, string Destination, DateTimeOffset PlannedOff, string? Callsign,
    double? OriginLat, double? OriginLon, bool RetryUsed = false);

/// <param name="OffAt">The real take-off, from the raw row; null when not known.</param>
/// <param name="Attribution">Shown under the line whenever the free source's data is shown; none for a look-up that failed.</param>
public sealed record TwinFound(TwinRecord Record, DateTimeOffset? OffAt, string? Attribution)
{
    /// <summary>Nothing was asked, as the source's plugin is not in use. Nothing of it is kept, so the flight is still to be looked up.</summary>
    public bool NotInUse { get; init; }
}

/// <summary>Finds the real flight of a booked route: with a key the source that takes it, the free source without one.</summary>
public sealed class TwinFinder(RealWorldCalls calls, IRealStore store, TimeProvider system)
{
    public Task<TwinFound> FindAsync(TwinAsk ask, CancellationToken ct) => calls.HasKey ? ViaKeyed(ask, ct) : ViaFree(ask, ct);

    private async Task<TwinFound> ViaKeyed(TwinAsk ask, CancellationToken ct)
    {
        foreach (var (from, to) in TwinMatch.Days(ask.PlannedOff, system.GetUtcNow()))
        {
            switch (await calls.LightAsync(ask.Origin, ask.Destination, from, to, ct))
            {
                case RealRead<IReadOnlyList<RealFlightSummary>>.NoAnswer no:
                    return await Failed(ask, calls.Keyed.Key, no.Why);
                case RealRead<IReadOnlyList<RealFlightSummary>>.Got got when TwinMatch.Closest(got.Value, ask.PlannedOff) is { } twin:
                    var record = Record(ask, calls.Keyed.Key, "found", null) with
                    {
                        LookedAt = got.ReceivedAt, Number = twin.Flight ?? twin.Callsign, Type = twin.Type, Day = DateOnly.FromDateTime(twin.TakeOff!.Value.UtcDateTime),
                    };
                    return await Save(ask, record, null, new Raw(RealRows.Flight, calls.Keyed.Key, RealRows.Text(calls.Keyed.Key, twin), twin.TakeOff, got.ReceivedAt));
            }
        }
        return await Save(ask, Record(ask, calls.Keyed.Key, "none", null), null);
    }

    private async Task<TwinFound> ViaFree(TwinAsk ask, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ask.Callsign)) return await Save(ask, Record(ask, calls.Free.Key, "cantTell", "noCallsign"), null);
        var callsign = ask.Callsign.Trim().ToUpperInvariant();
        var routed = await calls.FreeAsync("routeset", (a, c) => a.RouteAsync(callsign, ask.OriginLat, ask.OriginLon, c), ct);
        if (routed is RealRead<RealRoute?>.NoAnswer no) return await Failed(ask, calls.Free.Key, no.Why);
        var got = (RealRead<RealRoute?>.Got)routed;
        if (got.Value is not { } found || !string.Equals(found.Origin, ask.Origin, StringComparison.OrdinalIgnoreCase) || !string.Equals(found.Destination, ask.Destination, StringComparison.OrdinalIgnoreCase))
            return await Save(ask, Record(ask, calls.Free.Key, "none", null), calls.Free.Credit);
        var record = Record(ask, calls.Free.Key, "route", null) with { Number = callsign };
        var rows = new List<Raw> { new(RealRows.Free(calls.Free.Key, RealRows.Route), calls.Free.Key, RealRows.Text(calls.Free.Key, found), null, got.ReceivedAt) };
        var live = await calls.FreeAsync("live", (a, c) => a.LiveAsync(callsign, c), ct);
        if (live is RealRead<RealLive?>.Got seen)
        {
            record = record with { LiveLooked = true };
            if (seen.Value is { } plane)
            {
                record = record with { Type = plane.Type, Day = DateOnly.FromDateTime(system.GetUtcNow().UtcDateTime) };
                rows.Add(new(RealRows.Free(calls.Free.Key, RealRows.Live), calls.Free.Key, RealRows.Text(calls.Free.Key, plane), null, seen.ReceivedAt));
            }
        }
        return await Save(ask, record, calls.Free.Credit, rows.ToArray());
    }

    private async Task<TwinFound> Failed(TwinAsk ask, string source, RealReason why)
    {
        var record = Record(ask, source, "cantTell", RealWhy.Of(why));
        return why == RealReason.NotInUse ? new(record, null, null) { NotInUse = true } : await Save(ask, record, null);
    }

    private static string Route(TwinAsk a) => a.Origin + "-" + a.Destination;

    private TwinRecord Record(TwinAsk ask, string source, string outcome, string? why) =>
        new(system.GetUtcNow(), source, outcome, why, null, null, null, Route(ask), ask.RetryUsed, false, false, 0, null,
            DateOnly.FromDateTime(ask.PlannedOff.UtcDateTime));

    private sealed record Raw(string Kind, string Provider, string Body, DateTimeOffset? Off, DateTimeOffset At);

    private async Task<TwinFound> Save(TwinAsk ask, TwinRecord record, string? attribution, params Raw[] raw)
    {
        var saved = await store.Use(s =>
        {
            foreach (var r in raw) s.SaveReal(ask.FlightId, r.Provider, r.Kind, r.Body, attribution, r.At);
            s.SaveTwin(ask.FlightId, record);
            return 0;
        });
        if (saved is not RealRead<int>.Got)
            return new TwinFound(record with { Outcome = "cantTell", Why = "storeUnavailable" }, null, null);
        return new TwinFound(record, raw.FirstOrDefault(r => r.Off is not null)?.Off, attribution);
    }
}
