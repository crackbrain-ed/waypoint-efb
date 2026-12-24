namespace WayPoint.Core.Plugins.Contracts;

/// <summary>An area on the map, without heights: what it holds is only ever likely in the sector. It can't be changed once it is made.</summary>
public sealed class Outline
{
    private readonly double[][][] _polygons;
    private readonly (double West, double South, double East, double North)[] _boxes;

    /// <param name="polygons">Each the rings of one area, the first its outside; a ring is longitude, latitude, and so on.</param>
    /// <exception cref="ArgumentException">A ring is no area, or a number is not on the map.</exception>
    public Outline(string id, IReadOnlyList<IReadOnlyList<IReadOnlyList<double>>> polygons)
    {
        (Id, _polygons) = (id, [.. polygons.Select(p => p.Select(Ring).ToArray())]);
        if (_polygons.Any(p => p.Length == 0) || _polygons.Sum(p => p.Sum(r => r.Length / 2)) > NetworkLimits.MostCorners) throw new ArgumentException("not an area", nameof(polygons));
        _boxes = [.. _polygons.Select(p =>
        {
            var (lons, lats) = (p[0].Where((_, i) => i % 2 == 0).ToList(), p[0].Where((_, i) => i % 2 == 1).ToList());
            return (lons.Min(), lats.Min(), lons.Max(), lats.Max());
        })];
    }

    private static double[] Ring(IReadOnlyList<double> ring)
    {
        double[] own = [.. ring];
        for (var i = 0; i < own.Length; i++)
            if (!NetworkLimits.In(own[i], i % 2 == 0 ? -180 : -90, i % 2 == 0 ? 180 : 90)) throw new ArgumentException("not on the map", nameof(ring));
        return own.Length % 2 == 0 && own.Length / 2 >= NetworkLimits.FewestCorners ? own : throw new ArgumentException("not a ring", nameof(ring));
    }

    public string Id { get; }

    /// <summary>From a place to the corner that is farthest from it.</summary>
    internal double FarthestNm(double lat, double lon) =>
        _polygons.Max(p => Enumerable.Range(0, p[0].Length / 2).Max(i => Sim.Geo.DistanceNm(lat, lon, p[0][2 * i + 1], p[0][2 * i])));

    /// <summary>False when nothing between these four can be in it.</summary>
    internal bool Meets(double west, double south, double east, double north) =>
        _boxes.Any(b => b.West <= east && b.East >= west && b.South <= north && b.North >= south);

    public bool Holds(double lat, double lon)
    {
        for (var i = 0; i < _polygons.Length; i++)
        {
            var box = _boxes[i];
            if (lon < box.West || lon > box.East || lat < box.South || lat > box.North) continue;
            var inside = false;
            // Crossings of a line to the north, holes counted with the outside.
            foreach (var ring in _polygons[i])
                for (int a = 0, b = ring.Length - 2; a < ring.Length; b = a, a += 2)
                    if (ring[a] > lon != ring[b] > lon
                        && lat < (ring[b + 1] - ring[a + 1]) * (lon - ring[a]) / (ring[b] - ring[a]) + ring[a + 1]) inside = !inside;
            if (inside) return true;
        }
        return false;
    }
}
