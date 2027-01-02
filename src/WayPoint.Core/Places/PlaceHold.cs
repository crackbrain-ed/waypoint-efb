using WayPoint.Core.Sim;

namespace WayPoint.Core.Places;

/// <summary>The place whose name is shown: one that held for 3 s, so that a line only crossed is not named. For the eye only, no stage reads it.</summary>
public sealed record PlaceHold
{
    public static readonly TimeSpan Time = TimeSpan.FromSeconds(3);
    /// <summary>The next reading, and not the same moment once more.</summary>
    private static readonly TimeSpan OneReading = TimeSpan.FromSeconds(0.5);
    public static readonly PlaceHold Empty = new();

    public Place? Shown { get; private init; }
    private Place? Read { get; init; }
    private DateTimeOffset ReadAt { get; init; }
    private DateTimeOffset Since { get; init; }
    private DateTimeOffset ShownReadAt { get; init; }
    /// <summary>Since the place shown was last read, nothing but taxiways was.</summary>
    private bool OnlyTaxiways { get; init; }

    /// <summary>A place that needs no time to hold.</summary>
    public static PlaceHold Of(DateTimeOffset at, Place place) => new() { Shown = place, Read = place, ReadAt = at, Since = at, ShownReadAt = at };

    /// <summary>From one taxiway to another the new one shows at its second reading, once the aircraft rolls along it.</summary>
    public PlaceHold Next(DateTimeOffset at, Place? place, IReadOnlyList<AirportMap> maps, SimSample sample)
    {
        var onto = place is { Kind: PlaceKind.Taxiway } && OnlyTaxiways && place != Shown
            && Shown is { Kind: PlaceKind.Taxiway } from && PlaceFinder.RollsOnto(maps, sample, from);
        var next = Next(at, place, onto ? OneReading : Time);
        return next with { OnlyTaxiways = place is { Kind: PlaceKind.Taxiway } && (OnlyTaxiways || place == next.Shown) };
    }

    /// <param name="at">The sample's own time. Across a gap longer than the hold nothing is counted.</param>
    /// <param name="place">Null, not read: nothing is shown from here on.</param>
    public PlaceHold Next(DateTimeOffset at, Place? place) => Next(at, place, Time);

    private PlaceHold Next(DateTimeOffset at, Place? place, TimeSpan hold)
    {
        if (place is null) return Empty;
        var since = place == Read && at >= ReadAt && at - ReadAt <= Time ? Since : at;
        // The name before stays until the new one has held; between places that change too fast for that, it goes.
        var shown = at - since >= hold ? place
            : place == Shown || (since >= ShownReadAt && since - ShownReadAt < Time) ? Shown : null;
        return new() { Shown = shown, Read = place, ReadAt = at, Since = since, ShownReadAt = place == shown ? at : ShownReadAt };
    }
}
