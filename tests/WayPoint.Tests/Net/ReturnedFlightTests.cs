using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Airports;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Tests.Plugins;

namespace WayPoint.Tests.Net;

public sealed class ReturnedFlightTests
{
    private const string Back = "returned-flight", On = "returned-flight-second";

    private static readonly DateTimeOffset AirborneAt = Z("10:29:18");

    private static DateTimeOffset Z(string time) => DateTimeOffset.Parse($"2026-03-10T{time}Z");
    private static string Text(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", file));
    private static JsonElement Head(string name) => JsonDocument.Parse(Text(name + ".head.json")).RootElement;
    private static List<SimSignal> Signals(string name) => [.. Flown.Fixture(name + ".jsonl").Signals()];
    private static List<SimSampled> Readings(string name) => [.. Signals(name).OfType<SimSampled>()];
    private static List<SimSampled> Between(List<SimSampled> all, string from, string to) => [.. all.Where(r => r.At >= Z(from) && r.At <= Z(to))];
    private static double Speed(List<SimSampled> all, string time) => Math.Round(all.Single(r => r.At == Z(time)).Sample.GroundSpeedKt!.Value);

    [Fact]
    public void It_leaves_the_stand_late_and_taxis_at_30_knots_at_most()
    {
        var all = Readings(Back);
        Assert.Equal(Z("09:51:00"), Head(Back).GetProperty("plan").GetProperty("offBlocksUtc").GetDateTimeOffset());
        Assert.True(all[0].At < Z("09:51:00"));
        Assert.Equal(Z("10:19:25"), all.First(r => r.Sample.GroundSpeedKt >= 2).At);
        Assert.Equal(30, Between(all, "10:19:25", "10:25:56").Max(r => r.Sample.GroundSpeedKt));
    }

    [Fact]
    public void The_first_roll_is_rejected_at_high_speed_and_never_leaves_the_ground()
    {
        var all = Readings(Back);
        Assert.Equal(Z("10:26:00"), all.First(r => r.Sample.GroundSpeedKt >= 40).At);
        Assert.Equal([24, 142, 143, 42, 14], new[] { "10:25:56", "10:26:19", "10:26:20", "10:26:32", "10:26:53" }.Select(t => Speed(all, t)));
        var roll = Between(all, "10:26:00", "10:26:53");
        Assert.Equal(Z("10:26:20"), roll.MaxBy(r => r.Sample.GroundSpeedKt)!.At);
        Assert.All(roll, r => Assert.True(r.Sample.OnGround));

        var (west, east) = (Runway("09"), Runway("27"));
        Assert.All(Between(all, "10:26:00", "10:26:32"), r => Assert.Equal(270, r.Sample.HeadingMagneticDeg!.Value, 0.5));
        // From an intersection: a good part of the runway lies behind it.
        Assert.InRange((east - roll[0].Sample.Longitude!.Value) / (east - west), 0.2, 0.5);
    }

    [Fact]
    public void The_second_roll_goes_the_other_way_and_is_airborne_to_the_second()
    {
        var all = Readings(Back);
        Assert.Equal(AirborneAt, all.First(r => r.Sample.OnGround == false).At);
        var roll = Between(all, "10:28:46", "10:29:18");
        Assert.All(roll, r => Assert.Equal(90, r.Sample.HeadingMagneticDeg!.Value, 0.5));
        Assert.All(roll, r => Assert.InRange(r.Sample.Longitude!.Value, Runway("09"), Runway("27")));
    }

    [Fact]
    public void It_levels_off_low_and_comes_back_down()
    {
        var all = Readings(Back);
        Assert.Equal(2300, all.Max(r => r.Sample.HeightAboveGroundFt)!.Value, 50.0);
        Assert.Equal(1120 + 2300, all.Max(r => r.Sample.AltitudeFt)!.Value, 50.0);
        // Two minutes within 300 ft: what looks like a cruise and is none.
        var level = Between(all, "10:30:19", "10:32:19").Select(r => r.Sample.AltitudeFt!.Value).ToList();
        Assert.InRange(level.Max() - level.Min(), 0, 300);
        var detector = new WayPoint.Core.Stages.StageDetector(new());
        Assert.DoesNotContain(WayPoint.Core.Stages.FlightStage.Cruise, all.SelectMany(r => detector.Process(r.At, r.Sample, false)).Select(c => c.Stage));
        var down = Between(all, "10:32:17", "10:34:11").Select(r => r.Sample.AltitudeFt!.Value).ToList();
        Assert.All(down.Zip(down.Skip(1)), p => Assert.True(p.Second < p.First));
    }

    [Theory]
    [InlineData(Back)]
    [InlineData(On)]
    public void Its_readings_give_the_moments_its_head_calls_true(string name)
    {
        var (truth, signals, all) = (Head(name).GetProperty("truth"), Signals(name), Readings(name));
        DateTimeOffset True(string part, string field) => truth.GetProperty(part).GetProperty(field).GetDateTimeOffset();
        var landed = all.First(r => r.At > AirborneAt && r.Sample.OnGround == true);

        Assert.Equal(truth.GetProperty("offBlocksUtc").GetDateTimeOffset(), all.First(r => r.Sample.GroundSpeedKt >= 2).At);
        Assert.Equal(True("rejected", "fromUtc"), all.First(r => r.Sample.GroundSpeedKt >= 40).At);
        Assert.Equal(True("takeOff", "atUtc"), all.First(r => r.Sample.OnGround == false).At);
        Assert.Equal(True("landing", "atUtc"), landed.At);
        Assert.Equal(True("parked", "enginesOffUtc"), all.First(r => r.At > landed.At && r.Sample.EnginesRunning.All(e => e != true)).At);
        Assert.Equal(truth.GetProperty("landing").GetProperty("airport").GetString(), At(name, landed.Sample));
        Assert.Equal(truth.GetProperty("parked").GetProperty("airport").GetString(), At(name, all[^1].Sample));
        Assert.Equal(0, all[^1].Sample.GroundSpeedKt);
        var closed = truth.GetProperty("simClosedUtc");
        Assert.Equal(closed.ValueKind == JsonValueKind.Null ? null : closed.GetDateTimeOffset(), signals.OfType<SimClosed>().SingleOrDefault()?.At);
    }

    [Fact]
    public void It_lands_firmly_and_parks_where_it_left()
    {
        var truth = Head(Back).GetProperty("truth");
        Assert.Equal(("XEXA", Z("10:34:11")), (truth.GetProperty("landing").GetProperty("airport").GetString(), truth.GetProperty("landing").GetProperty("atUtc").GetDateTimeOffset()));
        Assert.Equal(("XEXA", Z("10:36:50")), (truth.GetProperty("parked").GetProperty("airport").GetString(), truth.GetProperty("parked").GetProperty("enginesOffUtc").GetDateTimeOffset()));
        Assert.Equal(Z("10:37:57"), truth.GetProperty("simClosedUtc").GetDateTimeOffset());
        var landing = Readings(Back).Single(r => r.At == Z("10:34:11")).Sample;
        Assert.Equal((660, 1.68), (Math.Round(landing.TouchdownVelocityFps!.Value * 60), landing.PeakG!.Value));
        Assert.Equal(270, landing.HeadingMagneticDeg!.Value, 0.5);
        Assert.DoesNotContain("cruise", truth.GetProperty("stages").EnumerateArray().Select(s => s.GetString()));
    }

    [Fact]
    public void The_flight_that_goes_on_is_the_same_one_up_to_the_lift_off()
    {
        static List<string> Until(string name) => [.. Signals(name).Where(s => s.At <= AirborneAt).Select(s => JsonSerializer.Serialize(s, s.GetType()))];
        Assert.Equal(Until(Back), Until(On));
        Assert.Equal(873, Apart(On, "XEXA", "XEXB"), 1.0);
    }

    [Theory]
    [InlineData(Back)]
    [InlineData(On)]
    public void Its_places_speeds_and_heights_fit_each_other(string name)
    {
        var all = Readings(name);
        Assert.All(Between(all, "10:26:33", "10:28:49"), r => Assert.True(r.Sample.GroundSpeedKt < 40, $"{r.At:HH:mm:ss}: {r.Sample.GroundSpeedKt} kt between the rolls"));
        Assert.All(all.Zip(all.Skip(1)), p =>
        {
            var (one, next) = (p.First.Sample, p.Second.Sample);
            var hours = (p.Second.At - p.First.At).TotalHours;
            var moved = Geo.DistanceNm(one.Latitude!.Value, one.Longitude!.Value, next.Latitude!.Value, next.Longitude!.Value) / hours;
            Assert.True(Math.Abs(moved - (one.GroundSpeedKt!.Value + next.GroundSpeedKt!.Value) / 2) < 6, $"{p.First.At:HH:mm:ss}: moves at {moved:0} kt, says {one.GroundSpeedKt:0}");
        });
        // Over ten seconds: the lines between two readings do not turn at the same moment.
        Assert.All(all.Zip(all.Skip(10)).Select((p, i) => (p.First, p.Second, Told: all.Skip(i).Take(11).Average(r => r.Sample.VerticalSpeedFpm!.Value))), p =>
        {
            var climbed = (p.Second.Sample.AltitudeFt!.Value - p.First.Sample.AltitudeFt!.Value) * 6;
            Assert.True(Math.Abs(climbed - p.Told) < 300, $"{p.First.At:HH:mm:ss}: climbs {climbed:0} ft/min, says {p.Told:0}");
        });
    }

    [Theory]
    [InlineData(Back, 0, "Climb Runway 09 XEXA, TaxiIn Runway 27 XEXA")]
    [InlineData(On, 0, "Climb Runway 09 XEXA, TaxiIn Runway 09 XEXB")]
    // The scenery has its runways elsewhere than the list: beside them by 700 ft.
    [InlineData(On, 0.002, "")]
    public void Where_no_place_is_read_the_way_on_the_ground_names_the_end_used_and_no_score_reads_it(string name, double beside, string kept)
    {
        using var folder = new TempFolder();
        using var store = QuickStore.Open(folder.Db);
        FlightSession Session() => new(new FlightRecorder(store), new(), new(), plugins: SimBriefPlugged.Quiet) { Runways = List(name, beside) };
        var session = Session();
        var shown = "";
        foreach (var signal in Signals(name))
        {
            session.Handle(signal);
            session.Tick(signal.At);
            if (session.Snapshot(signal.At).Flight?.KeptPlaces is { } now) shown = string.Join(", ", now.Select(p => $"{p.Stage} {p.Name} {p.Airport}"));
        }
        var (id, end) = (session.FlightId!, Signals(name)[^1].At);
        session.Shutdown(end);
        Assert.Equal((kept, kept), (shown, string.Join(", ", store.Load(id)!.PlacesKept().Select(p => $"{p.Row.Stage} {p.Place.Name} {p.Place.Airport}"))));

        string Debrief(bool told)
        {
            var debrief = Session().Debrief(id, end).Debrief!;
            Assert.Equal(told, debrief.KeptPlaces is not null);
            return JsonSerializer.Serialize(debrief with { KeptPlaces = null }, Snapshot.Json);
        }
        var with = Debrief(kept != "");
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={folder.Db};Pooling=False"))
        {
            db.Open();
            using var forget = db.CreateCommand();
            forget.CommandText = "UPDATE flights SET detector_state = json_remove(detector_state, '$.Places')";
            forget.ExecuteNonQuery();
        }
        Assert.Equal(with, Debrief(false));
    }

    private static RunwayDirectory List(string name, double beside) => RunwayDirectoryTests.Read([.. Head(name).GetProperty("airports").EnumerateArray().Select(a =>
    {
        var ends = a.GetProperty("runways").EnumerateArray().Select(r => (Name: r.GetProperty("name").GetString(), Lat: r.GetProperty("lat").GetDouble() + beside, Lon: r.GetProperty("lon").GetDouble())).ToList();
        return FormattableString.Invariant($"{a.GetProperty("airport").GetString()}\t10950\t150\tASP\t{ends[0].Name}\t{ends[0].Lat}\t{ends[0].Lon}\t90\t\t{ends[1].Name}\t{ends[1].Lat}\t{ends[1].Lon}\t270\t");
    })]);

    [Theory]
    [InlineData(Back)]
    [InlineData(On)]
    public void It_holds_no_name_and_no_place_but_the_invented_ones(string name)
    {
        var (flight, head) = (Text(name + ".jsonl"), Values(Head(name)).ToList());
        Assert.Equal("XAMPLE1", Head(name).GetProperty("plan").GetProperty("callsign").GetString());

        var said = flight.Split('\n', StringSplitOptions.RemoveEmptyEntries).SelectMany(l => Values(JsonDocument.Parse(l).RootElement)).Concat(head)
            .Where(v => v.Value.ValueKind == JsonValueKind.String).Select(v => v.Value.GetString()!).Distinct();
        Assert.Empty(said.Except(Known).Where(s => !Regex.IsMatch(s, @"^(XEX[A-E]|2026-03-10T\d\d:\d\d:\d\dZ)$")));

        // Open sea in the South Atlantic, round both invented airports.
        Assert.All(Readings(name), r => Assert.True(r.Sample is { Latitude: > -36 and < -34, Longitude: > -26 and < -6 }, $"{r.At:HH:mm:ss}: {r.Sample.Latitude}, {r.Sample.Longitude}"));
        Assert.All(head.Where(v => v.Name == "lat"), v => Assert.InRange(v.Value.GetDouble(), -36, -34));
        Assert.All(head.Where(v => v.Name == "lon"), v => Assert.InRange(v.Value.GetDouble(), -26, -6));
    }

    private static readonly string[] Known =
    [
        "header", "connected", "flightLoaded", "running", "state", "closed", "Example sim", "Example Twinjet", "ATCCOM.AC_MODEL_XTWN.0.text", "EXAMPLE", "X-EXMP", "XMP", "123",
        "Example flight: rejected, then back to its departure", "Example flight: rejected, then flown to its destination",
        "returned-flight.jsonl", "returned-flight-second.jsonl", "XAMPLE1", "09", "27", "prepare", "taxiOut", "climb", "cruise", "descent", "approach", "taxiIn", "onStand",
        "an example flight",
        "off blocks long after the planned time, and a fast taxi",
        "a first roll from an intersection, rejected at high speed on the ground; a second one from the other end",
        "a short level-off low in the climb that looks like a cruise, then back down",
        "a firm landing at the departure, parked there; the sim closes about a minute later",
        "the airports, every position, the aircraft, the callsign, fuel and weather",
        "up to the lift-off the same as returned-flight.jsonl",
        "a cruise, a soft landing at the destination, parked there; the sim stays open",
    ];

    /// <summary>Every value however deep, with the name it stands under.</summary>
    private static IEnumerable<(string Name, JsonElement Value)> Values(JsonElement of, string name = "") => of.ValueKind switch
    {
        JsonValueKind.Object => of.EnumerateObject().SelectMany(p => Values(p.Value, p.Name)),
        JsonValueKind.Array => of.EnumerateArray().SelectMany(v => Values(v, name)),
        _ => [(name, of)],
    };

    private static double Runway(string end) => Airport(Back, "XEXA").GetProperty("runways").EnumerateArray().Single(r => r.GetProperty("name").GetString() == end).GetProperty("lon").GetDouble();

    private static JsonElement Airport(string name, string code) => Head(name).GetProperty("airports").EnumerateArray().Single(a => a.GetProperty("airport").GetString() == code);

    private static (double Lat, double Lon) Place(JsonElement airport) => (airport.GetProperty("lat").GetDouble(), airport.GetProperty("lon").GetDouble());

    private static double Apart(string name, string one, string other)
    {
        var ((lat, lon), (lat2, lon2)) = (Place(Airport(name, one)), Place(Airport(name, other)));
        return Geo.DistanceNm(lat, lon, lat2, lon2);
    }

    private static string? At(string name, SimSample sample) => Head(name).GetProperty("airports").EnumerateArray()
        .SingleOrDefault(a => Geo.DistanceNm(Place(a).Lat, Place(a).Lon, sample.Latitude!.Value, sample.Longitude!.Value) < 2) is { ValueKind: JsonValueKind.Object } at ? at.GetProperty("airport").GetString() : null;
}
