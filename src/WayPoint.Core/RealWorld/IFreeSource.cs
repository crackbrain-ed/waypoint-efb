using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.RealWorld;

/// <summary>The free source: no key. A route for a callsign, the aircraft live, its recent trace.</summary>
public interface IFreeSource
{
    RealSource Of { get; }
    /// <summary>Got(null): it knows no such flight.</summary>
    Task<RealRead<RealRoute?>> RouteAsync(string callsign, double? lat, double? lon, CancellationToken ct);
    /// <summary>Got(null): not seen right now.</summary>
    Task<RealRead<RealLive?>> LiveAsync(string callsign, CancellationToken ct);
    Task<RealRead<IReadOnlyList<RealTrackPoint>>> RecentTraceAsync(string hex, CancellationToken ct);
}
