using WayPoint.Tests.Plugins;
using System.Collections.Concurrent;
using System.Threading.Channels;
using WayPoint.App;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Tests;

public class SampleAssemblerTests
{
    private static IEnumerable<SimField> Numbers => SimVariables.All.Where(v => v.Unit is not null).Select(v => v.Field);

    private static SimSample? Round(SampleAssembler a, params SimField[] leaveOut)
    {
        SimSample? done = null;
        foreach (var field in Numbers.Except(leaveOut)) done = a.Set(field, 1, Support.T0) ?? done;
        return done;
    }

    [Fact]
    public void A_full_round_gives_one_sample()
    {
        var a = new SampleAssembler();
        a.SetText(SimField.Title, "Example Twinjet");
        var s = Round(a)!;
        Assert.Equal(("Example Twinjet", 1d, true), (s.AircraftTitle, s.Latitude, s.OnGround));
        Assert.Equal(0.45359237, s.FuelKg!.Value, 8);
    }

    [Fact]
    public void The_touchdown_values_are_kept_raw()
    {
        var a = new SampleAssembler();
        a.Set(SimField.TouchdownVelocity, -2.5, Support.T0);
        a.Set(SimField.TouchdownPitch, -3.2, Support.T0);
        a.Set(SimField.TouchdownBank, 1.1, Support.T0);
        a.Set(SimField.TouchdownLatitude, 47.5, Support.T0);
        a.Set(SimField.TouchdownLongitude, -8.25, Support.T0);
        var s = Round(a, SimField.TouchdownVelocity, SimField.TouchdownPitch, SimField.TouchdownBank, SimField.TouchdownLatitude, SimField.TouchdownLongitude)!;
        Assert.Equal((-2.5, -3.2, 1.1, 47.5, -8.25), (s.TouchdownVelocityFps, s.TouchdownPitchDeg, s.TouchdownBankDeg, s.TouchdownLatitude, s.TouchdownLongitude));
    }

    [Fact]
    public void Missing_is_null()
    {
        var a = new SampleAssembler();
        Round(a);
        Assert.Null(Round(a, SimField.FuelWeight));
        var s = a.Set(SimField.Latitude, 2, Support.T0)!;
        Assert.Null(s.FuelKg);
        Assert.Equal(1, s.Latitude);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(91)]
    public void Unusable_is_null(double value)
    {
        var a = new SampleAssembler();
        a.Set(SimField.Latitude, value, Support.T0);
        Assert.Null(Round(a, SimField.Latitude)!.Latitude);
    }

    [Fact]
    public void A_round_older_than_two_seconds_is_dropped()
    {
        var a = new SampleAssembler();
        a.Set(SimField.Latitude, 1, Support.T0);
        a.Set(SimField.Longitude, 2, Support.T0.AddSeconds(2.1));
        // The repeat ends the round 1 s later: it holds nothing from before the silence.
        var s = a.Set(SimField.Longitude, 3, Support.T0.AddSeconds(3.1))!;
        Assert.Equal((null, 2d), (s.Latitude, s.Longitude));
    }

    [Fact]
    public void Empty_differs_from_not_read_and_texts_are_trimmed()
    {
        var a = new SampleAssembler();
        a.SetText(SimField.AtcId, "");
        a.SetText(SimField.AtcModel, "  XTWN ");
        var s = Round(a)!;
        Assert.Equal(("", "XTWN", null), (s.AtcId, s.AtcModel, s.AtcAirline));
    }

    [Fact]
    public void A_rejected_text_reads_null_and_texts_do_not_complete_a_round()
    {
        var a = new SampleAssembler();
        a.SetText(SimField.AtcId, "X-EXMP");
        a.Reject(SimField.AtcId);
        a.SetText(SimField.AtcId, "X-EXMP");
        Assert.Null(a.Set(SimField.AtcId, 1, Support.T0));
        Assert.Null(Round(a)!.AtcId);
    }

    [Fact]
    public void A_flight_load_clears_the_atc_strings_but_not_the_title()
    {
        var a = new SampleAssembler();
        a.SetText(SimField.Title, "Example Twinjet");
        a.SetText(SimField.AtcId, "X-EXMP");
        a.ClearAtc();
        var s = Round(a)!;
        Assert.Equal(("Example Twinjet", null), (s.AircraftTitle, s.AtcId));
    }

    private static SimSample RoundAt(SampleAssembler a, double seconds)
    {
        SimSample? done = null;
        foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false }))
            done ??= a.Set(v.Field, v.Min <= 1 && v.Max >= 1 ? 1 : v.Min, DateTimeOffset.UnixEpoch.AddSeconds(seconds));
        return done!;
    }

    [Theory]
    [InlineData(1d, null, true)]
    [InlineData(null, 1d, true)]
    [InlineData(0d, 1d, true)]
    [InlineData(0d, 0d, null)]
    [InlineData(0d, null, null)]
    [InlineData(null, null, null)]
    public void Either_parking_brake_variable_reading_1_is_set_and_nothing_is_released(double? stock, double? own, bool? set)
    {
        var a = new SampleAssembler(Support.Declared);
        if (stock is { } s) a.Set(SimField.ParkingBrake, s, DateTimeOffset.UnixEpoch);
        if (own is { } o) a.SetDeclared("fenix-a320.parkingBrakeSwitch", o, DateTimeOffset.UnixEpoch);
        // Optional: the round is complete without them.
        Assert.Equal(set, RoundAt(a, 1).ParkingBrakeSet);
    }

    [Fact]
    public void A_brake_value_is_kept_over_one_late_delivery_and_dropped_once_older_than_5_s()
    {
        var a = new SampleAssembler(Support.Declared);
        a.SetDeclared("fenix-a320.parkingBrakeSwitch", 1, DateTimeOffset.UnixEpoch);
        Assert.Equal(true, RoundAt(a, 2).ParkingBrakeSet);
        Assert.Equal(true, RoundAt(a, 5).ParkingBrakeSet);
        Assert.Null(RoundAt(a, 5.5).ParkingBrakeSet);
    }

    [Fact]
    public void A_flight_load_clears_the_parking_brake()
    {
        var a = new SampleAssembler();
        a.Set(SimField.ParkingBrake, 1, DateTimeOffset.UnixEpoch);
        a.ClearBrake();
        Assert.Null(RoundAt(a, 1).ParkingBrakeSet);
    }

    [Fact]
    public void A_rejected_variable_is_not_waited_for()
    {
        var a = new SampleAssembler();
        a.Reject(SimField.Engine3);
        a.Reject(SimField.Engine4);
        var s = Round(a, SimField.Engine3, SimField.Engine4)!;
        Assert.Equal([true, true, null, null], s.EnginesRunning);
    }

    private static SimSample End(SampleAssembler a, double seconds)
    {
        SimSample? done = null;
        foreach (var field in Numbers.Where(f => f != SimField.GForce)) done = a.Set(field, 1, Support.At(seconds)) ?? done;
        return done!;
    }

    [Fact]
    public void The_peak_of_a_round_is_its_highest_value_and_is_cleared_with_the_sample()
    {
        var a = new SampleAssembler();
        foreach (var (g, t) in new[] { (1.0, 0.1), (1.4, 0.4), (1.1, 0.9) }) Assert.Null(a.Set(SimField.GForce, g, Support.At(t)));
        Assert.Equal(1.4, End(a, 1).PeakG);
        Assert.Null(End(a, 2).PeakG);
    }

    [Fact]
    public void A_peak_is_not_carried_over_a_silence_that_begins_after_a_sample()
    {
        var a = new SampleAssembler();
        End(a, 0);
        a.Set(SimField.GForce, 2, Support.At(0.1));
        Assert.Null(End(a, 60).PeakG);
        a.Set(SimField.GForce, 2, Support.At(61));
        a.Set(SimField.GForce, 1.2, Support.At(70));
        Assert.Equal(1.2, End(a, 70.5).PeakG);
    }

    [Fact]
    public void A_clock_set_back_clears_the_peak()
    {
        var a = new SampleAssembler();
        a.Set(SimField.GForce, 2, Support.At(100));
        a.Set(SimField.GForce, 1.1, Support.At(50));
        Assert.Equal(1.1, End(a, 50.5).PeakG);
        a.Set(SimField.GForce, 2, Support.At(100));
        Assert.Null(End(a, 60).PeakG);
    }

    [Fact]
    public void A_rejected_peak_is_null_and_a_peak_alone_makes_no_sample()
    {
        var a = new SampleAssembler();
        for (var i = 0; i < 100; i++) Assert.Null(a.Set(SimField.GForce, 1, Support.At(i / 40d)));
        a.Reject(SimField.GForce);
        a.Set(SimField.GForce, 2, Support.At(3));
        Assert.Null(End(a, 3).PeakG);
    }

    [Fact]
    public void The_new_values_reach_the_sample()
    {
        var a = new SampleAssembler();
        var s = Round(a)!;
        Assert.Equal((1, true, 1d, true, 1d, 1d, true), (s.FlapsIndex, s.GearDown, s.SimRate, s.Slew,
            s.LocaliserNeedle, s.GlideSlopeNeedle, s.HasGlideSlope));
        Assert.Equal(1d, s.PeakG);
    }
}

/// <summary>Where the aircraft stands, by the sim's own word.</summary>
public class GroundReadsTests
{
    private static readonly (SimField Field, double Value, Func<SimSample, object?> Of, object Read)[] New =
    [
        (SimField.OnRunway, 1, s => s.OnRunway, true), (SimField.OnParkingSpot, 0, s => s.OnParkingSpot, false),
        (SimField.PushbackAttached, 1, s => s.PushbackAttached, true), (SimField.PushbackState, 3, s => s.PushbackState, 3),
        (SimField.ForwardSpeed, -2.5, s => s.ForwardSpeedKt, -2.5), (SimField.HeadingTrue, 274.6, s => s.HeadingTrueDeg, 274.6),
        (SimField.Thrust1, 23.7, s => s.ThrustPct[0], 23.7), (SimField.Thrust2, 76, s => s.ThrustPct[1], 76d),
        (SimField.Thrust3, 0, s => s.ThrustPct[2], 0d), (SimField.Thrust4, 101.5, s => s.ThrustPct[3], 101.5),
    ];
    public static TheoryData<SimField> Fields => new(New.Select(n => n.Field));

    private static void Send(SampleAssembler a, double at)
    {
        foreach (var n in New) Assert.Null(a.Set(n.Field, n.Value, Support.At(at)));
    }

    /// <summary>One round of all that a round waits for, with the altimeter beside it.</summary>
    private static SimSample Round(SampleAssembler a, double at)
    {
        a.Set(SimField.Altimeter, 1002, Support.At(at));
        SimSample? done = null;
        foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false, Peak: false })) done = a.Set(v.Field, 1, Support.At(at)) ?? done;
        Assert.NotNull(done);
        Assert.Equal((1d, 1d, true, 1002d), (done.Latitude, done.GroundSpeedKt, done.OnGround, done.AltimeterHpa));
        return done;
    }

    private static void Reads(SimSample s, params SimField[] but) =>
        Assert.All(New, n => Assert.Equal(but.Contains(n.Field) ? null : n.Read, n.Of(s)));

    [Theory, MemberData(nameof(Fields))]
    public void One_the_sim_refuses_costs_no_sample_and_no_other_value(SimField refused)
    {
        var a = new SampleAssembler();
        Send(a, 0);
        a.Reject(refused);
        Reads(Round(a, 0), refused);
        Send(a, 1);
        Reads(Round(a, 1), refused);
    }

    [Fact]
    public void One_the_sim_stopped_sending_and_one_of_the_flight_before_are_gone()
    {
        var a = new SampleAssembler();
        Send(a, 0);
        Reads(Round(a, 5));
        Reads(Round(a, 5.1), [.. New.Select(n => n.Field)]);
        Send(a, 6);
        a.ClearBrake();
        Reads(Round(a, 6), [.. New.Select(n => n.Field)]);
    }

    [Theory]
    [InlineData(SimField.OnRunway, 2)]
    [InlineData(SimField.OnParkingSpot, -1)]
    [InlineData(SimField.PushbackAttached, 0.5)]
    [InlineData(SimField.PushbackState, 4)]
    [InlineData(SimField.PushbackState, -1)]
    [InlineData(SimField.ForwardSpeed, 2001)]
    [InlineData(SimField.ForwardSpeed, double.NaN)]
    [InlineData(SimField.HeadingTrue, 361)]
    [InlineData(SimField.Thrust4, -1)]
    public void One_out_of_its_range_is_not_read_and_the_one_before_is_not_kept(SimField field, double value)
    {
        var a = new SampleAssembler();
        Send(a, 0);
        a.Set(field, value, Support.At(1));
        Reads(Round(a, 1), field);
    }
}

public class SimVariablesTests
{
    [Fact]
    public void Dead_variables_are_not_read()
    {
        var names = Support.Reads.All.Select(v => v.Name).ToList();
        foreach (var dead in new[] { "APU PCT RPM", "SPOILERS ARMED" })
            Assert.DoesNotContain(dead, names);
        Assert.Equal(70, names.Count);
        // The stock brake variable read 0 all flight on the owner's aircraft: a 0 is never "released".
        var assembler = new SampleAssembler(Support.Declared);
        var at = DateTimeOffset.UnixEpoch;
        assembler.Set(SimField.ParkingBrake, 0, at);
        assembler.SetDeclared("fenix-a320.parkingBrakeSwitch", 0, at);
        SimSample? sample = null;
        foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false }))
            sample ??= assembler.Set(v.Field, 0, at);
        Assert.Null(sample!.ParkingBrakeSet);
        Assert.All(SimVariables.All, v => Assert.Same(v, SimVariables.Get(v.Field)));
    }

    [Fact]
    public void The_text_variables_come_last_and_have_no_unit()
    {
        var atc = new[] { SimField.AtcModel, SimField.AtcType, SimField.AtcId, SimField.AtcAirline, SimField.AtcFlightNumber };
        Assert.Equal(["ATC MODEL", "ATC TYPE", "ATC ID", "ATC AIRLINE", "ATC FLIGHT NUMBER"], atc.Select(f => SimVariables.Get(f).Name));
        Assert.All(atc, f => Assert.Null(SimVariables.Get(f).Unit));
        Assert.Equal(33, (int)SimField.AtcModel);
    }

    [Fact]
    public void The_scoring_variables_are_read_in_their_units_and_only_G_at_every_frame()
    {
        var fields = new[] { SimField.GForce, SimField.FlapsIndex, SimField.GearHandle, SimField.SimRate, SimField.Slew,
            SimField.Localiser, SimField.GlideSlope, SimField.HasGlideSlope };
        Assert.Equal(
            [("G FORCE", "gforce", -20d, 20d), ("FLAPS HANDLE INDEX", "number", 0d, 50d), ("GEAR HANDLE POSITION", "bool", 0d, 1d),
             ("SIMULATION RATE", "number", 0d, 1000d), ("IS SLEW ACTIVE", "bool", 0d, 1d), ("NAV CDI:1", "number", -127d, 127d),
             ("NAV GSI:1", "number", -119d, 119d), ("NAV HAS GLIDE SLOPE:1", "bool", 0d, 1d)],
            fields.Select(SimVariables.Get).Select(v => (v.Name, v.Unit!, v.Min, v.Max)));
        Assert.Equal([SimField.GForce], SimVariables.All.Where(v => v.Peak).Select(v => v.Field));
    }

    [Fact]
    public void The_touchdown_variables_are_read_in_the_probed_units()
    {
        var read = new[] { SimField.TouchdownVelocity, SimField.TouchdownPitch, SimField.TouchdownBank, SimField.TouchdownLatitude, SimField.TouchdownLongitude }.Select(SimVariables.Get)
            .Select(v => (v.Name, v.Unit, v.Min, v.Max));
        Assert.Equal(
            [("PLANE TOUCHDOWN NORMAL VELOCITY", "feet per second", -50d, 50d),
             ("PLANE TOUCHDOWN PITCH DEGREES", "degrees", -90d, 90d),
             ("PLANE TOUCHDOWN BANK DEGREES", "degrees", -90d, 90d),
             ("PLANE TOUCHDOWN LATITUDE", "degrees", -90d, 90d),
             ("PLANE TOUCHDOWN LONGITUDE", "degrees", -180d, 180d)], read);
    }

    [Fact]
    public void The_sim_name_is_mapped() =>
        Assert.Equal(("MSFS 2024", "MSFS"), (SimVariables.DisplayName("SunRise"), SimVariables.DisplayName("KittyHawk")));

    [Fact]
    public void Every_field_stands_at_its_own_index_and_the_newest_come_last()
    {
        // Risk 1: the link asks for each variable by its field's number, so one out of place would mix up the reading.
        Assert.Equal(Enum.GetValues<SimField>().Length, SimVariables.All.Count);
        for (var i = 0; i < SimVariables.All.Count; i++) Assert.Equal((SimField)i, SimVariables.All[i].Field);
        Assert.Equal(
            [(SimField.Mach, "AIRSPEED MACH", "mach", 0d, 3d, false), (SimField.Autopilot, "AUTOPILOT MASTER", "bool", 0d, 1d, true),
             (SimField.FlapPositions, "FLAPS NUM HANDLE POSITIONS", "number", 0d, 50d, false)],
            SimVariables.All.SkipLast(19).TakeLast(3).Select(v => (v.Field, v.Name, v.Unit!, v.Min, v.Max, v.Optional)));
        Assert.Equal(
            [(SimField.Altimeter, "KOHLSMAN SETTING MB:1", "millibars", 870d, 1085d, true), (SimField.Pitch, "PLANE PITCH DEGREES", "degrees", -90d, 90d, true),
             (SimField.TimeOfDay, "ZULU TIME", "seconds", 0d, 86400d, true), (SimField.DayOfMonth, "ZULU DAY OF MONTH", "number", 1d, 31d, true),
             (SimField.MonthOfYear, "ZULU MONTH OF YEAR", "number", 1d, 12d, true), (SimField.Year, "ZULU YEAR", "number", 1d, 9999d, true),
             (SimField.AbsoluteTime, "ABSOLUTE TIME", "seconds", 1d, 315_537_897_599d, true)],
            SimVariables.All.SkipLast(12).TakeLast(7).Select(v => (v.Field, v.Name, v.Unit!, v.Min, v.Max, v.Optional)));
        Assert.Equal(
            [(SimField.OnRunway, "ON ANY RUNWAY", "bool", 0d, 1d, true), (SimField.OnParkingSpot, "ATC ON PARKING SPOT", "bool", 0d, 1d, true),
             (SimField.PushbackAttached, "PUSHBACK ATTACHED", "bool", 0d, 1d, true), (SimField.PushbackState, "PUSHBACK STATE", "enum", 0d, 3d, true),
             (SimField.ForwardSpeed, "VELOCITY BODY Z", "knots", -2000d, 2000d, true), (SimField.HeadingTrue, "PLANE HEADING DEGREES TRUE", "degrees", -360d, 360d, true)],
            SimVariables.All.SkipLast(4).TakeLast(6).Select(v => (v.Field, v.Name, v.Unit!, v.Min, v.Max, v.Optional)));
        Assert.Equal(
            [(SimField.Thrust1, "TURB ENG N1:1", "percent", 0d, 200d, true), (SimField.Thrust2, "TURB ENG N1:2", "percent", 0d, 200d, true),
             (SimField.Thrust3, "TURB ENG N1:3", "percent", 0d, 200d, true), (SimField.Thrust4, "TURB ENG N1:4", "percent", 0d, 200d, true)],
            SimVariables.All.TakeLast(4).Select(v => (v.Field, v.Name, v.Unit!, v.Min, v.Max, v.Optional)));
        Assert.Equal(("L:FSDT_GSX_BOARDING_CARGO_PERCENT", "number", 0d, 100d),
            Support.Declared.Single(v => v.Key == "gsx.cargo").Variable is var cargo ? (cargo.Name, cargo.Unit, cargo.Min, cargo.Max) : default);
        // No round waits for a declared one: they come after these.
        Assert.Equal([SimField.ParkingBrake, SimField.Temperature, SimField.Visibility, SimField.SeaLevelPressure, SimField.Autopilot,
                SimField.Altimeter, SimField.Pitch, SimField.TimeOfDay, SimField.DayOfMonth, SimField.MonthOfYear, SimField.Year, SimField.AbsoluteTime,
                SimField.OnRunway, SimField.OnParkingSpot, SimField.PushbackAttached, SimField.PushbackState, SimField.ForwardSpeed, SimField.HeadingTrue,
                SimField.Thrust1, SimField.Thrust2, SimField.Thrust3, SimField.Thrust4],
            SimVariables.All.Where(v => v.Optional).Select(v => v.Field));
        Assert.Equal(["gsx.refuel", "gsx.boarding", "gsx.boarded", "gsx.cargo", "gsx.catering", "gsx.pushback", "any2gsx.port", "a220-300.parkingBrakeSwitch", "a220-300.autopilotMaster", "fenix-a320.parkingBrakeSwitch"], Support.Declared.Select(v => v.Key));
        Assert.DoesNotContain(SimVariables.All, v => v.Peak && v.Field is SimField.Mach or SimField.Autopilot or SimField.FlapPositions);
    }
}

public class CoreValuesSampleTests
{
    private static SimSample Round(SampleAssembler a, Func<SimField, double> value, params SimField[] leaveOut)
    {
        SimSample? done = null;
        foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false }).Where(v => !leaveOut.Contains(v.Field)))
            done ??= a.Set(v.Field, value(v.Field), Support.T0);
        return done!;
    }

    private static double Usual(SimField f) => SimVariables.Get(f) is { Min: <= 1, Max: >= 1 } ? 1 : SimVariables.Get(f).Min;

    [Fact]
    public void A_round_carries_Mach_flap_positions_and_the_autopilot_as_read()
    {
        var a = new SampleAssembler();
        a.Set(SimField.Autopilot, 1, Support.T0);
        var s = Round(a, f => f switch { SimField.Mach => 0.78, SimField.FlapPositions => 5, SimField.FlapsIndex => 2, _ => Usual(f) });
        Assert.Equal((0.78, 5, 2, true), (s.Mach, s.FlapPositions, s.FlapsIndex, s.AutopilotMaster));
        a.Set(SimField.Autopilot, 0, Support.T0);
        Assert.False(Round(a, Usual).AutopilotMaster);
    }

    [Theory]
    [InlineData(40, 40)]
    [InlineData(0, 0)]
    [InlineData(101, null)]
    [InlineData(-1, null)]
    public void GSX_cargo_is_carried_as_read_within_0_to_100_and_the_round_does_not_wait_for_it(double read, int? expected)
    {
        // Risk 2: a value out of range never reaches the flow; a 0 is passed on and judged there.
        Assert.Null(Round(new SampleAssembler(Support.Declared), Usual).Whole("gsx.cargo"));
        var a = new SampleAssembler(Support.Declared);
        a.SetDeclared("gsx.cargo", read, Support.T0);
        Assert.Equal(expected, Round(a, Usual).Whole("gsx.cargo"));
    }

    [Fact]
    public void The_round_does_not_wait_for_the_autopilot_but_waits_for_Mach_and_flap_positions()
    {
        // Optional: an aircraft that never sends it still gives samples.
        var a = new SampleAssembler();
        Assert.Null(Round(a, Usual).AutopilotMaster);
        Assert.Null(Round(new SampleAssembler(), Usual, SimField.Mach));
        var rejected = new SampleAssembler();
        rejected.Reject(SimField.Mach);
        rejected.Reject(SimField.FlapPositions);
        var s = Round(rejected, Usual, SimField.Mach, SimField.FlapPositions);
        Assert.Equal((null, null), (s.Mach, s.FlapPositions));
    }

    [Theory]
    [InlineData(SimField.Mach, 9)]
    [InlineData(SimField.Mach, -0.1)]
    [InlineData(SimField.FlapsIndex, 99)]
    [InlineData(SimField.FlapPositions, 99)]
    [InlineData(SimField.Autopilot, 2)]
    [InlineData(SimField.Mach, double.NaN)]
    public void A_value_out_of_range_is_not_read(SimField field, double value)
    {
        // Risk 3.
        var a = new SampleAssembler();
        if (SimVariables.Get(field).Optional) a.Set(field, value, Support.T0);
        var s = Round(a, f => f == field ? value : Usual(f));
        object? read = field switch
        {
            SimField.Mach => s.Mach, SimField.FlapsIndex => s.FlapsIndex, SimField.FlapPositions => s.FlapPositions, _ => s.AutopilotMaster,
        };
        Assert.Null(read);
    }
}

public class FlapNamesTests
{
    [Theory]
    [InlineData("A320", 0, "0")]
    [InlineData("A320", 1, "1")]
    [InlineData("A320", 2, "1+F")]
    [InlineData("A20N", 3, "2")]
    [InlineData("A321", 4, "3")]
    [InlineData("A319", 5, "FULL")]
    [InlineData("A320", 6, null)]
    [InlineData("A320", -1, null)]
    [InlineData("A320", null, null)]
    [InlineData("XTWN", 1, null)]
    [InlineData(null, 1, null)]
    public void The_A320_family_is_named_and_a_type_without_a_row_gets_no_name(string? type, int? index, string? name) =>
        Assert.Equal(name, Support.Aircraft.Facts(type, null).FlapNames is { } names && index >= 0 && index < names.Count ? names[index.Value] : null);

    private static bool Knows(string? type) => Support.Aircraft.Facts(type, null).FlapNames is not null;

    [Fact]
    public void Only_types_with_a_row_are_known() =>
        Assert.Equal((true, false, false), (Knows("A319"), Knows("XTWN"), Knows(null)));
}

public sealed class SimLinkSourceTests : IAsyncDisposable
{
    private sealed class Link : ISimLink
    {
        public readonly ConcurrentQueue<Action<Action<SimLinkMessage>>> Script = new();
        public int Checks;
        public bool Disposed;
        public volatile bool Dead;
        public void Pump(TimeSpan wait, Action<SimLinkMessage> deliver)
        {
            if (Script.TryDequeue(out var step)) step(deliver);
            else Thread.Sleep(1);
        }
        public void CheckAlive()
        {
            Interlocked.Increment(ref Checks);
            if (Dead) throw new SimLinkLostException();
        }
        /// <summary>The sim's side of a question about airports; it may throw.</summary>
        public Action<AirportAsk>? OnAsk;
        public void AskAirports(uint request) => OnAsk?.Invoke(new(request, AirportPart.Head, null));
        public void AskAirport(uint request, AirportPart part, string ident) => OnAsk?.Invoke(new(request, part, ident));
        public void Dispose() => Disposed = true;
    }

    private sealed class Factory : ISimLinkFactory
    {
        public readonly ConcurrentQueue<Link> Links = new();
        public int Attempts;
        public ISimLink Open(SimReadList variables)
        {
            Interlocked.Increment(ref Attempts);
            return Links.TryDequeue(out var link) ? link : throw new SimNotRunningException();
        }
    }

    private readonly Factory _factory = new();
    private readonly ManualClock _clock = new();
    private readonly Channel<SimSignal> _signals = Channel.CreateUnbounded<SimSignal>();
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<string> _log = new();
    private Task? _run;

    private static readonly DateTimeOffset SimStartedAt = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private void Start() => _run = new SimLinkSource(_factory, Support.Reads, _clock, new SimLinkTiming(), _log.Enqueue) { SimStarted = () => SimStartedAt }.RunAsync(_signals.Writer, _stop.Token);

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_run is not null) await _run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private static void Until(Func<bool> condition) => Assert.True(SpinWait.SpinUntil(condition, 5000));

    private async Task<SimSignal> Next() => await _signals.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

    [Fact]
    public async Task Opens_and_emits_samples()
    {
        var link = new Link();
        link.Script.Enqueue(deliver =>
        {
            deliver(new LinkOpened("SunRise"));
            foreach (var v in SimVariables.All.Where(v => v.Unit is not null)) deliver(new LinkValue(v.Field, 1));
        });
        _factory.Links.Enqueue(link);
        Start();
        var connected = Assert.IsType<SimConnected>(await Next());
        Assert.Equal(("MSFS 2024", SimStartedAt), (connected.SimName, connected.StartedAt!.Value));
        Assert.IsType<SimSampled>(await Next());
    }

    [Theory]
    [InlineData("read")]
    [InlineData("read, then a flight load")]
    [InlineData("field refused")]
    [InlineData("throws")]
    [InlineData("rows without end")]
    public async Task Whatever_the_airport_does_every_sample_comes_and_no_row_is_told(string how)
    {
        var (link, answers, sent, rounds) = (new Link(), new Queue<LinkAirport>(), 0, 50);
        link.OnAsk = ask =>
        {
            if (how == "throws") throw new EntryPointNotFoundException();
            if (how == "field refused" && ask.Ident is not null) answers.Enqueue(new LinkAirportRefused(null));
            else foreach (var one in ExampleAirport.Answer(ask, points: 5_000).SkipLast(how == "rows without end" && ask.Part == AirportPart.Points ? 1 : 0)) answers.Enqueue(one);
        };
        void Round(Action<SimLinkMessage> deliver)
        {
            if (sent > 0) _clock.Advance(TimeSpan.FromSeconds(1));
            while (answers.TryDequeue(out var one)) deliver(one);
            foreach (var v in SimVariables.All.Where(v => v.Unit is not null)) deliver(new LinkValue(v.Field, v.Field == SimField.GroundSpeed ? 0 : 1));
            if (how == "read, then a flight load" && sent == 25) deliver(new LinkFlightLoaded(false, false));
            if (++sent == rounds) deliver(new LinkQuit());
            else link.Script.Enqueue(Round);
        }
        link.Script.Enqueue(Round);
        _factory.Links.Enqueue(link);
        Start();
        List<SimSignal> heard = [];
        do heard.Add(await Next()); while (heard[^1] is not SimClosed);
        Assert.Equal(rounds, heard.Count(h => h is SimSampled));
        var maps = heard.OfType<SimAirports>().ToList();
        int[] told = how switch { "read" => [1], "read, then a flight load" => [1, 0, 1], _ => [] };
        Assert.Equal(told, maps.Select(m => m.Airports.Count));
        Assert.All(maps.SelectMany(m => m.Airports), a => Assert.Equal(5_000, a.Points.Count));
        Assert.All(heard.Zip(heard.Skip(1)).Where(h => h.First is SimFlightLoaded), h => Assert.Empty(Assert.IsType<SimAirports>(h.Second).Airports));
        Assert.InRange(_log.Count, 0, 2);
        Assert.DoesNotContain(_log, l => l.Contains("rejected") || l.Contains("broke"));
    }

    [Fact]
    public void Waits_between_attempts()
    {
        Start();
        Until(() => _clock.TimersCreated == 1);
        _clock.Advance(TimeSpan.FromSeconds(4.9));
        Thread.Sleep(50);
        Assert.Equal(1, _factory.Attempts);
        _clock.Advance(TimeSpan.FromSeconds(0.1));
        Until(() => _clock.TimersCreated == 2);
        Assert.Equal(2, _factory.Attempts);
        Assert.All(_clock.Delays, d => Assert.Equal(TimeSpan.FromSeconds(5), d));
        Assert.Single(_log);
    }

    [Theory]
    [InlineData("quit")]
    [InlineData("lost")]
    [InlineData("unexpected")]
    public async Task A_broken_link_gives_one_closed(string how)
    {
        var link = new Link();
        link.Script.Enqueue(deliver =>
        {
            if (how == "quit") deliver(new LinkQuit());
            else if (how == "lost") throw new SimLinkLostException();
            else throw new InvalidOperationException("boom");
        });
        _factory.Links.Enqueue(link);
        Start();
        Assert.IsType<SimClosed>(await Next());
        Until(() => _clock.TimersCreated == 1);
        Assert.True(link.Disposed);
        Assert.False(_signals.Reader.TryRead(out _));
        Assert.False(_run!.IsCompleted);
    }

    /// <summary>Waits until the worker holds a sample, asked of the worker itself rather than waited for.</summary>
    private static async Task SampleIn(SessionWorker worker)
    {
        var until = DateTime.UtcNow + Support.Hung;
        while (await worker.Command((s, now) => s.Snapshot(now).Sim.LastSampleAt) is null)
        {
            Assert.True(DateTime.UtcNow < until, "no sample arrived");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task Stopping_the_program_is_not_the_sim_closing()
    {
        using var folder = new TempFolder();
        var link = new Link();
        link.Script.Enqueue(deliver => deliver(new LinkOpened("SunRise")));
        for (var i = 0; i < 3; i++)
        {
            var round = i;
            link.Script.Enqueue(deliver =>
            {
                foreach (var v in SimVariables.All.Where(v => v.Unit is not null))
                    deliver(new LinkValue(v.Field, v.Field switch { SimField.OnGround or SimField.Engine1 => 1, SimField.GroundSpeed => 10, _ => 1 + round * 1e-6 }));
            });
        }
        _factory.Links.Enqueue(link);
        using (var store = FlightStore.Open(folder.Db))
        {
            var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
            var worker = new SessionWorker(session, new SimLinkSource(_factory, Support.Reads, TimeProvider.System, new SimLinkTiming()), new SnapshotHub());
            worker.Start();
            Until(() => link.Script.IsEmpty);
            await SampleIn(worker);
            await worker.DisposeAsync();
        }

        using var reopened = FlightStore.Open(folder.Db);
        var flight = reopened.LoadUnfinished()!;
        Assert.Equal((FlightStatus.Open, null, 0), (flight.Status, flight.InterruptionCause, flight.State.Segment));
    }

    [Fact]
    public async Task A_flight_cancelled_before_the_program_stops_is_not_there_afterwards()
    {
        using var folder = new TempFolder();
        var link = new Link();
        link.Script.Enqueue(deliver => deliver(new LinkOpened("SunRise")));
        link.Script.Enqueue(deliver =>
        {
            foreach (var v in SimVariables.All.Where(v => v.Unit is not null))
                deliver(new LinkValue(v.Field, v.Field switch { SimField.GroundSpeed or SimField.Engine1 or SimField.Engine2 or SimField.Engine3 or SimField.Engine4 => 0, _ => 1 }));
        });
        _factory.Links.Enqueue(link);
        using (var store = FlightStore.Open(folder.Db))
        {
            var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
            var worker = new SessionWorker(session, new SimLinkSource(_factory, Support.Reads, TimeProvider.System, new SimLinkTiming()), new SnapshotHub());
            worker.Start();
            Until(() => link.Script.IsEmpty);
            await SampleIn(worker);
            var (result, started) = await worker.StartFlightAsync(new StartRequest("justFly", "XEXA", "XEXB"));
            Assert.Equal(CommandResult.Ok, result);
            await SampleIn(worker);
            Assert.Equal(CommandResult.Ok, (await worker.CancelAsync(started.Flight!.Id)).Result);
            await worker.DisposeAsync();
        }

        using var reopened = FlightStore.Open(folder.Db);
        Assert.Null(reopened.LoadUnfinished());
        Assert.Empty(reopened.LoadRecent(10));
    }

    [Fact]
    public async Task Values_from_before_a_silence_are_not_sent_as_new()
    {
        var link = new Link();
        link.Script.Enqueue(deliver =>
        {
            var numbers = SimVariables.All.Where(v => v.Unit is not null).Select(v => v.Field).ToList();
            foreach (var field in numbers.Take(numbers.Count / 2)) deliver(new LinkValue(field, 1));
            _clock.Advance(TimeSpan.FromSeconds(60));
            foreach (var field in numbers) deliver(new LinkValue(field, 2));
        });
        _factory.Links.Enqueue(link);
        Start();
        var sample = Assert.IsType<SimSampled>(await Next()).Sample;
        Assert.Equal((2d, 2d), (sample.Latitude, sample.Longitude));
        Thread.Sleep(50);
        Assert.False(_signals.Reader.TryRead(out _));
    }

    [Fact]
    public async Task A_link_that_fails_the_check_gives_one_closed()
    {
        var link = new Link { Dead = true };
        _factory.Links.Enqueue(link);
        Start();
        Until(() => _factory.Attempts == 1);
        Thread.Sleep(50);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.IsType<SimClosed>(await Next());
        Until(() => _clock.TimersCreated == 1);
        Assert.True(link.Disposed);
        Assert.False(_signals.Reader.TryRead(out _));
        Assert.False(_run!.IsCompleted);
        Assert.Equal(TimeSpan.FromSeconds(5), Assert.Single(_clock.Delays));
        _clock.Advance(TimeSpan.FromSeconds(5));
        Until(() => _factory.Attempts == 2);
    }

    [Fact]
    public void Checks_the_link_only_during_silence()
    {
        var link = new Link();
        _factory.Links.Enqueue(link);
        Start();
        Until(() => _factory.Attempts == 1);
        Thread.Sleep(50);
        Assert.Equal(0, link.Checks);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Until(() => link.Checks == 1);
        Thread.Sleep(50);
        Assert.Equal(1, link.Checks);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Until(() => link.Checks == 2);
    }

    [Fact]
    public async Task A_flight_load_in_the_link_clears_the_old_aircrafts_strings()
    {
        var link = new Link();
        void Round(Action<SimLinkMessage> deliver)
        {
            foreach (var v in SimVariables.All.Where(v => v.Unit is not null)) deliver(new LinkValue(v.Field, 1));
        }
        link.Script.Enqueue(deliver =>
        {
            deliver(new LinkText(SimField.Title, "Example Twinjet"));
            deliver(new LinkText(SimField.AtcId, "X-EXMP"));
            Round(deliver);
            deliver(new LinkFlightLoaded(false, Initial: false));
            Round(deliver);
            deliver(new LinkText(SimField.AtcId, "X-NEXT"));
            Round(deliver);
        });
        _factory.Links.Enqueue(link);
        Start();
        var first = Assert.IsType<SimSampled>(await Next()).Sample;
        Assert.IsType<SimFlightLoaded>(await Next());
        var second = Assert.IsType<SimSampled>(await Next()).Sample;
        var third = Assert.IsType<SimSampled>(await Next()).Sample;
        Assert.Equal(("X-EXMP", "Example Twinjet"), (first.AtcId, first.AircraftTitle));
        Assert.Equal((null, "Example Twinjet"), (second.AtcId, second.AircraftTitle));
        Assert.Equal("X-NEXT", third.AtcId);
    }

    [Fact]
    public void A_tools_variables_do_not_hold_a_round_and_go_with_the_sample()
    {
        var assembler = new SampleAssembler(Support.Declared);
        assembler.SetDeclared("gsx.boarding", 5, Support.T0);
        SimSample? done = null;
        foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false }))
            done = assembler.Set(v.Field, 0, Support.T0);
        Assert.Equal(((int?)5, (int?)null), (done!.Whole("gsx.boarding"), done.Whole("gsx.refuel")));
    }

}
