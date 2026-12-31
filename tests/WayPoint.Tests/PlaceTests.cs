using System.Text.Json;
using WayPoint.Core.Airports;
using WayPoint.Core.Places;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using Xunit;

namespace WayPoint.Tests;

public class PlaceTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;
    internal static readonly (AirportMap Map, List<(double At, SimSample Sample)> Track) Flown = Load();

    // ---- the names

    [Theory]
    [InlineData(10, 7, 0, "Gate 7")]
    [InlineData(1, 25, 0, "Parking 25")]
    [InlineData(6, 12, 12, "S Parking 12A")]
    [InlineData(9, 39, 0, "NW Parking 39")]
    [InlineData(13, 12, 0, "Gate B12")]
    [InlineData(37, 1, 13, "Gate Z1B")]
    [InlineData(0, 4, 0, "Stand 4")]
    [InlineData(0, 4, 12, "Stand 4A")]
    [InlineData(0, 0, 0, null)]
    [InlineData(1, 0, 0, null)]
    [InlineData(13, 0, 0, null)]
    [InlineData(38, 4, 0, null)]
    [InlineData(-1, 4, 0, null)]
    [InlineData(1, 4, 38, null)]
    [InlineData(1, 4, 3, null)]
    public void A_stand_has_the_sims_own_name_or_none(int word, int number, int suffix, string? name) =>
        Assert.Equal(name, PlaceName.Stand(new(3, word, suffix, number, 0, 18, 0, 0)));

    [Theory]
    [InlineData("J", "Taxiway J")]
    [InlineData("A1", "Taxiway A1")]
    [InlineData("N-E", "Taxiway N-E")]
    [InlineData("A123", null)]
    [InlineData("33", null)]
    [InlineData("4B", null)]
    [InlineData("25 out", null)]
    [InlineData("", null)]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public void A_taxiway_is_named_only_by_a_short_sign_that_begins_with_a_letter(string? sign, string? name) =>
        Assert.Equal(name, PlaceName.Taxiway(sign));

    [Theory]
    [InlineData(9, 0, "Runway 09")]
    [InlineData(27, 1, "Runway 27L")]
    [InlineData(36, 3, "Runway 36C")]
    [InlineData(37, 0, "Runway N")]
    [InlineData(38, 4, "Runway NE")]
    [InlineData(44, 0, "Runway NW")]
    [InlineData(0, 0, null)]
    [InlineData(45, 0, null)]
    [InlineData(9, 7, null)]
    public void A_runway_is_named_as_the_sim_numbers_it(int number, int designator, string? name) =>
        Assert.Equal(name, PlaceName.Runway(new(number, designator)));

    // ---- the way that was flown

    [Fact]
    public void The_places_follow_the_way_that_was_flown()
    {
        var seen = new List<string>();
        foreach (var (_, sample) in Flown.Track)
        {
            var place = PlaceFinder.Find([Flown.Map], sample)!;
            Assert.Equal("XEXA", place.Airport);
            var text = place.Name ?? place.Kind.ToString();
            if (seen.LastOrDefault() != text) seen.Add(text);
        }
        Assert.Equal(["Parking 25", "None", "Taxiway J", "Taxiway R", "Taxiway J", "Taxiway", "Taxiway J", "Taxiway B", "None", "Taxiway A",
            "Runway 09", "None", "Taxiway E", "Taxiway H", "Taxiway L", "Taxiway H", "Taxiway L", "None", "Taxiway H", "None", "Taxiway H",
            "Taxiway K", "Taxiway M", "Taxiway", "None", "Stand 4A", "Stand 4"], seen);
    }

    [Fact]
    public void Lines_only_crossed_are_never_shown()
    {
        var (hold, seen) = (PlaceHold.Empty, new List<string>());
        foreach (var (at, sample) in Flown.Track)
        {
            hold = hold.Next(T0.AddSeconds(at), PlaceFinder.Find([Flown.Map], sample));
            if (hold.Shown?.Name is { } name && seen.LastOrDefault() != name) seen.Add(name);
        }
        Assert.Equal(["Parking 25", "Taxiway J", "Taxiway B", "Runway 09", "Taxiway E", "Taxiway H", "Taxiway K", "Stand 4"], seen);
    }

    [Fact]
    public void A_stand_that_is_rolled_over_is_a_place_but_the_aircraft_does_not_stand()
    {
        var over = Flown.Track.Where(t => PlaceFinder.Find([Flown.Map], t.Sample)!.Name == "Stand 4A").ToList();
        Assert.NotEmpty(over);
        Assert.All(over, t => Assert.InRange(t.Sample.GroundSpeedKt!.Value, 5, 12));
        Assert.InRange(Flown.Track[^1].Sample.GroundSpeedKt!.Value, 0, 1);
    }

    [Fact]
    public void The_runways_heading_tells_a_crossing_from_a_line_up()
    {
        var off = Flown.Track.Select(t => (t.Sample, Place: PlaceFinder.Find([Flown.Map], t.Sample)!)).Where(t => t.Place.Kind == PlaceKind.Runway)
            .Select(t => Math.Abs(Geo.TurnDeg(t.Place.RunwayHeadingDeg!.Value, t.Sample.HeadingTrueDeg!.Value))).ToList();
        Assert.InRange(off[0], 50, 60);
        Assert.InRange(off[off.Count / 2], 0, 2);
    }

    // ---- never a wrong name

    [Fact]
    public void Of_overlapping_stands_the_nearest_middle_counts_in_any_order()
    {
        AirportStand[] stands = [new(3, 0, 12, 4, 0, 18, 15, 0), new(3, 0, 0, 4, 0, 18, 0, 0), new(3, 0, 13, 4, 0, 16, -12, 5)];
        foreach (var order in new[] { stands, [stands[1], stands[0], stands[2]], [stands[2], stands[0], stands[1]] })
            Assert.Equal("Stand 4", Find(Map(stands: order), 1, 0)!.Name);
        Assert.Equal("Stand 4A", Find(Map(stands: stands), 14, 0)!.Name);
    }

    [Theory, InlineData(11), InlineData(12), InlineData(13)]
    public void Places_for_vehicles_fuel_and_ships_are_no_stand(int type)
    {
        AirportStand other = new(type, 10, 0, 5, 0, 18, 0, 0);
        Assert.Equal(PlaceKind.None, Find(Map(stands: [other]), 0, 0)!.Kind);
        Assert.Equal("Gate 7", Find(Map(stands: [other, new(9, 10, 0, 7, 0, 18, 10, 0)]), 0, 0)!.Name);
    }

    [Fact]
    public void A_stand_without_a_usable_name_is_still_the_stand()
    {
        var map = Map(stands: [new(3, 0, 0, 0, 0, 18, 0, 0), new(3, 1, 0, 6, 0, 18, 10, 0)]);
        Assert.Equal(new(PlaceKind.Stand, null, "XEXA"), Find(map, 0, 0));
    }

    [Fact]
    public void A_map_is_not_used_farther_than_8_km_from_its_airport()
    {
        var map = Map(stands: [new(3, 10, 0, 7, 0, 18, 8_010, 0)]);
        Assert.Equal(new(PlaceKind.None, null, "XEXA"), Find(map, 7_990, 0));
        Assert.Null(Find(map, 8_010, 0));
        Assert.Null(PlaceFinder.Find([map], At(8_010, 0) with { OnRunway = true }));
        var far = Map(stands: [new(3, 10, 0, 2, 0, 18, -8_100, 0)], ident: "XEXB", east: 15_100);
        Assert.Equal(new(PlaceKind.None, null, "XEXA"), PlaceFinder.Find([map, far], At(7_000, 0)));
    }

    [Fact]
    public void Of_two_airports_the_one_that_holds_the_aircraft_counts()
    {
        var near = Map(stands: [new(3, 10, 0, 1, 0, 18, 900, 0)]);
        var other = Map(stands: [new(3, 10, 0, 2, 0, 18, 0, 0)], ident: "XEXB", east: 3_000);
        foreach (var maps in new[] { new[] { near, other }, [other, near] })
        {
            Assert.Equal(new(PlaceKind.Stand, "Gate 2", "XEXB"), PlaceFinder.Find(maps, At(3_000, 0)));
            Assert.Equal(new(PlaceKind.Stand, "Gate 1", "XEXA"), PlaceFinder.Find(maps, At(900, 0)));
            Assert.Equal(new(PlaceKind.None, null, "XEXA"), PlaceFinder.Find(maps, At(500, 0)));
        }
    }

    [Fact]
    public void Parallel_runways_are_told_apart_by_where_the_aircraft_is_and_crossing_ones_by_its_heading()
    {
        var map = Map(runways: [Strip(0, 0, 90, 9, 1), Strip(0, -200, 90, 9, 2), Strip(1_000, 0, 180, 18, 0)]);
        string? Name(double east, double north, double? heading) =>
            PlaceFinder.Find([map], At(east, north) with { OnRunway = true, HeadingTrueDeg = heading })!.Name;
        Assert.Equal("Runway 09L", Name(0, 0, 95));
        Assert.Equal("Runway 09R", Name(0, -200, 95));
        Assert.Equal("Runway 27R", Name(0, 0, 268));
        Assert.Equal("Runway 18", Name(1_000, 0, 175));
        Assert.Equal("Runway 36", Name(1_000, 0, 5));
        Assert.Equal("Runway 09L", Name(1_000, 0, 85));
        Assert.Null(Name(0, 0, null));
    }

    [Fact]
    public void A_runway_is_only_what_the_sim_says_is_one()
    {
        var map = Map(runways: [Strip(0, 0, 90, 9, 0)]);
        Assert.Equal(PlaceKind.None, PlaceFinder.Find([map], At(0, 0) with { OnRunway = null })!.Kind);
        Assert.Equal(PlaceKind.None, PlaceFinder.Find([map], At(0, 0) with { OnRunway = false })!.Kind);
        Assert.Equal(new(PlaceKind.Runway, null, null), PlaceFinder.Find([map], At(0, 500) with { OnRunway = true }));
    }

    [Fact]
    public void Only_taxi_paths_within_half_their_width_are_a_taxiway()
    {
        TaxiPoint[] points = [new(0, 0), new(100, 0)];
        PlaceKind Kind(TaxiPath path, double north) => Find(Map(points: points, paths: [path], names: ["", "J"]), 50, north)!.Kind;
        foreach (var type in Enumerable.Range(0, 10))
            Assert.Equal(type is 1 or 4 or 5 ? PlaceKind.Taxiway : PlaceKind.None, Kind(new(type, 30, 0, 1, 1), 14));
        Assert.Equal(PlaceKind.None, Kind(new(1, 30, 0, 1, 1), 16));
        Assert.Equal(PlaceKind.None, Kind(new(1, 30, 0, 2, 1), 0));
        Assert.Null(Find(Map(points: points, paths: [new(1, 30, 0, 1, 9)], names: ["", "J"]), 50, 0)!.Name);
    }

    [Fact]
    public void Without_a_position_on_the_ground_the_place_is_not_read()
    {
        var map = Map(stands: [new(3, 10, 0, 7, 0, 18, 0, 0)]);
        Assert.Equal("Gate 7", Find(map, 0, 0)!.Name);
        Assert.Null(PlaceFinder.Find([], At(0, 0)));
        foreach (var sample in new[] { At(0, 0) with { Latitude = null }, At(0, 0) with { Longitude = double.NaN }, At(0, 0) with { OnGround = false }, At(0, 0) with { OnGround = null } })
            Assert.Null(PlaceFinder.Find([map], sample));
    }

    [Fact]
    public void A_large_airport_costs_no_memory_per_path()
    {
        var map = Map(stands: [.. Enumerable.Range(0, 3_000).Select(i => new AirportStand(3, 1, 0, i, 0, 18, i, 900))],
            points: [.. Enumerable.Range(0, 20_000).Select(i => new TaxiPoint(i % 200, i / 200))],
            paths: [.. Enumerable.Range(0, 30_000).Select(i => new TaxiPath(1, 5, i % 19_999, i % 19_999 + 1, 0))]);
        var sample = At(50, 50);
        PlaceFinder.Find([map], sample);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(PlaceKind.Taxiway, PlaceFinder.Find([map], sample)!.Kind);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4_096);
    }

    // ---- the way to the runway

    private static readonly GroundState Taxi = new(FlightStage.TaxiOut, T0) { Now = new(GroundPart.TaxiOut, T0, GroundSource.Movement) };

    /// <summary>Metres to the runway second by second; "-" is not known, "P" a pushback and "L" lined up in that second, "/27" another runway from there on.</summary>
    [Theory]
    [InlineData("1000 750 500 100", "0 0.24 0.5 0.9")]
    [InlineData("1000 500 520 490 505", "0 0.5 0.5 0.5 0.5")]
    [InlineData("500 800 1000 500", "0 0 0 0.5")]
    [InlineData("1000 400 1600 800 200", "0 0.6 0.6 0.6 0.86")]
    [InlineData("1000 500 - 400", "0 0.5 0.5 0.6")]
    [InlineData("1000 500 P100 L0 400", "0 0.5 0.5 0.5 0.6")]
    [InlineData("1000 500 /27 2000 1000", "0 0.5 0.5 0.74")]
    [InlineData("0 0 100 50", "0 0 0 0.1")]
    [InlineData("100 20 1500 750", "0 0.16 0.16 0.5")]
    public void The_way_behind_grows_and_never_goes_back(string metres, string shown)
    {
        TaxiWay? way = null;
        var (runway, got) = ("09", new List<string>());
        foreach (var said in metres.Split(' '))
        {
            if (said[0] == '/') { runway = said[1..]; continue; }
            var ground = said[0] switch { 'P' => Taxi with { Now = Taxi.Now! with { Part = GroundPart.Pushback } }, 'L' => Taxi with { Now = Taxi.Now! with { Part = GroundPart.LinedUp } }, _ => Taxi };
            way = TaxiWay.Next(way, ground, runway, said == "-" ? null : double.Parse(said.TrimStart('P', 'L'), System.Globalization.CultureInfo.InvariantCulture));
            got.Add(way!.Shown.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        Assert.Equal(shown, string.Join(' ', got));
        Assert.Null(TaxiWay.Next(way, Taxi with { Rejected = new(null, T0) }, runway, 100));
        Assert.Null(TaxiWay.Next(way, Taxi with { Stage = FlightStage.Prepare }, runway, 100));
        Assert.Null(TaxiWay.Next(way, null, runway, 100));
    }

    [Fact]
    public void The_way_left_is_to_the_beginning_of_the_planned_runway_at_the_airport_of_the_plan()
    {
        var map = Map(runways: [Strip(0, 0, 90, 9, 0), Strip(0, -5_000, 90, 10, 0)]);
        double? Left(double east, double north, string airport = "XEXA", string? runway = "09", bool? slew = null) =>
            TaxiWay.Left([map], RunwayDirectory.Empty, airport, runway, At(east, north) with { Slew = slew }) is { } m ? Math.Round(m) : null;
        Assert.Equal((1_552, 500, 3_324), (Left(0, 400), Left(-1_200, -400), Left(1_800, 400)));
        Assert.Equal((500, 500, 4_600), (Left(-1_200, 400, runway: "9"), Left(1_200, 400, runway: "27"), Left(1_500, -400, runway: "28")));
        Assert.Equal((null, null, null, null, null), (Left(0, 400, "XEXB"), Left(0, 400, runway: "18"), Left(0, 400, runway: null), Left(0, 400, slew: true), Left(0, 9_000)));
    }

    [Fact]
    public void At_another_airport_than_the_plan_s_there_is_no_way()
    {
        var planned = Map(runways: [Strip(0, 5_000, 90, 9, 0)]);
        var here = Map(runways: [Strip(0, 0, 90, 9, 0)], ident: "XEXC");
        static string Row(string airport, double north)
        {
            string N(double v) => v.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);
            return string.Join('\t', airport, "9842", "150", "ASP", "09", N(Lat + north / Degree), N(Lon - 1_500 / EastDegree), "90", "", "27", N(Lat + north / Degree), N(Lon + 1_500 / EastDegree), "270", "");
        }
        var (both, alone, none) = (RunwayDirectoryTests.Read(Row("XEXA", 5_000), Row("XEXC", 0)), RunwayDirectoryTests.Read(Row("XEXA", 5_000)), RunwayDirectory.Empty);
        double? Left(AirportMap[] maps, RunwayDirectory runways, double north, Place? now = null) => TaxiWay.Left(maps, runways, "XEXA", "09", At(0, north), now) is { } m ? Math.Round(m / 10) * 10 : null;

        Assert.Equal((null, 1_500), (Left([planned, here], none, 100), Left([planned, here], none, 4_900)));
        Assert.Equal((null, 1_500), (Left([], both, 100), Left([], both, 4_900)));
        Assert.Null(Left([here], alone, 100));
        // Nothing tells of the other airport here.
        Assert.Equal(5_120, Left([], alone, 100));
        // The name read of a stand or a taxiway says more than the nearest runway.
        Assert.Null(Left([planned, here], none, 4_900, new(PlaceKind.Stand, "Stand 4", "XEXC")));
        Assert.Equal(5_120, Left([planned, here], none, 100, new(PlaceKind.Taxiway, "Taxiway B", "XEXA")));
        Assert.Null(Left([planned, here], none, 100, new(PlaceKind.None, null, "XEXA")));
    }

    [Fact]
    public void Along_a_parallel_taxiway_the_way_grows_and_at_an_intersection_it_waits_for_the_line_up()
    {
        var map = Map(runways: [Strip(0, 0, 90, 9, 0)]);
        TaxiWay? way = null;
        double Go(double east, double north, GroundPart part = GroundPart.TaxiOut)
        {
            way = TaxiWay.Next(way, Taxi with { Now = Taxi.Now! with { Part = part } }, "09", TaxiWay.Left([map], RunwayDirectory.Empty, "XEXA", "09", At(east, north)));
            return way!.Shown;
        }
        Assert.Equal([0, 0.16, 0.32, 0.48, 0.66, 0.82, 0.92], new double[] { 1_500, 1_000, 500, 0, -500, -1_000, -1_500 }.Select(east => Go(east, 200)));

        way = null;
        Assert.Equal([0, 0.4, 0.4], new[] { Go(1_000, 400), Go(0, 200), Go(0, 60) });
        Assert.Equal(0.4, Go(0, 0, GroundPart.LinedUp));
    }

    // ---- the 3 s

    [Theory]
    [InlineData("J J J", null)]
    [InlineData("J J J J", "J")]
    [InlineData("J J J J R J", "J")]
    [InlineData("J J J J R R R", "J")]
    [InlineData("J J J J R R R R", "R")]
    [InlineData("J J J J R K R K", null)]
    [InlineData("J J J J -", null)]
    [InlineData("J J J J - J", null)]
    [InlineData("J . . . . J", null)]
    [InlineData("J J J J . . . . J", "J")]
    [InlineData("J J J J . . . . R", null)]
    public void A_name_shows_after_3_s_and_a_place_not_read_shows_nothing(string seconds, string? shown)
    {
        var hold = PlaceHold.Empty;
        foreach (var (at, sign) in seconds.Split(' ').Index())
            if (sign != ".") hold = hold.Next(T0.AddSeconds(at), sign == "-" ? null : new(PlaceKind.Taxiway, sign, "XEXA"));
        Assert.Equal(shown, hold.Shown?.Name);
    }

    [Fact]
    public void A_clock_set_back_begins_the_3_s_again()
    {
        var place = new Place(PlaceKind.Taxiway, "J", "XEXA");
        var hold = PlaceHold.Empty.Next(T0, place).Next(T0.AddSeconds(2), place).Next(T0.AddSeconds(1), place);
        Assert.Null(hold.Next(T0.AddSeconds(3), place).Shown);
        Assert.Equal(place, hold.Next(T0.AddSeconds(3), place).Next(T0.AddSeconds(4), place).Shown);
    }

    // ---- invented airports, in metres from the reference

    private const double Degree = 111_319.5, Lat = -35, Lon = -25;
    private static readonly double EastDegree = Degree * Math.Cos(Lat * Math.PI / 180);

    private static SimSample At(double east, double north) =>
        new() { OnGround = true, OnRunway = false, Latitude = Lat + north / Degree, Longitude = Lon + east / EastDegree };

    private static Place? Find(AirportMap map, double east, double north) => PlaceFinder.Find([map], At(east, north));

    private static AirportRunway Strip(double east, double north, double heading, int number, int side) =>
        new(Lat + north / Degree, Lon + east / EastDegree, heading, 3_000, 45, new(number, side), new(number + 18, side switch { 1 => 2, 2 => 1, _ => 0 }));

    private static AirportMap Map(AirportRunway[]? runways = null, AirportStand[]? stands = null, TaxiPoint[]? points = null, TaxiPath[]? paths = null,
        string[]? names = null, string ident = "XEXA", double east = 0) =>
        new(ident, Lat, Lon + east / EastDegree, runways ?? [], stands ?? [], points ?? [], paths ?? [], names ?? [""]);

    private static (AirportMap, List<(double, SimSample)>) Load()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "place", "taxi-and-back.json")));
        var root = file.RootElement;
        IEnumerable<double[]> Rows(string name) => root.GetProperty(name).EnumerateArray().Select(r => r.EnumerateArray().Select(v => v.GetDouble()).ToArray());
        var map = new AirportMap(root.GetProperty("ident").GetString()!, root.GetProperty("latitude").GetDouble(), root.GetProperty("longitude").GetDouble(),
            [.. Rows("runways").Select(r => new AirportRunway(r[0], r[1], r[2], r[3], r[4], new((int)r[5], (int)r[6]), new((int)r[7], (int)r[8])))],
            [.. Rows("stands").Select(r => new AirportStand((int)r[0], (int)r[1], (int)r[2], (int)r[3], r[4], r[5], r[6], r[7]))],
            [.. Rows("points").Select(r => new TaxiPoint(r[0], r[1]))],
            [.. Rows("paths").Select(r => new TaxiPath((int)r[0], r[1], (int)r[2], (int)r[3], (int)r[4]))],
            [.. root.GetProperty("names").EnumerateArray().Select(n => n.GetString()!)]);
        return (map, [.. Rows("track").Select(r => (r[0], new SimSample
            { OnGround = true, Latitude = r[1], Longitude = r[2], HeadingTrueDeg = r[3], GroundSpeedKt = r[4], OnRunway = r[5] > 0 }))]);
    }
}
