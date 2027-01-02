using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

public class FlightFiguresTests
{
    private readonly FlightFigures _figures = new();
    private readonly StoredFlight _flight = new() { Id = "a", Source = "real", StartedAt = At(0) };
    private long _seq;

    private void Add(double t, SimSample sample, bool paused = false, int segment = 0) =>
        _figures.Add(new TrackRow(_seq++, At(t), paused, segment, sample));

    private void Stage(S stage, double? at, double noticed, StageBasis basis = StageBasis.Observed)
    {
        var row = new StageRow(_flight.NextStageSeq++, stage, at is { } a ? At(a) : null, basis, At(noticed), 0);
        _flight.Stages.Add(row);
        _figures.Stage(row);
    }

    private FiguresView View => _figures.View(_flight);

    /// <summary>One minute of longitude at this latitude is a bit under 1 nm.</summary>
    private static SimSample At35(double lon, double alt = 500, bool ground = true, double fpm = 0, double fuel = 5000) =>
        Ground() with { Longitude = lon, AltitudeFt = alt, PressureAltitudeFt = alt, OnGround = ground, VerticalSpeedFpm = fpm, FuelKg = fuel };

    private static double Leg(double lon1, double lon2) => Geo.DistanceNm(-35, lon1, -35, lon2);

    [Fact]
    public void Slew_is_kept_from_the_take_off_to_the_landing_alone()
    {
        void Slews(double from, double to) { for (var t = from; t <= to; t++) Add(t, At35(0, ground: false) with { Slew = true }); }
        Slews(0, 5);
        Stage(S.Climb, 6, 6);
        Add(6, At35(0, ground: false) with { Slew = null });
        Assert.Null(View.Slew);
        Slews(10, 20);
        Assert.Equal(new SimStretch(At(10), At(20)), View.Slew);
        Add(21, At35(0, ground: false));
        Slews(30, 31);
        Assert.Equal(new SimStretch(At(10), At(31), Broken: true), View.Slew);
        Stage(S.TaxiIn, null, 32);
        Slews(40, 50);
        Assert.Equal(At(31), View.Slew!.To);
    }

    [Fact]
    public void The_sim_rate_is_kept_from_off_blocks_on()
    {
        void At_(double t, double? rate) => Add(t, At35(0) with { SimRate = rate });
        At_(0, 4);
        Stage(S.TaxiOut, 1, 1);
        foreach (var (t, rate) in new (double, double?)[] { (2, 1), (3, null), (4, 0) }) At_(t, rate);
        Assert.Null(View.SimRate);
        At_(5, 4);
        At_(6, 4);
        Assert.Equal(new RateStretch(At(5), At(6), false, 4, false), View.SimRate);
        At_(7, 2);
        Assert.Equal(new RateStretch(At(5), At(7), false, 4, true), View.SimRate);
        At_(8, 1);
        At_(9, 4);
        Stage(S.OnStand, 10, 10);
        At_(11, 8);
        Assert.Equal(new RateStretch(At(5), At(9), true, 4, true), View.SimRate);
    }

    [Fact]
    public void Distance_skips_a_gap_a_pause_and_a_jump()
    {
        Assert.Null(View.DistanceNm);
        Add(0, At35(0));
        Add(1, At35(0.001));
        Add(20, At35(0.05));              // gap
        Add(21, At35(0.051));
        Add(22, At35(0.052), paused: true);
        Add(23, At35(0.06));              // nothing is carried across the pause
        Add(24, At35(0.061));
        Add(25, At35(1.0));               // jump
        Add(26, At35(1.001));
        Assert.Equal(Leg(0, 0.001) * 4, View.DistanceNm!.Value, 6);
    }

    [Fact]
    public void Track_needs_ten_unbroken_seconds_and_movement()
    {
        for (var t = 0; t < 15; t++) Add(t, At35(0));
        Assert.Null(View.TrackDeg);
        for (var t = 15; t < 40; t++) Add(t, At35((t - 15) * 0.001));
        Assert.Equal(90, View.TrackDeg!.Value, 0);
        Add(60, At35(0.05));              // break
        Add(65, At35(0.055));
        Assert.Null(View.TrackDeg);
        Add(70, At35(0.06));
        Assert.Equal(90, View.TrackDeg!.Value, 0);
    }

    [Fact]
    public void G_is_the_highest_from_the_contact_to_two_seconds_after_it()
    {
        SimSample G(bool ground, double? g) => At35(0, ground: ground) with { PeakG = g };
        Add(0, G(false, 1.9));
        Add(1, G(false, 1.0));
        Add(2, G(true, 1.3));    // a first contact
        Add(3, G(false, 1.8));   // the bounce
        Add(4, G(true, 1.21));   // the last contact counts
        Add(5, G(true, 1.5));
        Add(6, G(true, 1.1));
        Add(7, G(true, 2.0));
        Stage(S.TaxiIn, 4, 8);
        Assert.Equal(1.5, View.Touchdown!.PeakG);
    }

    [Fact]
    public void Rows_without_G_have_none()
    {
        Add(0, At35(0, ground: false));
        Add(1, At35(0));
        Stage(S.TaxiIn, 1, 4);
        Assert.NotNull(View.Touchdown);
        Assert.Null(View.Touchdown!.PeakG);
    }

    [Fact]
    public void Take_off_is_the_first_Climb_also_after_a_go_around()
    {
        Stage(S.TaxiOut, 10, 15);
        Stage(S.Climb, 100, 103);
        Stage(S.Approach, 500, 510);
        Stage(S.Climb, 600, 600);
        Stage(S.TaxiIn, 900, 903);
        Assert.Equal((At(10), At(100), At(900)), (View.OffBlocksAt, View.TakeOffAt, View.LandedAt));
        Assert.Null(View.OnBlocksAt);
    }

    [Fact]
    public void Take_off_is_unknown_when_joined_in_the_air()
    {
        Stage(S.Climb, null, 30, StageBasis.Inferred);
        Stage(S.Climb, 100, 103);
        Assert.Null(View.TakeOffAt);
    }

    [Fact]
    public void Take_off_is_unknown_when_a_landing_came_first()
    {
        Stage(S.TaxiIn, 10, 13);
        Stage(S.Climb, 100, 103);
        Assert.Null(View.TakeOffAt);
    }

    [Fact]
    public void On_blocks_is_the_time_of_the_row_never_when_it_was_noticed()
    {
        Stage(S.OnStand, null, 50);
        Assert.Null(View.OnBlocksAt);
    }

    private static readonly (double? Fps, double? Pitch, double? Bank) Earlier = (4, -2, -1);
    private static readonly (double? Fps, double? Pitch, double? Bank) Now = (-2.5, -3.2, 1.1);

    private static SimSample Held((double? Fps, double? Pitch, double? Bank) v, bool ground) => At35(0, ground ? 500 : 600, ground) with
    {
        TouchdownVelocityFps = v.Fps, TouchdownPitchDeg = v.Pitch, TouchdownBankDeg = v.Bank, FuelKg = 4000, WindFromDeg = 250, WindSpeedKt = 8,
    };

    private void Airborne(double t, (double?, double?, double?) v) => Add(t, Held(v, false));
    private void Grounded(double t, (double?, double?, double?) v) => Add(t, Held(v, true));

    private (double? Rate, double? Pitch, double? Bank) Landing =>
        View.Touchdown is { } t ? (t.RateFpm, t.PitchDeg, t.BankDeg) : throw new InvalidOperationException("no touchdown");

    private static readonly (double?, double?, double?) Unknown = (null, null, null);

    /// <summary>A landing whose values changed at contact, 2 s after the last airborne row.</summary>
    private void Touch(double t, (double?, double?, double?) before, (double?, double?, double?) after)
    {
        Airborne(t - 2, before);
        Grounded(t, after);
    }

    [Fact]
    public void Touchdown_takes_the_values_that_changed_at_contact()
    {
        Airborne(7, Earlier);
        Airborne(9, Earlier);
        Grounded(10, Now);
        Assert.Null(View.Touchdown);
        Stage(S.TaxiIn, 10, 13);
        // The velocity's sign is not documented: the rate is its size.
        Assert.Equal(new TouchdownView(At(10), 150, -3.2, 1.1, 4000, 250, 8), View.Touchdown);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    public void Values_that_refresh_after_contact_are_taken(int at)
    {
        Airborne(8, Earlier);
        Grounded(10, Earlier);
        Grounded(at, Now);
        Stage(S.TaxiIn, 10, 13);
        Assert.Equal((150, -3.2, 1.1), Landing);
    }

    [Fact]
    public void Values_that_refresh_before_the_ground_flag_are_taken()
    {
        Airborne(8, Earlier);
        Airborne(9, Now);
        Grounded(10, Now);
        Stage(S.TaxiIn, 10, 13);
        Assert.Equal(150, Landing.Rate);
    }

    [Fact]
    public void Unchanged_touchdown_values_are_not_this_landing()
    {
        Airborne(8, Earlier);
        Grounded(10, Earlier);
        Grounded(13, Now);                // too late
        Stage(S.TaxiIn, 10, 13);
        Assert.Equal(Unknown, Landing);
    }

    [Theory]
    [InlineData(null, -3.2, 1.1)]
    [InlineData(2.5, null, 1.1)]
    [InlineData(2.5, -3.2, null)]
    public void An_unreadable_set_is_unknown(double? fps, double? pitch, double? bank)
    {
        Touch(10, Earlier, (fps, pitch, bank));
        Stage(S.TaxiIn, 10, 13);
        Assert.Equal(Unknown, Landing);
    }

    [Fact]
    public void Without_a_readable_baseline_nothing_is_claimed()
    {
        Airborne(8, (null, null, null));
        Grounded(10, Now);
        Stage(S.TaxiIn, 10, 13);
        Assert.Equal(Unknown, Landing);
    }

    [Fact]
    public void A_short_flight_takes_its_first_airborne_row_as_the_baseline()
    {
        Airborne(9, Earlier);
        Grounded(10, Now);
        Stage(S.TaxiIn, 10, 13);
        Assert.Equal(150, Landing.Rate);
    }

    [Fact]
    public void A_flicker_while_taxiing_does_not_replace_the_touchdown()
    {
        Touch(10, Earlier, Now);
        Stage(S.TaxiIn, 10, 13);
        Touch(100, Now, Earlier);
        Assert.Equal(At(10), View.Touchdown!.At);
    }

    [Fact]
    public void A_bounce_gives_time_and_values_of_the_last_contact()
    {
        Touch(10, Earlier, (-6, -4, 0));
        Airborne(12, (-6, -4, 0));
        Airborne(14, (-6, -4, 0));
        Grounded(15, (-1.5, -2.5, 0.5));
        Stage(S.TaxiIn, 15, 18);
        Assert.Equal((At(15), 90d), (View.Touchdown!.At, View.Touchdown.RateFpm!.Value));
    }

    [Fact]
    public void Late_refresh_after_a_bounce()
    {
        Airborne(8, Earlier);
        Grounded(10, Earlier);
        Airborne(11, Earlier);            // the hop: the first contact's values arrive on the next row
        Airborne(12, Now);
        Grounded(14, Now);
        Stage(S.TaxiIn, 14, 17);
        Assert.Equal(Unknown, Landing);
    }

    [Fact]
    public void Two_contacts_between_rows_give_the_last_values_read()
    {
        // The hop fell between two samples: no row says airborne, only the values change a second time.
        Airborne(9, Earlier);
        Grounded(10, Now);
        Grounded(11, (-1.5, -2.5, 0.5));
        Stage(S.TaxiIn, 10, 13);
        Assert.Equal((At(10), 90d), (View.Touchdown!.At, View.Touchdown.RateFpm!.Value));
    }

    [Fact]
    public void A_dropped_sample_at_the_contact_still_gives_a_touchdown()
    {
        Airborne(8, Earlier);
        Grounded(11, Now);
        Stage(S.TaxiIn, 10, 14);
        Assert.Equal((At(11), 150d), (View.Touchdown!.At, View.Touchdown.RateFpm!.Value));
    }

    [Fact]
    public void A_touch_and_go_does_not_lend_its_values_to_the_landing()
    {
        Touch(10, Earlier, Now);
        for (var t = 12; t < 60; t++) Airborne(t, Now);
        Grounded(60, Now);
        Stage(S.TaxiIn, 60, 63);
        Assert.Equal(Unknown, Landing);
    }

    private void Blocks(double? offFuel, double? onFuel)
    {
        Add(0, At35(0) with { FuelKg = offFuel });
        Stage(S.TaxiOut, 0, 0);
        Add(100, At35(0) with { FuelKg = onFuel });
        Stage(S.OnStand, 100, 100);
    }

    [Theory]
    [InlineData(5000.0, 3200.0, 1800.0)]
    [InlineData(5000.0, 6000.0, null)]
    [InlineData(null, 3200.0, null)]
    [InlineData(5000.0, null, null)]
    public void Fuel_used_is_off_blocks_minus_on_blocks(double? off, double? on, double? used)
    {
        Blocks(off, on);
        Assert.Equal(used, View.FuelUsedKg);
    }

    [Fact]
    public void Approach_lowest_starts_again_at_the_second_approach()
    {
        SimSample Agl(double feet) => At35(0, feet, ground: false) with { HeightAboveGroundFt = feet };
        Add(0, Agl(2500));
        Add(1, Agl(2000));
        Stage(S.Approach, 1, 1);
        Add(2, Agl(400));
        Assert.Equal(400, View.ApproachLowestFt);
        Stage(S.Climb, 3, 3);
        Add(4, Agl(3000));
        Stage(S.Approach, 4, 4);
        Add(5, Agl(2800));
        Assert.Equal(2800, View.ApproachLowestFt);
    }

    [Fact]
    public void Profile_stays_bounded_over_a_long_flight()
    {
        var t = 0.0;
        var (landing, gaps) = (0.0, 0);
        for (var i = 0; i < 14 * 3600; i++, t++)
        {
            if (i % 500 == 250) { t += 60 + gaps++; }
            // 100 ground changes spread over the flight, after the first take-off.
            var ground = i < 100 || (i > 1000 && i < 45000 && i % 440 < 3) || i > 14 * 3600 - 100;
            if (i == 14 * 3600 - 99) landing = t;
            Add(t, At35(0, ground ? 500 : 30000, ground));
        }
        var profile = _figures.Profile();
        Assert.True(profile.Points.Count <= 240, $"{profile.Points.Count}");
        Assert.Equal(20, profile.Gaps.Count);
        var times = profile.Points.Select(p => p.At).ToHashSet();
        Assert.All(profile.Gaps, g => Assert.True(times.Contains(g.From) && times.Contains(g.To)));
        Assert.Contains(At(landing), times);
        Assert.Equal(At(t - 1), profile.Points[^1].At);
        Assert.Equal(profile.Points.Select(p => p.At).Order(), profile.Points.Select(p => p.At));
    }

    [Fact]
    public void Profile_keeps_take_off_and_measures_height_from_the_departure()
    {
        for (var t = 0; t < 20; t++) Add(t, At35(0, 500));
        for (var t = 20; t < 40; t++) Add(t, At35(0, 1500, ground: false));
        var points = _figures.Profile().Points;
        Assert.Contains(points, p => p.At == At(20) && p.HeightFt == 1000 && p.AltitudeFt == 1500);
        Assert.Equal(0, points[0].HeightFt);
    }

    [Fact]
    public void Height_is_the_altitude_when_no_ground_was_seen()
    {
        Add(0, At35(0, 9000, ground: false));
        Assert.Equal(9000, _figures.Profile().Points[0].HeightFt);
    }

    [Fact]
    public void A_published_profile_never_changes()
    {
        Add(0, At35(0));
        var first = _figures.Profile();
        Add(1, At35(0));
        Add(30, At35(0));
        Assert.Single(first.Points);
        Assert.Empty(first.Gaps);
    }

    [Fact]
    public void A_rebuild_from_millisecond_rows_keeps_a_touchdown_stamped_with_a_finer_clock()
    {
        const double fine = 0.0004567;
        Add(9 + fine, Held(Earlier, false));
        Add(10 + fine, Held(Now, true));
        Stage(S.TaxiIn, 10 + fine, 13 + fine);
        var stored = new[] { new TrackRow(0, At(9), false, 0, Held(Earlier, false)), new TrackRow(1, At(10), false, 0, Held(Now, true)) };

        var again = FlightFigures.From(stored, _flight.Stages);

        Assert.Equal(150, again.View(_flight).Touchdown?.RateFpm);
        Assert.Equal(View.Touchdown, again.View(_flight).Touchdown);
        Assert.Equal(_figures.Profile().Points, again.Profile().Points);
    }

    [Fact]
    public void Thousands_of_gaps_and_ground_changes_neither_overflow_nor_coarsen_the_profile()
    {
        var t = 0.0;
        for (var i = 0; i < 5000; i++, t += 20) Add(t, At35(0));
        for (var i = 0; i < 5000; i++, t++) Add(t, At35(0, 500, ground: i % 2 == 0));
        var from = t;
        for (var i = 0; i < 600; i++, t++) Add(t, At35(0, 30000, ground: false));

        var points = _figures.Profile().Points;

        Assert.True(points.Count <= 240, $"{points.Count}");
        var late = points.Where(p => p.At >= At(from)).Select(p => p.At).ToList();
        Assert.True(late.Count >= 5, $"{late.Count} points in the last ten minutes");
    }

    [Fact]
    public void A_landing_without_a_touchdown_does_not_keep_the_earlier_one()
    {
        Touch(10, Earlier, Now);
        Stage(S.TaxiIn, 10, 13);
        Stage(S.Climb, 20, 23);
        Stage(S.TaxiIn, 500, 503);
        Assert.Null(View.Touchdown);
    }

    [Fact]
    public void Profile_points_say_whether_the_aircraft_was_on_the_ground()
    {
        Add(0, At35(0, 500));
        Add(20, At35(0, 100, ground: false));
        Assert.Equal([true, false], _figures.Profile().Points.Select(p => p.OnGround));
    }

    [Fact]
    public void Last_seen_is_the_last_row_of_segment_0_until_confirmed()
    {
        Add(0, At35(0));
        Add(1, At35(0.001), segment: 1);
        Assert.Equal(At(0), _figures.LastSeen!.At);
        _figures.Confirmed();
        Assert.Equal((At(1), 0.001), (_figures.LastSeen!.At, _figures.LastSeen.Longitude));
    }

    [Fact]
    public void Unreadable_ignores_everything()
    {
        var none = FlightFigures.Unreadable;
        none.Add(new TrackRow(0, At(0), false, 0, Ground()));
        none.Stage(new StageRow(0, S.TaxiOut, At(0), StageBasis.Observed, At(0), 0));
        _flight.Stages.Add(new StageRow(0, S.TaxiOut, At(0), StageBasis.Observed, At(0), 0));
        var view = none.View(_flight);
        Assert.False(view.Readable);
        Assert.Null(view.OffBlocksAt);
        Assert.Null(view.DistanceNm);
        Assert.Null(none.LastSeen);
        Assert.Empty(none.Profile().Points);
    }

    [Fact]
    public void The_take_off_speed_is_known_only_where_the_aircraft_was_seen_to_leave_the_ground()
    {
        List<TrackRow> rows = [];
        double? Speed(params (double At, double Kt, bool Ground)[] seen)
        {
            rows = [.. seen.Select((s, i) => new TrackRow(i, At(s.At), false, 0, At35(0, ground: s.Ground) with { GroundSpeedKt = s.Kt }))];
            return FlightFigures.From(rows, []).TakeOffKt;
        }
        Assert.Equal(150, Speed((0, 148, true), (1, 150, false), (2, 155, false), (900, 420, false)));
        Assert.Null(Speed((0, 420, false), (1, 420, false)));
        // The take-off was missed, and a lift off the stand is none.
        Assert.Null(Speed((0, 20, true), (400, 380, false)));
        Assert.Null(Speed((0, 0, true), (1, 0, false)));
    }

    [Fact]
    public void From_rows_equals_feeding_them_live()
    {
        var rows = new List<TrackRow>();
        void Both(double t, SimSample sample)
        {
            var row = new TrackRow(_seq++, At(t), false, 0, sample);
            rows.Add(row);
            _figures.Add(row);
        }
        Both(0, At35(0, fuel: 5000));
        Stage(S.TaxiOut, 0, 0);
        for (var t = 1; t < 200; t++)
            Both(t, At35(t * 0.001, 500 + t * 20, ground: false, fpm: -100, fuel: 4900) with { TouchdownVelocityFps = 4, TouchdownPitchDeg = -2, TouchdownBankDeg = -1 });
        Stage(S.Climb, 1, 4);
        Stage(S.Approach, 150, 160.5);    // noticed by a sample the recorder dropped
        Both(200, At35(0.2, 500, fuel: 4000) with { TouchdownVelocityFps = -2, TouchdownPitchDeg = -3, TouchdownBankDeg = 1 });
        Stage(S.TaxiIn, 200, 203);
        Stage(S.OnStand, 200, 203);

        var again = FlightFigures.From(rows, _flight.Stages);
        Assert.Equal(120, View.Touchdown?.RateFpm);
        Assert.Equal(View, again.View(_flight));
        Assert.Equal(_figures.Profile().Points, again.Profile().Points);
        Assert.Equal(_figures.LastSeen, again.LastSeen);
    }
}
