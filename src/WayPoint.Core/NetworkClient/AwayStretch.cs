namespace WayPoint.Core.NetworkClient;

/// <summary>A stretch of a flight flown off the network, kept with the flight: times and shares of the plan route, and nothing else.</summary>
/// <param name="From">Off the network since.</param>
/// <param name="To">Seen on it again, or the end of the flight; null when neither was seen.</param>
/// <param name="FromShare">Of the plan route, 0 to 1: where the aircraft was when it was noticed. This and the next are null when it could not be placed.</param>
/// <param name="SinceUnknown">It began before <paramref name="From"/>, while wayPoint was closed, or the sim was.</param>
public sealed record AwayStretch(DateTimeOffset From, DateTimeOffset? To, double? FromShare, double? ToShare, bool SinceUnknown = false);
