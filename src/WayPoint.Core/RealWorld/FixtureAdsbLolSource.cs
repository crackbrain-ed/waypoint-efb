namespace WayPoint.Core.RealWorld;

/// <summary>The free source from a folder of invented answers: route/CALLSIGN.json, live/CALLSIGN.json, trace/HEX.json.</summary>
public sealed class FixtureAdsbLolSource(string folder, TimeProvider? clock = null) : IAdsbLolSource
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public Task<RealRead<RealRoute?>> RouteAsync(string callsign, double? lat, double? lon, CancellationToken ct) =>
        Task.FromResult<RealRead<RealRoute?>>(Read($"route/{Safe(callsign)}.json") is { } t
            ? AdsbLolDocument.Route(t, callsign) is { } r ? new RealRead<RealRoute?>.Got(r.Origin is null ? null : r, _clock.GetUtcNow())
                : new RealRead<RealRoute?>.NoAnswer(RealReason.BadAnswer)
            : new RealRead<RealRoute?>.Got(null, _clock.GetUtcNow()));

    public Task<RealRead<AdsbLive?>> LiveAsync(string callsign, CancellationToken ct) =>
        Task.FromResult<RealRead<AdsbLive?>>(Read($"live/{Safe(callsign)}.json") is { } t
            ? AdsbLolDocument.TryLive(t, out var live) ? new RealRead<AdsbLive?>.Got(live, _clock.GetUtcNow()) : new RealRead<AdsbLive?>.NoAnswer(RealReason.BadAnswer)
            : new RealRead<AdsbLive?>.Got(null, _clock.GetUtcNow()));

    public Task<RealRead<IReadOnlyList<RealTrackPoint>>> RecentTraceAsync(string hex, CancellationToken ct) =>
        Task.FromResult<RealRead<IReadOnlyList<RealTrackPoint>>>(Read($"trace/{Safe(hex)}.json") is { } t
            ? AdsbLolDocument.Trace(t) is { } p ? new RealRead<IReadOnlyList<RealTrackPoint>>.Got(p, _clock.GetUtcNow()) : new RealRead<IReadOnlyList<RealTrackPoint>>.NoAnswer(RealReason.BadAnswer)
            : new RealRead<IReadOnlyList<RealTrackPoint>>.Got([], _clock.GetUtcNow()));

    private static string Safe(string id) => new(id.Where(char.IsLetterOrDigit).ToArray());

    private string? Read(string relative)
    {
        try { return File.ReadAllText(Path.Combine(folder, relative)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
