namespace WayPoint.Core.RealWorld;

/// <summary>Flightradar24's official API: the four calls the twin needs.</summary>
public interface IFr24Source
{
    Task<RealRead<Fr24Usage>> UsageAsync(Fr24Key key, CancellationToken ct);
    Task<RealRead<IReadOnlyList<RealFlightSummary>>> LightAsync(Fr24Key key, string origin, string destination, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct);
    /// <summary>Got(null) is an empty answer.</summary>
    Task<RealRead<RealFlightSummary?>> FullAsync(Fr24Key key, string fr24Id, CancellationToken ct);
    Task<RealRead<IReadOnlyList<RealTrackPoint>>> TrackAsync(Fr24Key key, string fr24Id, CancellationToken ct);
}
