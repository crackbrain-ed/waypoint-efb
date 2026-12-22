using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.RealWorld;

/// <param name="Key">What its answers and calls are saved under. It never changes.</param>
/// <param name="Name">As it is said to the pilot and in the log.</param>
/// <param name="Credit">Shown wherever its data is; null when it asks for none.</param>
public sealed record RealSource(string Key, string Name, string? Credit = null);

/// <summary>The source that is asked with the pilot's own key: the four calls the twin needs.</summary>
public interface IKeyedSource
{
    RealSource Of { get; }
    Task<RealRead<CreditUsage>> UsageAsync(SecretKey key, CancellationToken ct);
    Task<RealRead<IReadOnlyList<RealFlightSummary>>> LightAsync(SecretKey key, string origin, string destination, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct);
    /// <summary>Got(null) is an empty answer.</summary>
    Task<RealRead<RealFlightSummary?>> FullAsync(SecretKey key, string id, CancellationToken ct);
    Task<RealRead<IReadOnlyList<RealTrackPoint>>> TrackAsync(SecretKey key, string id, CancellationToken ct);
}
