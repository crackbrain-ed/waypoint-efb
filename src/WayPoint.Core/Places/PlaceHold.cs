namespace WayPoint.Core.Places;

/// <summary>The place whose name is shown: one that held for 3 s, so that a line only crossed is not named.</summary>
public sealed record PlaceHold
{
    public static readonly TimeSpan Time = TimeSpan.FromSeconds(3);
    public static readonly PlaceHold Empty = new();

    public Place? Shown { get; private init; }
    private Place? Read { get; init; }
    private DateTimeOffset ReadAt { get; init; }
    private DateTimeOffset Since { get; init; }
    private DateTimeOffset ShownReadAt { get; init; }

    /// <param name="at">The sample's own time. Across a gap longer than the hold nothing is counted.</param>
    /// <param name="place">Null, not read: nothing is shown from here on.</param>
    public PlaceHold Next(DateTimeOffset at, Place? place)
    {
        if (place is null) return Empty;
        var since = place == Read && at >= ReadAt && at - ReadAt <= Time ? Since : at;
        // The name before stays until the new one has held; between places that change too fast for that, it goes.
        var shown = at - since >= Time ? place
            : place == Shown || (since >= ShownReadAt && since - ShownReadAt < Time) ? Shown : null;
        return new() { Shown = shown, Read = place, ReadAt = at, Since = since, ShownReadAt = place == shown ? at : ShownReadAt };
    }
}
