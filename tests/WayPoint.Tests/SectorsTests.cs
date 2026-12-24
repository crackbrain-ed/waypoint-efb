using System.Text;
using WayPoint.Core.Airports;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Plugins.Vatsim;

namespace WayPoint.Tests;

public sealed class SectorsTests
{
    private static string Square(double x, double size = 1) => FormattableString.Invariant($"[[[{x},0,{x + size},0,{x + size},1,{x},1]]]");

    /// <summary>Squares from south to north 0 to 1, side by side: XEXX from 0 to 1, and so on. Invented.</summary>
    public static Sectors Made()
    {
        var json = $$"""
            {"versions":{"vatspy":"v1","tracon":"v2"},
             "firs":[{"id":"XEXX","as":[["XEXX","Example"],["EXM","Example"]],"polygons":{{Square(0)}}},
                     {"id":"XEXX","suffix":"FSS","as":[["XEXX","Example"]],"polygons":{{Square(40)}}},
                     {"id":"XEXX-N","as":[["XEXX_N","Example (North)"]],"polygons":{{Square(1)}}},
                     {"id":"XEYY","as":[["XEYY","Second"]],"polygons":{{Square(2)}}},
                     {"id":"XEZZ","as":[["XEZZ","Third"]],"polygons":{{Square(3)}}}],
             "uirs":[{"prefix":"XE-U","name":"Example Upper","firs":["XEYY","XEZZ"]}],
             "tracons":[{"id":"XEXB","name":"Arrival Approach","prefixes":["XEXB","EXB"],"polygons":{{Square(4)}}},
                        {"id":"XEXC","name":"Alone","prefixes":["XEXC"],"suffix":"APP","polygons":{{Square(3.5, 0.25)}}}],
             "airports":{"EXB":"XEXB"} }
            """;
        return Sectors.Read(Encoding.UTF8.GetBytes(json));
    }

    public static Station On(string callsign, string frequency = "134.350") => Placed(Made(), callsign, frequency)!;

    /// <summary>The station as the core has it: named by the plugin's reader, placed by its outlines.</summary>
    private static Station? Placed(Sectors sectors, string callsign, string frequency, int? facility = null) =>
        VatsimDocument.Station(callsign, frequency, facility) is var s ? Station.Of(s, sectors.Place(s), true) : null;

    [Theory]
    [InlineData("XEXX_CTR", "XEXX", "Example")]
    [InlineData("EXM_1_CTR", "XEXX", "Example")]
    [InlineData("XEXX_N_CTR", "XEXX-N", "Example (North)")]
    [InlineData("XEXX_Q_CTR", "XEXX", "Example")]
    [InlineData("XE-U_CTR", "XEYY,XEZZ", "Example Upper")]
    [InlineData("XEXB_N1_APP", "XEXB", "Arrival Approach")]
    [InlineData("xexb_h__app", "XEXB", "Arrival Approach")]
    [InlineData("XEXC_DEP", "XEXC", "Alone")]
    [InlineData("XEQQ_Z_CTR", "", null)]
    [InlineData("XEQQ_APP", "", null)]
    public void A_station_is_placed_by_the_longest_prefix_known(string callsign, string outlines, string? name)
    {
        var station = On(callsign);
        Assert.Equal((outlines, name), (string.Join(',', station.Outlines.Select(o => o.Id)), station.Name));
    }

    [Fact]
    public void An_FSS_takes_the_oceanic_outline() => Assert.True(On("XEXX_FSS").Holds(0.5, 40.5));

    [Theory]
    [InlineData("XEXB_TWR", "XEXB")]
    [InlineData("EXB_GND", "XEXB")]
    [InlineData("EXB_N_DEP", "XEXB")]
    [InlineData("XEQQ_DEL", "XEQQ")]
    [InlineData("EX_TWR", null)]
    [InlineData("XEXX_CTR", null)]
    public void A_tower_is_at_the_airport_its_callsign_begins_with(string callsign, string? airport) => Assert.Equal(airport, On(callsign).Airport);

    [Theory]
    [InlineData("XEXX_CTR", "199.998", 6)]
    [InlineData("XEXX_CTR", "134.350", 0)]
    [InlineData("XEXX_CTR", "134.350", 7)]
    [InlineData("XEXB_ATIS", "123.450", 4)]
    [InlineData("WPT_SUP", "134.350", 6)]
    [InlineData("WPT101", "134.350", null)]
    public void An_observer_a_supervisor_and_an_ATIS_are_not_ATC(string callsign, string frequency, int? facility) =>
        Assert.Null(Placed(Made(), callsign, frequency, facility));

    [Fact]
    public void An_outline_holds_what_is_inside_it_and_not_in_its_hole()
    {
        var outline = new Outline("X", [[[0, 0, 10, 0, 10, 10, 0, 10], [4, 4, 6, 4, 6, 6, 4, 6]], [[20, 0, 30, 0, 25, 10]]]);
        Assert.True(outline.Holds(2, 2));
        Assert.False(outline.Holds(5, 5));
        Assert.True(outline.Holds(5, 25));
        Assert.False(outline.Holds(9, 21));
        Assert.False(outline.Holds(5, 15));
    }

    private static AtcAheadView First(string callsign, double lat, double lon) => new AtcAhead([Placed(Sectors.Shipped(), callsign, "134.350", 5)!],
        Plans.Read("matching.json").Plan with
        {
            Origin = new("XEXA", lat, lon), Destination = new("XEXB", lat + 0.5, lon),
            Fixes = [new("XAAAB", lat + 0.1, lon, null, null, null), new("XAAAC", lat + 0.4, lon, null, null, null)],
        }, lat, lon, 360, false, Sectors.Shipped().Areas, Position).View;

    private static readonly Lazy<AirportDirectory> Airports = new(AirportDirectory.Shipped);
    private static (double, double)? Position(string icao) => Airports.Value.Find(icao) is { Lat: { } lat, Lon: { } lon } ? (lat, lon) : null;

    /// <summary>It is near its airport, or in the region of its code where the airport is not known, never of the letters its callsign happens to begin with.</summary>
    [Theory]
    // LAL is KLAL in Florida, and LA is Albania.
    [InlineData("LAL_APP", 28, -82, "unknown")]
    [InlineData("LAL_APP", 47, -120, "noneSeen")]
    [InlineData("LAL_APP", 41, 19.9, "noneSeen")]
    // Neither airport is in the file.
    [InlineData("EDQQ_APP", 50, 9, "unknown")]
    [InlineData("EDQQ_APP", 41, 19.9, "noneSeen")]
    [InlineData("EDQQ_CTR", 50, 9, "unknown")]
    // The second letter of an Australian code says nothing of where it is.
    [InlineData("YSQQ_APP", -33.9, 151, "unknown")]
    [InlineData("YSQQ_APP", 41, 19.9, "noneSeen")]
    // No region: it may be anywhere.
    [InlineData("LAQ9_APP", 28, -82, "unknown")]
    [InlineData("LAQQQ_APP", 28, -82, "unknown")]
    [InlineData("LAQ_CTR", 28, -82, "unknown")]
    [InlineData("CHQQ_CTR", 28, -82, "unknown")]
    [InlineData("QQQQ_APP", 28, -82, "unknown")]
    public void A_station_without_an_outline_makes_its_own_region_unknown(string callsign, double lat, double lon, string kind)
    {
        Assert.Empty(Placed(Sectors.Shipped(), callsign, "134.350", 5)!.Outlines);
        var view = First(callsign, lat, lon);
        Assert.Equal(kind, view.Spans[0].Kind);
        // What "Step away" goes by. One that may be anywhere is a reason to ask only where its name begins like the area.
        var near = callsign is "LAL_APP" or "EDQQ_APP" or "EDQQ_CTR" or "YSQQ_APP" && kind == "unknown";
        Assert.Equal(near ? AwayCover.CantTell : AwayCover.None, AwayRule.Cover(view));
    }

    /// <summary>LFM is no airport's code and no region's: it may be anywhere, but it is told where the areas begin with LF.</summary>
    [Theory]
    [InlineData("LFM_CTR", 47, 2, true)]
    [InlineData("LFM_CTR", 50, 9, false)]
    [InlineData("XYZ_CTR", 47, 2, false)]
    public void A_centre_that_may_be_anywhere_is_told_only_where_its_name_begins_like_the_area(string callsign, double lat, double lon, bool told)
    {
        var view = First(callsign, lat, lon);
        Assert.Equal(told ? [callsign] : [], view.NearUnplaced);
        Assert.Equal(told ? AwayCover.CantTell : AwayCover.None, AwayRule.Cover(view));
        Assert.All(view.Spans, s => Assert.Equal("unknown", s.Kind));
    }

    /// <summary>The circle is wider than 99 in 100 of the approaches whose outline is known.</summary>
    [Fact]
    public void Hardly_an_approach_with_an_outline_reaches_out_of_the_circle_round_its_airport()
    {
        var reach = Sectors.Shipped().Approaches.Select(a => (a.Airport, At: Position(a.Airport), a.Outlines)).Where(a => a.At is not null)
            .Select(a => a.Outlines.Max(o => o.FarthestNm(a.At!.Value.Item1, a.At.Value.Item2))).Order().ToList();
        Assert.True(reach.Count > 1000, $"{reach.Count}");
        Assert.InRange(reach[(int)(reach.Count * 0.99)], 150, UnplacedStation.AirportNm);
    }

    [Fact]
    public void The_outlines_that_come_with_wayPoint_place_real_stations()
    {
        var shipped = Sectors.Shipped();
        Assert.True(Placed(shipped, "EDGG_CTR", "136.130", 6)!.Holds(50.03, 8.57));
        Assert.Equal("Wien", Placed(shipped, "LOVV_CTR", "134.350", 6)!.Name);
        Assert.NotEmpty(Placed(shipped, "EDDF_N_DEP", "120.155", 5)!.Outlines);
        Assert.Equal("KJFK", Placed(shipped, "JFK_TWR", "119.100", 4)!.Airport);
    }
}
