using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>The real flight of the booked route, as the header says it. The page builds the words.</summary>
/// <param name="Source">The source's key.</param>
/// <param name="Outcome">found, route, none or cantTell.</param>
/// <param name="Why">Set for cantTell.</param>
/// <param name="Day">The real flight's day; for the free source only when it was seen live now.</param>
/// <param name="OffAt">The real take-off while its raw row is kept; null once purged or not known.</param>
/// <param name="Attribution">Shown whenever the free source was used.</param>
public sealed record TwinView(
    string Source, string Outcome, string? Why, string? Number, string? Type, DateOnly? Day, DateOnly? PlannedDay,
    DateTimeOffset? OffAt, bool SeenLive, string? Attribution);

/// <param name="State">available, done, noTrack or cantTell.</param>
/// <param name="Credits">40 for the source with a key, 0 for the free source.</param>
public sealed record CompareOffer(string State, int Credits);

/// <summary>From the raw full-summary row while it is kept. A null is a value that can't be told.</summary>
public sealed record RealSummaryView(
    DateTimeOffset? TakeOffAt, DateTimeOffset? LandedAt, string? RunwayOff, string? RunwayOn, double? DistanceNm, double? AirMinutes);

/// <summary>The three lines as altitude over distance along each one's own path. No position goes to the page.</summary>
public sealed record RealProfileView(
    IReadOnlyList<DistancePoint> Flown, IReadOnlyList<DistancePoint> Plan, IReadOnlyList<DistancePoint> Real);

public sealed record RealDebriefView(
    string Source, string Outcome, string? Number, string? Type, DateOnly? Day, RealSummaryView? Summary, CompareOffer Compare,
    IReadOnlyList<RealWorld.ComparisonLine> Lines, RealProfileView? Profile, string? Attribution);
