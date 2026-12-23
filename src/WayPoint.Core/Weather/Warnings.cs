namespace WayPoint.Core.Weather;

/// <summary>One warning (SIGMET) for an area: severe turbulence or thunderstorms, in values.</summary>
/// <param name="Kind">turbulence or storms.</param>
/// <param name="FromFt">Null: from the ground.</param>
/// <param name="ToFt">Null: no upper level is told. Without both the warning doesn't tell its level.</param>
public sealed record AreaWarning(string Kind, double? FromFt, double? ToFt, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<(double Lat, double Lon)> Area)
{
    public bool LevelTold => FromFt is not null || ToFt is not null;
}

/// <summary>What is made of a warning.</summary>
public static class WarningDocument
{
    /// <summary>On a flat map around the point, the short way round the earth.</summary>
    public static bool Holds(IReadOnlyList<(double Lat, double Lon)> area, double lat, double lon)
    {
        static double Wrap(double degrees) => degrees - 360 * Math.Round(degrees / 360);
        var x = Wrap(lon - area[0].Lon);
        // Each corner by the short way from the one before, so an area across the 180th meridian stays in one piece.
        var xs = new double[area.Count];
        for (var i = 1; i < area.Count; i++) xs[i] = xs[i - 1] + Wrap(area[i].Lon - area[i - 1].Lon);
        foreach (var at in (double[])[x - 360, x, x + 360])
        {
            var inside = false;
            for (int i = 0, j = area.Count - 1; i < area.Count; j = i++)
                if (area[i].Lat > lat != area[j].Lat > lat && at < (xs[j] - xs[i]) * (lat - area[i].Lat) / (area[j].Lat - area[i].Lat) + xs[i]) inside = !inside;
            if (inside) return true;
        }
        return false;
    }
}
