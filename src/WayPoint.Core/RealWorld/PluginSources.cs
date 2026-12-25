using System.Collections.Immutable;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.RealWorld;

/// <summary>
/// A source that a plugin fills: the plugin says what to ask and reads the answer, both behind its guard, and the call in
/// between is the core's own. Without a question from the plugin nothing is asked. What it read is held to <see cref="RealLimits"/>.
/// </summary>
/// <param name="declared">What the plugin declares, also when it was refused or has failed: then every answer is <see cref="RealReason.NotInUse"/>.</param>
public abstract class PluginSource<TPart>(PluginManifest declared, PluginRegistry plugins, IRealAsk ask, Action<string>? log) where TPart : class, IRealFlights
{
    private readonly Filled<TPart>? _part = plugins.Filling<TPart>().FirstOrDefault(p => p.Plugin.Id == declared.Id);

    public RealSource Of { get; } = new(declared.Id, declared.Name, declared.Keeps?.Credit);

    protected bool Invented => ask.Invented;

    /// <summary>What came of a check; null when the answer can't be used.</summary>
    protected sealed record Held<T>(T Value);

    protected async Task<RealRead<TValue>> Get<TRead, TValue>(string call, SecretKey? key, Func<TPart, Answer<OutsideQuestion>> question,
        Func<TPart, string, Answer<TRead>> read, Func<TRead, DateTimeOffset, Held<TValue>?> check, CancellationToken ct) where TRead : notnull
    {
        // Its site and its key hang on the manifest that was checked at the start.
        if (_part is not { Plugin.Manifest: { } manifest } part || !(await part.AskAsync((p, _) => Task.FromResult(question(p)), ct)).Is(out var asked))
            return new RealRead<TValue>.NoAnswer(RealReason.NotInUse);
        var what = $"{Of.Name} {call}";
        var answer = await ask.AskAsync(manifest, asked, key, what, ct);
        if (answer is RealRead<string>.NoAnswer no) return new RealRead<TValue>.NoAnswer(no.Why, no.RetryAfter, no.Held);
        var got = (RealRead<string>.Got)answer;
        // Asked before a switch went off: its answer is read all the same, or it would have been paid for nothing.
        if ((await part.AskAsync((p, _) => Task.FromResult(read(p, got.Value)), ct, kept: true)).Is(out var said) && check(said, got.ReceivedAt) is { } held)
            return new RealRead<TValue>.Got(held.Value, got.ReceivedAt);
        log?.Invoke($"{what}: answer not read");
        return new RealRead<TValue>.NoAnswer(RealReason.BadAnswer);
    }

    protected Task<RealRead<IReadOnlyList<RealTrackPoint>>> Track(string call, SecretKey? key, string id, CancellationToken ct) =>
        Get(call, key, p => p.AskTrack(id), (p, text) => p.ReadTrack(text),
            (points, _) => RealCheck.Points(points) is { } held ? new Held<IReadOnlyList<RealTrackPoint>>(held) : null, ct);
}

/// <summary>The one that is asked with the pilot's key.</summary>
public sealed class KeyedPluginSource(PluginManifest declared, PluginRegistry plugins, IRealAsk ask, Action<string>? log = null)
    : PluginSource<IFindsFlights>(declared, plugins, ask, log), IKeyedSource
{
    public Task<RealRead<CreditUsage>> UsageAsync(SecretKey key, CancellationToken ct) =>
        Get("usage", key, p => p.AskUsage(), (p, text) => p.ReadUsage(text),
            (u, at) => new Held<CreditUsage>(new(u.CreditsLast30Days is >= 0 and <= RealLimits.MostCredits ? u.CreditsLast30Days : null, at)), ct);

    public Task<RealRead<IReadOnlyList<RealFlightSummary>>> LightAsync(SecretKey key, string origin, string destination,
        DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
        Get("light", key, p => p.AskFlights(origin, destination, from, to, limit), (p, text) => p.ReadFlights(text), (all, _) =>
        {
            var flights = RealCheck.Flights(all);
            return new Held<IReadOnlyList<RealFlightSummary>>(Invented ? [.. flights.Where(f => f.TakeOff is { } off && off >= from && off <= to).Take(limit)] : flights);
        }, ct);

    public Task<RealRead<RealFlightSummary?>> FullAsync(SecretKey key, string id, CancellationToken ct) =>
        Get("full", key, p => p.AskSummary(id), (p, text) => p.ReadSummary(text), (all, _) => new Held<RealFlightSummary?>(RealCheck.Flights(all).FirstOrDefault()), ct);

    public Task<RealRead<IReadOnlyList<RealTrackPoint>>> TrackAsync(SecretKey key, string id, CancellationToken ct) => Track("track", key, id, ct);
}

/// <summary>The one without a key.</summary>
public sealed class FreePluginSource(PluginManifest declared, PluginRegistry plugins, IRealAsk ask, Action<string>? log = null)
    : PluginSource<IKnowsRoutes>(declared, plugins, ask, log), IFreeSource
{
    public Task<RealRead<RealRoute?>> RouteAsync(string callsign, double? lat, double? lon, CancellationToken ct) =>
        Get("route", null, p => p.AskRoute(callsign, lat, lon), (p, text) => p.ReadRoute(text, callsign), (r, _) => new Held<RealRoute?>(RealCheck.Route(r)), ct);

    public Task<RealRead<RealLive?>> LiveAsync(string callsign, CancellationToken ct) =>
        Get("live", null, p => p.AskLive(callsign), (p, text) => p.ReadLive(text), (all, _) => new Held<RealLive?>(RealCheck.Live(all)), ct);

    public Task<RealRead<IReadOnlyList<RealTrackPoint>>> RecentTraceAsync(string hex, CancellationToken ct) => Track("trace", null, hex, ct);
}

/// <summary>What a plugin read, held to <see cref="RealLimits"/>: what is no number, too long or too much is left out.</summary>
internal static class RealCheck
{
    private static bool Fits(string? text, int longest) => text is { Length: > 0 } && text.Length <= longest && !text.Any(char.IsControl);

    private static string? Text(string? text) => Fits(text, RealLimits.LongestText) ? text : null;

    private static double? In(double? value, double most) => value is { } v && WeatherLimits.In(v, 0, most) ? v : null;

    public static IReadOnlyList<RealFlightSummary> Flights(ImmutableList<RealFlightSummary> all) =>
    [
        .. all.Where(f => f is not null && Fits(f.Id, RealLimits.LongestId) && Text(f.Origin) is not null && Text(f.Destination) is not null).Take(RealLimits.MostFlights)
            .Select(f => f with
            {
                Flight = Text(f.Flight), Callsign = Text(f.Callsign), Type = Text(f.Type), Registration = Text(f.Registration),
                RunwayTakeOff = Text(f.RunwayTakeOff), RunwayLanded = Text(f.RunwayLanded),
                DistanceKm = In(f.DistanceKm, RealLimits.MostKm), FlightTimeSeconds = In(f.FlightTimeSeconds, RealLimits.MostSeconds),
            }),
    ];

    /// <summary>Null for more points than are taken: a part of a track would tell the wrong times.</summary>
    public static IReadOnlyList<RealTrackPoint>? Points(ImmutableList<RealTrackPoint> all) => all.Count > RealLimits.MostPoints ? null :
    [
        .. all.Where(p => p is not null && WeatherLimits.In(p.Lat, -90, 90) && WeatherLimits.In(p.Lon, -180, 180)).Select(p => p with
        {
            AltitudeFt = p.AltitudeFt is >= RealLimits.LowestFt and <= RealLimits.HighestFt ? p.AltitudeFt : null,
            GroundSpeedKt = p.GroundSpeedKt is >= 0 and <= RealLimits.MostKt ? p.GroundSpeedKt : null,
        }),
    ];

    /// <summary>Null when it names no airports.</summary>
    public static RealRoute? Route(RealRoute route) =>
        Text(route.Origin) is not null && Text(route.Destination) is not null && Text(route.Callsign) is not null ? route : null;

    public static RealLive? Live(ImmutableList<RealLive> all) => all.FirstOrDefault() is { } first && Fits(first.Hex, RealLimits.LongestId)
        ? first with { Callsign = Text(first.Callsign), Type = Text(first.Type) } : null;
}
