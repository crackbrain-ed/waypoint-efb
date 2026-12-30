using System.Globalization;
using WayPoint.Core.Airports;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;
using Xunit.Abstractions;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>The runway of a landing and the place on it, on invented runways and tracks whose true place is known.</summary>
public sealed class RunwayMatchTests(ITestOutputHelper output) : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private const double FeetPerNm = 6076.12, KtToFps = FeetPerNm / 3600;

    /// <summary>The position so many feet along a true heading and to the right of it, on the globe.</summary>
    private static (double Lat, double Lon) Off(double lat, double lon, double heading, double along, double right)
    {
        const double rad = Math.PI / 180;
        var bearing = heading * rad + Math.Atan2(right, along);
        var far = Math.Sqrt(along * along + right * right) / FeetPerNm / 3440.065;
        var y = Math.Asin(Math.Sin(lat * rad) * Math.Cos(far) + Math.Cos(lat * rad) * Math.Sin(far) * Math.Cos(bearing));
        var x = lon * rad + Math.Atan2(Math.Sin(bearing) * Math.Sin(far) * Math.Cos(lat * rad), Math.Cos(far) - Math.Sin(lat * rad) * Math.Sin(y));
        return (y / rad, x / rad > 180 ? x / rad - 360 : x / rad);
    }

    /// <summary>A runway of the airport XEXA: where its first end is, and its true heading.</summary>
    private sealed record Strip(string Name, string Other, double Lat, double Lon, double Heading, double Length = 9000,
        double? Displaced = null, string Surface = "ASP", string Airport = "XEXA", string Width = "150",
        double? Said = null, double? SaidHeading = null)
    {
        public string Row
        {
            get
            {
                var far = Off(Lat, Lon, Heading, Length, 0);
                return string.Join('\t', Airport, N(Said ?? Length), Width, Surface, Name, N(Lat), N(Lon), N(SaidHeading ?? Heading), Displaced is { } d ? N(d) : "",
                    Other, N(far.Lat), N(far.Lon), N((Heading + 180) % 360), "");
            }
        }

        private static string N(double v) => v.ToString("0.########", CultureInfo.InvariantCulture);

        /// <summary>The same runway landed on from its other end.</summary>
        public Strip Back() { var far = Off(Lat, Lon, Heading, Length, 0); return this with { Lat = far.Lat, Lon = far.Lon, Heading = (Heading + 180) % 360 }; }
    }

    private static readonly Strip West = new("24", "06", 47.2, 8.4, 238.4);

    /// <param name="apart">How far the parallel one is to the right, in ft.</param>
    /// <param name="beside">How far the list has both to the left of where they are.</param>
    [Theory]
    [InlineData(400, 0, "24L")]
    [InlineData(400, 50, "24L")]
    // The parallel one is the nearer one of the list, and the only one that holds the place.
    [InlineData(400, 300, null)]
    [InlineData(2000, 100, null)]
    [InlineData(200, 0, null)]
    public void A_take_off_roll_names_a_runway_only_where_the_list_leaves_no_other(double apart, double beside, string? told)
    {
        Strip At(string name, string other, double right) { var (lat, lon) = Off(West.Lat, West.Lon, West.Heading, 0, right); return West with { Name = name, Other = other, Lat = lat, Lon = lon }; }
        var runways = List(At("24L", "06R", -beside), At("24R", "06L", apart - beside));
        (double, double) On(double along) => Off(West.Lat, West.Lon, West.Heading, along, 0);
        Assert.Equal(told, RunwayMatch.Rolling(On(3000), On(3200), runways)?.Name);
    }

    private static RunwayDirectory List(params Strip[] strips) => RunwayDirectoryTests.Read(strips.Select(s => s.Row).ToArray());

    /// <summary>
    /// A landing with its contact so many feet from the beginning of the runway. The samples come once a second,
    /// <paramref name="phase"/> of a step after the contact.
    /// </summary>
    /// <param name="gives">What the gear and the tyres give, in ft, a quarter of a second after the contact.</param>
    /// <param name="every">Seconds between two samples.</param>
    /// <param name="slope">How much the ground rises on the way, in ft per ft. The sink is the one towards the ground.</param>
    /// <param name="flare">How much less it sinks each second, in ft/s.</param>
    private static Flown Land(Strip on, double along, double right = 0, double kt = 140, double phase = 0.5, double sinkFps = 2.5, double crab = 0,
        double from = 270, double wind = 10, double gives = 0.2, double every = 1, double slope = 0, double flare = 0.4, double? air = null, Func<int, SimSample, SimSample>? change = null)
    {
        var flight = new StoredFlight { Id = "a", Source = "real", StartedAt = At(0), Status = FlightStatus.Completed };
        flight.Stages.Add(new(0, S.TaxiOut, At(1), StageBasis.Observed, At(1), 0));
        flight.Stages.Add(new(1, S.Climb, At(5), StageBasis.Observed, At(5), 0));
        flight.Stages.Add(new(2, S.Approach, At(10), StageBasis.Observed, At(10), 0));
        const int contact = 100;
        flight.Stages.Add(new(3, S.TaxiIn, At(contact), StageBasis.Observed, At(contact), 0));
        List<TrackRow> rows = [];
        for (var i = -(int)(90 / every); i * every < 10; i++)
        {
            var t = (i + phase) * every;
            // On the wheels it slows down by 3 kt a second.
            var sink = t < 0 ? sinkFps + flare * -t : 0;
            var height = t < 0 ? sinkFps * -t + flare / 2 * t * t : -gives * Math.Min(1, t * 4);
            var way = t < 0 ? kt * KtToFps * t : kt * KtToFps * t - 1.5 * KtToFps * t * t;
            var (lat, lon) = Off(on.Lat, on.Lon, on.Heading, along + way, right + crab * t);
            var sample = new SimSample
            {
                Latitude = lat, Longitude = lon, OnGround = t >= 0, AltitudeFt = 1400 + height, HeightAboveGroundFt = 9 + height,
                VerticalSpeedFpm = (t < 0 ? slope * kt * KtToFps - sink : 0) * 60, GroundSpeedKt = t < 0 ? kt : kt - 3 * t, IndicatedSpeedKt = air ?? kt, HeadingMagneticDeg = on.Heading,
                WindFromDeg = from, WindSpeedKt = wind, PeakG = 1.2, SimRate = 1, Slew = false,
                TouchdownVelocityFps = t >= 0 ? sinkFps : 1, TouchdownPitchDeg = t >= 0 ? -3 : 0, TouchdownBankDeg = 0,
            };
            rows.Add(new(contact + i, At(contact + i * every), false, 0, change?.Invoke(i, sample) ?? sample));
        }
        return new(flight, rows, []);
    }

    private static Dictionary<string, Metric> Told(Flown flown, RunwayDirectory runways) =>
        FlightMetrics.From(flown.Flight, flown.Rows, flown.Events, null, runways: runways).ToDictionary(m => m.Key);

    private static double Value(Dictionary<string, Metric> m, string key) => m[key].Value ?? throw new Exception($"{key}: {m[key].Reason}");

    private static readonly string[] Keys = ["landing.runway", "landing.point", "landing.centreline", "landing.crosswind", "landing.headwind", "landing.exact"];

    private static void NoPlace(string reason, Flown flown, RunwayDirectory runways)
    {
        var m = Told(flown, runways);
        Assert.All(Keys, k => Assert.Equal((null, reason, Confidence.CantTell), (m[k].Value, m[k].Reason, m[k].Confidence)));
    }

    /// <summary>The runway and both winds are told, and only the place is not.</summary>
    private static void OnlyNoPlace(string reason, Flown flown, RunwayDirectory runways)
    {
        var m = Told(flown, runways);
        Assert.Equal(240, Value(m, "landing.runway"));
        Assert.Equal((10 * Math.Sin(31.6 * Math.PI / 180), 10 * Math.Cos(31.6 * Math.PI / 180)), (-Value(m, "landing.crosswind"), Value(m, "landing.headwind")),
            (a, b) => Math.Abs(a.Item1 - b.Item1) < 0.1 && Math.Abs(a.Item2 - b.Item2) < 0.1);
        Assert.All(["landing.point", "landing.centreline", "landing.exact"],
            k => Assert.Equal((null, reason, Confidence.CantTell), (m[k].Value, m[k].Reason, m[k].Confidence)));
    }

    [Theory]
    [InlineData(110)]
    [InlineData(140)]
    [InlineData(170)]
    public void Risk_1_the_place_is_within_150_ft_along_and_15_ft_across_and_is_never_said_to_be_exact(double kt)
    {
        var runways = List(West);
        for (var phase = 0.02; phase < 1; phase += 0.07)
            foreach (var sink in new[] { 1.5, 2.5, 5 })
                foreach (var (along, right) in new[] { (1240d, 0d), (850, 33), (2949, -48), (1551, 14) })
                    foreach (var landed in new[] { West, West.Back() })
                    {
                        var m = Told(Land(landed, along, right, kt, phase, sink, crab: 4), runways);
                        Assert.Equal(landed == West ? 240 : 60, Value(m, "landing.runway"));
                        if (m["landing.point"].Value is not { } point) { Assert.Equal("placeUnsure", m["landing.point"].Reason); continue; }
                        Assert.InRange(point, along - 150, along + 150);
                        Assert.InRange(Value(m, "landing.centreline"), right - 15, right + 15);
                        Assert.Equal((0d, 0d), (point % 100, Value(m, "landing.centreline") % 10));
                        Assert.Equal(0, Value(m, "landing.exact"));
                    }
    }

    /// <summary>The place the sim holds, so many feet from the beginning of the runway, as the samples from `from` on have it.</summary>
    private static Func<int, SimSample, SimSample> Holds(params (int From, double Along, double Right)[] places) => (i, s) =>
    {
        var (_, along, right) = places.Last(p => p.From <= i);
        var (lat, lon) = Off(West.Lat, West.Lon, West.Heading, along, right);
        return s with { TouchdownLatitude = lat, TouchdownLongitude = lon };
    };

    /// <summary>The landing before this one, on the same runway: near enough to be taken for this one's.</summary>
    private static readonly (int, double, double) Earlier = (int.MinValue, 1000, -30);

    private static void Place(double exact, double? point, double? side, Flown flown, RunwayDirectory? runways = null)
    {
        var m = Told(flown, runways ?? List(West));
        Assert.Equal((exact, point, side), (Value(m, "landing.exact"), m["landing.point"].Value, m["landing.centreline"].Value));
    }

    [Fact]
    public void Risk_1_the_place_of_the_sim_counts_only_when_it_changed_at_this_touchdown()
    {
        // The contact is at 1,640 ft, 12 ft right; worked out from the track it is about 1,600 or 1,700.
        var about = Told(Land(West, 1640, 12), List(West));
        void About(params (int, double, double)[] places) => Place(0, about["landing.point"].Value, about["landing.centreline"].Value, Land(West, 1640, 12, change: Holds(places)));
        About(Earlier);
        Place(1, 1700, 20, Land(West, 1640, 12, change: Holds(Earlier, (0, 1660, 17))));
        // A second later is still this contact, three are not, and what was there in the last second of the air is an earlier one's.
        Place(1, 1700, 20, Land(West, 1640, 12, change: Holds(Earlier, (1, 1660, 17))));
        Place(1, 1700, 20, Land(West, 1640, 12, change: Holds(Earlier, (2, 1660, 17))));
        About(Earlier, (3, 1660, 17));
        About(Earlier, (-1, 1660, 17));
        // One wrong reading in the air does not make the earlier place a new one.
        About(Earlier, (-1, 0, 0), (0, 1000, -30));
        // Beside the runway, and too far from the way flown until 2 s after the contact, which ends about 2,200 ft along.
        About(Earlier, (0, 1660, 400));
        Place(1, 3600, 20, Land(West, 1640, 12, change: Holds(Earlier, (0, 3600, 17))));
        About(Earlier, (0, 3800, 17));
        // Read in a pause only.
        var paused = Land(West, 1640, 12, change: Holds(Earlier, (1, 1660, 17), (2, 1000, -30)));
        Place(0, about["landing.point"].Value, about["landing.centreline"].Value, paused with { Rows = paused.Rows.Select(r => r.Seq == 101 ? r with { Paused = true } : r).ToList() });
        // Not read in the air: nothing says that it changed.
        Place(0, about["landing.point"].Value, about["landing.centreline"].Value, Land(West, 1640, 12, change: (i, s) => i < 0 ? s : Holds((0, 1660, 17))(i, s)));
        // Over a step too long for a point from the track the sim still has one.
        Place(1, 1700, 20, Land(West, 1640, 12, every: 1.5, change: Holds(Earlier, (0, 1660, 17))));
    }

    [Fact]
    public void Risk_1_after_a_bounce_the_place_is_that_of_the_last_contact()
    {
        // The first contact is 3 s before the last one, and the wheels are off the runway for two samples.
        Func<int, SimSample, SimSample> Bounced(params (int, double, double)[] places) => (i, s) => Holds(places)(i, i == -3 ? s with { OnGround = true } : s);
        Place(1, 1700, 20, Land(West, 1640, 12, change: Bounced(Earlier, (-3, 900, 0), (0, 1660, 17))));
        var m = Told(Land(West, 1640, 12, change: Bounced(Earlier, (-3, 900, 0))), List(West));
        Assert.Equal(0, Value(m, "landing.exact"));
        Assert.InRange(Value(m, "landing.point"), 1500, 1800);
        // Two within one sample: the later one, as the rate has it.
        Place(1, 1700, 20, Land(West, 1640, 12, change: Holds(Earlier, (0, 1500, 0), (1, 1660, 17))));
    }

    [Fact]
    public void Risk_3_a_list_that_does_not_fit_leaves_the_point_out_also_where_the_sim_gave_the_place()
    {
        var change = Holds(Earlier, (0, 1660, 17));
        Place(1, null, 20, Land(West, 1640, 12, change: change), List(West with { Said = 9400 }));
        OnlyNoPlace("runwayUnsure", Land(West, 1640, 12, change: change), List(West with { Said = 9400, SaidHeading = 245 }));
        Place(1, 1200, 20, Land(West, 1640, 12, change: change), List(West with { Displaced = 500 }));
    }

    /// <summary>How far off the told touchdown points are at most, and how many landings are told one. Error 0 with none told.</summary>
    private static (double Worst, int Told, int Of) Errors(double kt, double gives, int every)
    {
        var runways = List(West);
        var (worst, told, of) = (0d, 0, 0);
        for (var phase = 0.02; phase < 1; phase += 0.06)
            foreach (var sink in new[] { 1, 2, 3, 5, 8d })
                foreach (var flare in new[] { 0, 0.4, 2 })
                    foreach (var slope in new[] { -0.01, 0, 0.01 })
                        foreach (var along in new[] { 1240d, 1551 })
                        {
                            var m = Told(Land(West, along, 14, kt, phase, sink, crab: 4, gives: gives, every: every, slope: slope, flare: flare), runways);
                            of++;
                            Assert.Equal(240, Value(m, "landing.runway"));
                            if (m["landing.centreline"].Value is { } off) Assert.InRange(off, -1, 29);
                            if (m["landing.point"].Value is not { } point) { Assert.Equal("placeUnsure", m["landing.point"].Reason); continue; }
                            told++;
                            worst = Math.Max(worst, Math.Abs(point - along));
                        }
        return (worst, told, of);
    }

    /// <summary>The recorder samples once a second.</summary>
    [Theory]
    [InlineData(100, 1, 95)]
    [InlineData(140, 1, 80)]
    [InlineData(160, 1, 65)]
    public void Risk_1_the_place_is_within_150_ft_whatever_the_gear_gives(double kt, int every, int percent)
    {
        foreach (var gives in new[] { 0, 0.5, 1, 2 })
        {
            var (worst, told, of) = Errors(kt, gives, every);
            output.WriteLine($"ERRORS {kt} kt, {every} s, {gives} ft: worst {worst:0} ft, told {100d * told / of:0} %");
            Assert.True(worst <= 150, $"{gives} ft: {worst:0} ft");
            Assert.True(100d * told / of >= percent, $"{gives} ft: only {told} of {of} told");
        }
    }

    [Fact]
    public void Risk_1_no_point_is_told_over_a_step_of_more_than_1200_ms()
    {
        for (var phase = 0.02; phase < 1; phase += 0.07)
        {
            var m = Told(Land(West, 1300, 14, phase: phase, every: 2), List(West));
            Assert.Equal((240d, null, "placeUnsure"), (Value(m, "landing.runway"), m["landing.point"].Value, m["landing.point"].Reason));
            Assert.Equal(10, Value(m, "landing.centreline"));
        }
        // It held off: the last sample in the air says nothing of where it came down.
        Assert.Null(Told(Land(West, 1300, phase: 0.1, every: 2, change: (i, s) => i < 0 ? s with { VerticalSpeedFpm = -30, HeightAboveGroundFt = 12 } : s), List(West))["landing.point"].Value);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(1.1, true)]
    [InlineData(1.19, true)]
    [InlineData(1.3, false)]
    [InlineData(1.4, false)]
    [InlineData(1.5, false)]
    public void Risk_1_a_landing_that_held_off_and_then_dropped_has_no_point_over_a_long_step_and_a_right_one_over_a_short_one(double every, bool any)
    {
        var told = 0;
        for (var phase = 0.02; phase < 1; phase += 0.04)
            foreach (var kt in new[] { 120d, 140, 160 })
                foreach (var height in new[] { 1d, 2, 3, 5 })
                    foreach (var fall in new[] { 0.4, 0.7, 1 })
                    {
                        // It floats at a height, sinking half a foot a second, and falls evenly faster from there to the contact.
                        (double High, double Sink) Air(double t)
                        {
                            var down = height - 0.5 * fall;
                            if (-t >= fall) return (height + 0.5 * (-t - fall), 0.5);
                            var gone = t + fall;
                            return (height - 0.5 * gone - down * gone * gone / fall / fall, 0.5 + 2 * down * gone / fall / fall);
                        }
                        var m = Told(Land(West, 1300, 14, kt, phase, Air(0).Sink, every: every, change: (i, s) => i >= 0 ? s
                            : s with { HeightAboveGroundFt = 9 + Air((i + phase) * every).High, VerticalSpeedFpm = -60 * Air((i + phase) * every).Sink }), List(West));
                        Assert.Equal(240, Value(m, "landing.runway"));
                        if (m["landing.point"].Value is not { } point) continue;
                        told++;
                        Assert.InRange(point, 1150, 1450);
                    }
        Assert.Equal(any, told > 0);
    }

    [Fact]
    public void Risk_1_without_a_height_the_place_is_told_only_where_half_of_the_way_is_good_enough()
    {
        static Flown Blind(double kt, double phase, double along = 1500) => Land(West, along, kt: kt, phase: phase, change: (_, s) => s with { HeightAboveGroundFt = null });
        for (var phase = 0.02; phase < 1; phase += 0.07)
            Assert.InRange(Value(Told(Blind(110, phase), List(West)), "landing.point"), 1350, 1650);
        var fast = Told(Blind(160, 0.5, 1450), List(West));
        Assert.Equal((240, 0), ((int)Value(fast, "landing.runway"), (int)Math.Round(fast["landing.crosswind"].Value!.Value - 10 * Math.Sin((238.4 - 270) * Math.PI / 180))));
        Assert.Equal((null, "placeUnsure", 0d), (fast["landing.point"].Value, fast["landing.point"].Reason, Value(fast, "landing.centreline")));
    }

    [Fact]
    public void Risk_2_landings_on_two_runways_700_ft_apart_are_told_apart_and_one_between_them_is_not()
    {
        var left = West with { Name = "24L", Other = "06R" };
        var beside = Off(West.Lat, West.Lon, West.Heading, 0, 700);
        var right = West with { Name = "24R", Other = "06L", Lat = beside.Lat, Lon = beside.Lon };
        var runways = List(left, right);
        for (var i = 0; i < 20; i++)
        {
            var (along, off, phase) = (900 + i * 60, i * 9 - 85.0, i / 20.0);
            Assert.Equal(241, Value(Told(Land(left, along, off, phase: phase), runways), "landing.runway"));
            Assert.Equal(243, Value(Told(Land(right, along, off, phase: phase), runways), "landing.runway"));
        }
        NoPlace("noRunwayMatch", Land(left, 1300, 350), runways);

        // So near to each other that both fit: the nearer one, and none where they are as near as the place is good for.
        beside = Off(West.Lat, West.Lon, West.Heading, 0, 300);
        runways = List(left, right with { Lat = beside.Lat, Lon = beside.Lon });
        Assert.Equal((241d, 100d), (Value(Told(Land(left, 1300, 100), runways), "landing.runway"), Value(Told(Land(left, 1300, 100), runways), "landing.centreline")));
        Assert.Equal((243d, -100d), (Value(Told(Land(left, 1300, 200), runways), "landing.runway"), Value(Told(Land(left, 1300, 200), runways), "landing.centreline")));
        NoPlace("noRunwayMatch", Land(left, 1300, 152), runways);
    }

    [Fact]
    public void Risk_2_a_crossing_runway_and_a_landing_beside_or_before_the_runway_do_not_fit()
    {
        var crossing = Off(West.Lat, West.Lon, West.Heading, 1300, 0);
        var start = Off(crossing.Lat, crossing.Lon, 210, -1500, 0);
        var other = new Strip("21", "03", start.Lat, start.Lon, 210);
        Assert.Equal(240, Value(Told(Land(West, 1300), List(other, West)), "landing.runway"));
        NoPlace("noRunwayMatch", Land(West, 1300), List(other));
        Assert.Equal(220, Value(Told(Land(West, 300), List(West with { Name = "22", Other = "04", Heading = 220 })), "landing.runway"));
        NoPlace("noRunwayMatch", Land(West, 1300, 260), List(West));
        NoPlace("noRunwayMatch", Land(West, -400), List(West));
        NoPlace("noRunwayMatch", Land(West, 9400), List(West));
        Assert.Equal((-100d, 0d), (Value(Told(Land(West, -100), List(West)), "landing.point"), Value(Told(Land(West, -100), List(West)), "landing.centreline")));
    }

    [Fact]
    public void Risk_3_five_landings_far_off_to_one_side_say_that_the_scenery_does_not_fit()
    {
        Assert.True(RunwayMatch.SceneryIsBeside([70, 80, 100, 70, 90]));
        Assert.True(RunwayMatch.SceneryIsBeside([-70, -80, -100, -70, -90, -120]));
        Assert.False(RunwayMatch.SceneryIsBeside([70, 80, 100, 70]));
        Assert.False(RunwayMatch.SceneryIsBeside([70, 80, -100, 70, 90]));
        Assert.False(RunwayMatch.SceneryIsBeside([70, 80, 60, 70, 90]));
        Assert.False(RunwayMatch.SceneryIsBeside([]));

        // As the flights give them, and each of the flights keeps its own value.
        var off = Enumerable.Range(0, 5).Select(i => Value(Told(Land(West, 1200 + i * 100, 80 + i), List(West)), "landing.centreline")).ToList();
        Assert.All(off, o => Assert.Equal(80, o));
        Assert.True(RunwayMatch.SceneryIsBeside(off));
    }

    [Fact]
    public void Risk_4_the_variation_of_an_airport_does_not_turn_the_wind()
    {
        // The same runway: its name goes by the magnetic heading, which is 15 degrees less at the second airport.
        var turned = West with { Name = "22", Other = "04" };
        var none = Told(Land(West, 1300, from: 288.4, wind: 20), List(West));
        var varied = Told(Land(West, 1300, from: 288.4, wind: 20, change: (_, s) => s with { HeadingMagneticDeg = 223.4 }), List(turned));
        Assert.Equal((240d, 220d), (Value(none, "landing.runway"), Value(varied, "landing.runway")));
        foreach (var key in new[] { "landing.crosswind", "landing.headwind" }) Assert.Equal(Value(none, key), Value(varied, key));
        // 50 degrees from the right.
        Assert.Equal(-20 * Math.Sin(50 * Math.PI / 180), Value(none, "landing.crosswind"), 1);
        Assert.Equal(20 * Math.Cos(50 * Math.PI / 180), Value(none, "landing.headwind"), 1);
        // From the left and from behind.
        var left = Told(Land(West, 1300, from: 98.4, wind: 20), List(West));
        Assert.True(Value(left, "landing.crosswind") > 10 && Value(left, "landing.headwind") < -10);
        var calm = Told(Land(West, 1300, change: (_, s) => s with { WindFromDeg = null }), List(West));
        Assert.Equal(("noWind", "noWind", 1300d), (calm["landing.crosswind"].Reason, calm["landing.headwind"].Reason, Value(calm, "landing.point")));
    }

    [Theory]
    [InlineData(50, 45d)]
    [InlineData(140, null)]
    public void A_ground_speed_of_0_between_two_moving_samples_leaves_the_place_out(double kt, double? air)
    {
        // The last sample in the air says 0 kt. The slow one is nearer to the runway than a jump is, the fast one is not.
        var m = Told(Land(West, 1300, kt: kt, air: air, change: (i, s) => i == -1 ? s with { GroundSpeedKt = 0 } : s), List(West));
        Assert.Equal(240, Value(m, "landing.runway"));
        Assert.All(["landing.point", "landing.centreline", "landing.exact"],
            k => Assert.Equal((null, Confidence.CantTell, kt < 100 ? "placeUnsure" : "gap"), (m[k].Value, m[k].Confidence, m[k].Reason)));
        Assert.All(m.Values, v => Assert.True(v.Value is not { } value || double.IsFinite(value), v.Key));
    }

    [Fact]
    public void The_displaced_threshold_is_the_threshold()
    {
        var m = Told(Land(West, 2300), List(West with { Displaced = 1000 }));
        Assert.Equal(1300, Value(m, "landing.point"));
        Assert.Equal(2300, Value(Told(Land(West, 2300), List(West)), "landing.point"));
    }

    [Fact]
    public void The_values_have_their_units_and_say_that_they_are_worked_out()
    {
        var m = Told(Land(West, 1300), List(West));
        Assert.Equal(["code", "ft", "ft", "kt", "kt", "exact"], Keys.Select(k => m[k].Unit));
        Assert.All(Keys, k => Assert.Equal((Confidence.Computed, "track+runways"), (m[k].Confidence, m[k].Sources)));
        Assert.Equal((60, 241, 242, 243, 363), (RunwayMatch.Code("06"), RunwayMatch.Code("24L"), RunwayMatch.Code("24C"), RunwayMatch.Code("24R"), RunwayMatch.Code("36R")));
    }

    [Theory]
    [InlineData("WATER")]
    [InlineData("Grass")]
    [InlineData("GRS")]
    [InlineData("TURF-G")]
    [InlineData("ASP/GRS")]
    public void A_landing_on_water_or_grass_keeps_its_runway_and_winds_and_has_no_place(string surface) =>
        OnlyNoPlace("noPlaceHere", Land(West, 1300), List(West with { Surface = surface }));

    [Fact]
    public void A_landing_on_the_grass_beside_a_runway_is_told_as_one_on_the_grass()
    {
        var beside = Off(West.Lat, West.Lon, West.Heading, 0, 200);
        var grass = Told(Land(West, 1300, 200), List(West, West with { Name = "24R", Other = "06L", Lat = beside.Lat, Lon = beside.Lon, Surface = "GRS" }));
        Assert.Equal((243d, "noPlaceHere"), (Value(grass, "landing.runway"), grass["landing.point"].Reason));
        Assert.Equal(240, Value(Told(Land(West, 1300), List(West with { Surface = "ASPH-G" })), "landing.runway"));
        Assert.Equal(240, Value(Told(Land(West, 1300), List(West with { Surface = "", Width = "" })), "landing.runway"));
    }

    [Fact]
    public void A_helicopter_keeps_its_runway_and_winds_and_a_light_aircraft_in_a_strong_headwind_is_none()
    {
        OnlyNoPlace("noPlaceHere", Land(West, 1300, kt: 20), List(West));
        // The speed through the air decides: 30 kt over the ground with 55 on the dial, and the other way around.
        Assert.Equal(1300, Value(Told(Land(West, 1300, kt: 30, air: 55, wind: 25), List(West)), "landing.point"));
        OnlyNoPlace("noPlaceHere", Land(West, 1300, kt: 45, air: 35), List(West));
        // Without a speed through the air, the one over the ground.
        OnlyNoPlace("noPlaceHere", Land(West, 1300, kt: 30, change: (_, s) => s with { IndicatedSpeedKt = null }), List(West));
        // Straight down: nothing says which way it landed.
        NoPlace("noRunwayMatch", Land(West, 1300, kt: 0), List(West));
    }

    [Fact]
    public void After_a_slew_a_sim_rate_a_gap_or_a_jump_the_samples_on_the_ground_tell_the_runway_and_nothing_tells_the_place()
    {
        OnlyNoPlace("slew", Land(West, 1300, change: (i, s) => i == -9 ? s with { Slew = true } : s), List(West));
        OnlyNoPlace("simRate", Land(West, 1300, change: (i, s) => i == -9 ? s with { SimRate = 2 } : s), List(West));
        // Longer ago it says nothing about the place.
        Assert.Equal(1300, Value(Told(Land(West, 1300, change: (i, s) => i == -11 ? s with { SimRate = 2 } : s), List(West)), "landing.point"));
        var whole = Land(West, 1300);
        static Flown Without(Flown flown, int from, int to) => flown with { Rows = flown.Rows.Where(r => r.At < At(100 + from) || r.At > At(100 + to)).ToList() };
        OnlyNoPlace("gap", Without(whole, -15, -5), List(West));
        // Seconds that are missing right before the contact, too few for a gap elsewhere.
        OnlyNoPlace("gap", Without(whole, -3, -1), List(West));
        // Put on the runway from somewhere else, and it was over another runway's end before.
        var jumped = Land(West, 1300, change: (i, s) => i < 0 ? s with { Latitude = s.Latitude + 0.01 } : s);
        OnlyNoPlace("gap", jumped, List(West));

        // Nothing after the contact, a slew or a jump there, or an aircraft that stands: no name.
        NoPlace("gap", Without(jumped, 1, 20), List(West));
        NoPlace("slew", Land(West, 1300, change: (i, s) => i >= -9 ? s with { Slew = true } : s), List(West));
        NoPlace("slew", Land(West, 1300, change: (i, s) => i is -9 or 1 ? s with { Slew = true } : s), List(West));
        NoPlace("slew", Land(West, 1300, change: (i, s) => (i == -9 ? s with { Slew = true } : s) with { Latitude = s.Latitude + (i > 0 ? 0.01 : 0) }), List(West));
        var place = Off(West.Lat, West.Lon, West.Heading, 1300, 0);
        NoPlace("slew", Land(West, 1300, change: (i, s) => i == -9 ? s with { Slew = true } : i >= 0 ? s with { Latitude = place.Lat, Longitude = place.Lon, GroundSpeedKt = 0 } : s), List(West));
    }

    [Fact]
    public void An_airport_without_runways_in_the_list_and_a_list_without_any_say_so()
    {
        NoPlace("noRunwayData", Land(West, 1300), RunwayDirectory.Empty);
        NoPlace("noRunwayData", Land(West, 1300), List(West with { Lat = 48 }));
        var flown = Land(West, 1300);
        Assert.Equal("noRunwayData", FlightMetrics.From(flown.Flight, flown.Rows, [], null).Single(m => m.Key == "landing.point").Reason);
        flown.Flight.Stages.RemoveAt(3);
        NoPlace("noTouchdown", flown, List(West));
    }

    [Fact]
    public void A_name_on_the_wrong_end_of_its_runway_is_not_told() =>
        NoPlace("noRunwayMatch", Land(West, 1300), List(West with { Name = "06", Other = "24" }));

    [Theory]
    // The length the list says, its heading, whether each part of the place is told: the positions are 9,000 ft apart at 238.4 degrees.
    [InlineData(9290, 238.4, true, true)]
    [InlineData(8710, 215, true, true)]
    [InlineData(9310, 238.4, false, true)]
    [InlineData(8690, 240, false, true)]
    [InlineData(7000, 242, false, false)]
    [InlineData(12000, 215, false, false)]
    public void Risk_3_a_length_that_does_not_fit_the_positions_leaves_the_point_out_and_with_the_heading_the_centreline_too(
        double said, double heading, bool point, bool centreline)
    {
        var m = Told(Land(West, 1300, 20), List(West with { Said = said, SaidHeading = heading }));
        Assert.Equal((240, true, true), (Value(m, "landing.runway"), m["landing.crosswind"].Value is not null, m["landing.headwind"].Value is not null));
        Assert.Equal((point ? 1300 : null, point ? null : "runwayUnsure"), (m["landing.point"].Value, m["landing.point"].Reason));
        Assert.Equal((centreline ? 20 : null, centreline ? null : "runwayUnsure"), (m["landing.centreline"].Value, m["landing.centreline"].Reason));
    }

    /// <summary>The runway turned about the contact of <see cref="West"/>: its positions, with the heading of the real one or its own.</summary>
    private static Strip Turned(double by, double? heading = null)
    {
        var on = Off(West.Lat, West.Lon, West.Heading, 1300, 0);
        var start = Off(on.Lat, on.Lon, West.Heading + by, -1300, 0);
        return West with { Lat = start.Lat, Lon = start.Lon, Heading = West.Heading + by, SaidHeading = heading };
    }

    [Fact]
    public void Risk_3_a_line_that_the_heading_and_the_roll_both_contradict_has_no_place()
    {
        Assert.Equal(1300, Value(Told(Land(West, 1300), List(Turned(2.5, West.Heading))), "landing.point"));
        foreach (var by in new[] { 4, -4, 15 })
        {
            var m = Told(Land(West, 1300), List(Turned(by, West.Heading)));
            Assert.Equal((240d, null, "runwayUnsure", null), (Value(m, "landing.runway"), m["landing.point"].Value, m["landing.point"].Reason, m["landing.centreline"].Value));
        }
        // The heading alone is wrong: the roll goes along the line.
        Assert.Equal(1300, Value(Told(Land(West, 1300), List(West with { SaidHeading = 215 })), "landing.point"));
    }

    [Theory]
    // Displaced here, displaced at the other end, the length the list says for positions 9,000 ft apart, whether the point is told.
    [InlineData(200, 0, 9200, false)]
    [InlineData(200, 0, 9000, true)]
    [InlineData(140, 150, 9290, false)]
    [InlineData(1000, 0, 9200, true)]
    [InlineData(0, 0, 9200, true)]
    public void Risk_3_no_point_where_the_positions_are_the_displaced_thresholds(double here, double there, double said, bool told)
    {
        var fields = (West with { Said = said, Displaced = here }).Row.Split('\t');
        fields[^1] = there.ToString(CultureInfo.InvariantCulture);
        var m = Told(Land(West, 1500, 20), RunwayDirectoryTests.Read(string.Join('\t', fields)));
        Assert.Equal((told, told ? null : "runwayUnsure"), (m["landing.point"].Value is not null, m["landing.point"].Reason));
        Assert.Equal((240d, 20d), (Value(m, "landing.runway"), Value(m, "landing.centreline")));
    }

    [Fact]
    public void Risk_5_a_bad_landing_never_scores_higher_because_its_own_drift_took_its_place_away()
    {
        // The touch is so far beside the centreline, and it is steered back within three seconds, or not at all.
        static Flown Steered(double right, double back, double onward) => Land(West, 1300, right, change: (i, s) =>
        {
            if (i < 0) return s;
            var t = i + 0.5;
            var (lat, lon) = Off(West.Lat, West.Lon, West.Heading, 1300 + 140 * KtToFps * t - 1.5 * KtToFps * t * t, right * (1 - back * Math.Min(1, t / 3)) + onward * t);
            return s with { Latitude = lat, Longitude = lon };
        });
        static (int Number, int Counted) Score(Dictionary<string, Metric> m) => FlightScores.From([.. m.Values],
            new(3, Roles.Of(Tools.VamsysOffline), true, "XTWN", PlaceCounts: true), ScoreDraft.Current).Landing is { Number: { } n } landing ? (n, landing.Counted) : default;
        var straight = Score(Told(Land(West, 1300), List(West)));
        foreach (var strip in new[] { West, West with { SaidHeading = 215 }, West with { SaidHeading = 262 } })
            foreach (var flown in new[] { Steered(-70, 1, 0), Steered(70, 1, 0), Steered(-70, 0, 0), Steered(-60, 0, -16), Land(West, 1300, -70, crab: -14) })
            {
                var m = Told(flown, List(strip));
                Assert.InRange(Value(m, "landing.point"), 1150, 1450);
                Assert.True(Math.Abs(Value(m, "landing.centreline")) >= 50);
                // Both parts count, as they do for the straight one, and it has fewer points.
                Assert.Equal(straight.Counted, Score(m).Counted);
                Assert.True(Score(m).Number < straight.Number, $"{Score(m)} against {straight}");
            }
    }

    [Fact]
    public void Risk_3_the_shipped_list_gives_a_point_only_on_a_runway_whose_length_fits_its_positions()
    {
        // Every runway of the file with its first line, found by its data and never by a name written here.
        var shipped = RunwayDirectory.Shipped();
        Assert.True(shipped.Count > 10_000, $"{shipped.Count} runways");
        using var packed = typeof(RunwayDirectory).Assembly.GetManifestResourceStream(RunwayDirectory.Resource)!;
        using var text = new StreamReader(new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionMode.Decompress));
        var codes = text.ReadToEnd().Split('\n').Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')[0]).Distinct();
        (RunwayEnd End, double Off)? agrees = null, disagrees = null;
        foreach (var code in codes)
        {
            // One hard runway alone at its airport, so nothing else can be the reason.
            if (shipped.Ends(code) is not { Count: 2 } ends || ends[0] is not { LengthFt: { } length, DisplacedFt: null, Surface: "ASP" } end) continue;
            var off = Math.Abs(length - Geo.DistanceNm(end.Lat, end.Lon, end.FarLat, end.FarLon) * FeetPerNm);
            if (length < 4000 || Math.Abs(Geo.TurnDeg(Heading(end), int.Parse(end.Name[..2], CultureInfo.InvariantCulture) * 10)) > 60) continue;
            if (off < 100) agrees ??= (end, off);
            if (off > 320) disagrees ??= (end, off);
        }
        static double Heading(RunwayEnd e) => (Geo.BearingDeg(e.Lat, e.Lon, e.FarLat, e.FarLon) + 360) % 360;
        Dictionary<string, Metric> On(RunwayEnd e) => Told(Land(new(e.Name, "", e.Lat, e.Lon, Heading(e)), 1300), shipped);
        var (good, bad) = (On(agrees!.Value.End), On(disagrees!.Value.End));
        Assert.Equal((RunwayMatch.Code(agrees.Value.End.Name), 1300), (Value(good, "landing.runway"), Value(good, "landing.point")));
        Assert.Equal((RunwayMatch.Code(disagrees.Value.End.Name), null, "runwayUnsure"), (Value(bad, "landing.runway"), bad["landing.point"].Value, bad["landing.point"].Reason));
    }

    [Fact]
    public void A_runway_across_the_date_line_is_a_runway()
    {
        var there = new Strip("09", "27", 52, 179.99, 90);
        var m = Told(Land(there, 2280, 20), List(there));
        Assert.Equal((90d, 2300d, 20d), (Value(m, "landing.runway"), Value(m, "landing.point"), Value(m, "landing.centreline")));
    }

    [Fact]
    public void The_other_values_of_a_flight_do_not_change_with_a_runway()
    {
        foreach (var flown in new[] { Land(West, 1300), Flown.From("example-flight-approach.jsonl"), Flown.From("example-flight.jsonl") })
        {
            var without = Told(flown, RunwayDirectory.Empty);
            var with = Told(flown, List(West, UnderFixture));
            Assert.Equal(without.Values.Where(m => !Keys.Contains(m.Key)), with.Values.Where(m => !Keys.Contains(m.Key)));
            Assert.Equal(without.Keys, with.Keys);
        }
    }

    /// <summary>A runway laid under the landing of the fixture's flight: its contact is 1,500 ft past the threshold.</summary>
    private static Strip UnderFixture
    {
        get
        {
            var rows = Flown.From("example-flight-approach.jsonl").Rows;
            var at = rows.ToList().FindLastIndex(r => r.Sample.OnGround == false) + 1;
            var (a, b) = (rows[at - 1].Sample, rows[at].Sample);
            var heading = (Geo.BearingDeg(a.Latitude!.Value, a.Longitude!.Value, b.Latitude!.Value, b.Longitude!.Value) + 360) % 360;
            var start = Off(b.Latitude!.Value, b.Longitude!.Value, heading, -1500, 0);
            var name = Math.Max(1, (int)Math.Round(heading / 10));
            return new(name.ToString("00"), ((name + 17) % 36 + 1).ToString("00"), start.Lat, start.Lon, heading);
        }
    }

    private static FlightSession Session(IFlightStore store, RunwayDirectory runways) =>
        new(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet) { Runways = runways };

    private FlightStore Book(string name, DateTimeOffset since)
    {
        var path = Path.Combine(_folder.Path, name + ".db");
        QuickStore.Open(path).Dispose();
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var move = db.CreateCommand();
            move.CommandText = $"UPDATE coaching SET at = {since.ToUnixTimeMilliseconds()} WHERE kind = 'since'";
            Assert.Equal(1, move.ExecuteNonQuery());
        }
        var store = QuickStore.Open(path);
        for (var day = 9; day >= 0; day--) DebriefSessionTests.Store(store, "f" + day, day);
        return store;
    }

    [Fact]
    public void Risk_5_a_flight_from_before_the_moment_shows_its_runway_and_keeps_its_score_and_a_newer_one_counts_the_place()
    {
        var landed = Flown.From("example-flight-approach.jsonl").Flight.StartedAt;
        // The moment is the very start of the eighth of ten flights. The first three on a type have no number.
        using var bare = Book("bare", landed.AddDays(-2));
        using var listed = Book("listed", landed.AddDays(-2));
        var (without, with) = (Session(bare, RunwayDirectory.Empty), Session(listed, List(UnderFixture)));
        for (var day = 9; day >= 0; day--)
        {
            var (old, now) = (without.Debrief("f" + day, At(3000)).Debrief!, with.Debrief("f" + day, At(3000)).Debrief!);
            Assert.Equal("noRunwayData", old.Metrics["landing.runway"].Reason);
            Assert.NotNull(now.Metrics["landing.runway"].Value);
            Assert.InRange(now.Metrics["landing.point"].Value!.Value, 1300, 1500);
            var parts = now.Landing!.Parts.Where(p => p.Id is "aiming" or "centreline").ToList();
            if (day > 2)
            {
                Assert.All(parts, p => Assert.Equal((null, "before1016"), (p.Points, p.Reason)));
                Assert.Equal((old.Landing!.Number, old.Landing.State, old.Landing.Counted), (now.Landing.Number, now.Landing.State, now.Landing.Counted));
                Assert.Equal(old.Landing.Parts.Select(p => (p.Id, p.Points, p.Reason)), now.Landing.Parts.Select(p => (p.Id, p.Points, p.Reason)));
            }
            else
            {
                Assert.Equal([15d, 10d], parts.Select(p => p.Points));
                Assert.Equal((3, 5), (old.Landing!.Counted, now.Landing.Counted));
                Assert.All(old.Landing.Parts.Where(p => p.Id is "aiming" or "centreline"), p => Assert.Equal("noRunwayData", p.Reason));
                // 57.5 of 75, and 82.5 of 100 with the place.
                Assert.Equal((77, 83), (old.Landing.Number, now.Landing.Number));
            }
            Assert.Equal(old.Flight!.Number, now.Flight!.Number);
        }
        // The logbook says the same numbers as the debriefs.
        without.WorkOutBook();
        with.WorkOutBook();
        // The goals of the runway are offered once a landing has a value for them.
        IEnumerable<string> Goals(FlightSession session) => session.Insights(At(3000), TimeZoneInfo.Utc).View!.Coaching.Choices.Where(c => c is "threshold" or "centreline");
        Assert.Empty(Goals(without));
        Assert.Equal(["threshold", "centreline"], Goals(with));
        int?[] Numbers(FlightSession session) => session.Insights(At(3000), TimeZoneInfo.Utc).View!.Logbook.Select(l => l.Landing.Number).ToArray();
        Assert.Equal([77, 77, 77, 77, 77, 77, 77, null, null, null], Numbers(without));
        Assert.Equal([83, 83, 83, 77, 77, 77, 77, null, null, null], Numbers(with));
    }
}
