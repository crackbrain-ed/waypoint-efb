namespace WayPoint.Core.RealWorld;

/// <summary>The free source: no key. A route for a callsign, the aircraft live, its recent trace.</summary>
public interface IAdsbLolSource
{
    Task<RealRead<RealRoute?>> RouteAsync(string callsign, double? lat, double? lon, CancellationToken ct);
    /// <summary>Got(null): not seen right now.</summary>
    Task<RealRead<AdsbLive?>> LiveAsync(string callsign, CancellationToken ct);
    Task<RealRead<IReadOnlyList<RealTrackPoint>>> RecentTraceAsync(string hex, CancellationToken ct);
}
