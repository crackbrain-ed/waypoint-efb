namespace WayPoint.Core.Insights;

/// <summary>The one place that says which flights are the same route: the same from, the same airport landed at and the same type.</summary>
public static class SameRoute
{
    /// <summary>False also when the route or the type of one of them can't be told.</summary>
    public static bool Is(BookRow a, BookRow b) =>
        a is { Flight.Departure: { } from, End: { } end, Aircraft: { } type } && b.Flight.Departure == from && b.End == end && b.Aircraft == type;

    /// <summary>The flights of the row's route up to and with it, in the order they are given. Empty when its route or its type can't be told.</summary>
    /// <param name="rows">Oldest first.</param>
    public static IReadOnlyList<BookRow> UpTo(IReadOnlyList<BookRow> rows, BookRow row)
    {
        List<BookRow> same = [];
        foreach (var r in rows)
        {
            if (Is(row, r)) same.Add(r);
            if (ReferenceEquals(r, row)) break;
        }
        return same;
    }
}
