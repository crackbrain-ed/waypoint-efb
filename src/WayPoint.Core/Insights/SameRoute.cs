namespace WayPoint.Core.Insights;

/// <summary>The one place that says which flights are the same route: the same from, the same to and the same type.</summary>
public static class SameRoute
{
    /// <summary>The flights of the row's route up to and with it, in the order they are given. Empty when its route or its type can't be told.</summary>
    /// <param name="rows">Oldest first.</param>
    public static IReadOnlyList<BookRow> UpTo(IReadOnlyList<BookRow> rows, BookRow row)
    {
        if (row is not { Flight.Departure: { } from, To: { } to, Aircraft: { } type }) return [];
        List<BookRow> same = [];
        foreach (var r in rows)
        {
            if (r.Flight.Departure == from && r.To == to && r.Aircraft == type) same.Add(r);
            if (ReferenceEquals(r, row)) break;
        }
        return same;
    }
}
