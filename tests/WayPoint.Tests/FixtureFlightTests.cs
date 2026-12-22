using WayPoint.Core.Replay;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class FixtureFlightTests
{
    private const string Header = """{"type":"header","version":1,"name":"t","startUtc":"2026-01-10T10:00:00Z","sim":"Example sim"}""";

    private static FixtureFlight Parse(params string[] lines) =>
        FixtureFlight.Parse(new StringReader(string.Join('\n', [Header, .. lines])), Declared);

    private static readonly string[] Start =
    [
        """{"t":0,"type":"connected"}""",
        """{"t":0,"type":"flightLoaded"}""",
        """{"t":0,"type":"running","value":true}""",
    ];

    [Fact]
    public void Parses_the_example_flight()
    {
        var flight = Example();
        Assert.Equal("Example flight", flight.Name);
        var samples = flight.Signals().OfType<SimSampled>().ToList();
        Assert.InRange(samples.Count, 2600, 3000);
        Assert.Equal("Example Twinjet", samples[0].Sample.AircraftTitle);
        Assert.Equal(At(5), samples[0].At);
    }

    [Fact]
    public void The_parking_brake_is_true_or_not_told()
    {
        var set = Parse([.. Start,
            """{"t":0,"type":"state","parkingBrake":true}""",
            """{"t":1,"type":"state","parkingBrake":false}""",
            """{"t":2,"type":"state","parkingBrake":null}""",
            """{"t":3,"type":"state","parkingBrake":true}"""]).Signals().OfType<SimSampled>().Select(s => s.Sample.ParkingBrakeSet).ToList();
        Assert.Equal([true, null, null, true], set);
    }

    [Fact]
    public void The_example_flight_sets_the_brake_at_both_stands()
    {
        var samples = Example().Signals().OfType<SimSampled>().ToList();
        Assert.Equal(true, samples[0].Sample.ParkingBrakeSet);
        Assert.Null(samples.First(s => s.At >= At(200)).Sample.ParkingBrakeSet);
        Assert.Equal(true, samples[^1].Sample.ParkingBrakeSet);
    }

    [Fact]
    public void The_atc_strings_parse_and_step()
    {
        var samples = Parse([.. Start,
            """{"t":0,"type":"state","atcModel":"ATCCOM.AC_MODEL_XTWN.0.text","atcType":"EXAMPLE","atcId":"","atcAirline":"XMP","atcFlightNumber":"123"}""",
            """{"t":2,"type":"state","atcId":"X-EXMP"}"""]).Signals().OfType<SimSampled>().Select(s => s.Sample).ToList();

        Assert.Equal(["", "", "X-EXMP"], samples.Select(s => s.AtcId));
        Assert.All(samples, s => Assert.Equal(("ATCCOM.AC_MODEL_XTWN.0.text", "EXAMPLE", "XMP", "123"), (s.AtcModel, s.AtcType, s.AtcAirline, s.AtcFlightNumber)));
    }

    [Fact]
    public void The_example_flight_carries_the_invented_aircraft_strings()
    {
        var s = Example().Signals().OfType<SimSampled>().First().Sample;
        Assert.Equal(("ATCCOM.AC_MODEL_XTWN.0.text", "EXAMPLE", "X-EXMP", "XMP", "123"), (s.AtcModel, s.AtcType, s.AtcId, s.AtcAirline, s.AtcFlightNumber));
    }

    [Fact]
    public void The_cant_tell_flight_has_an_empty_id_and_a_radio_name()
    {
        var s = ExampleCantTell().Signals().OfType<SimSampled>().First().Sample;
        Assert.Equal(("", "Example Airways", "123", "Example Twinjet"), (s.AtcId, s.AtcAirline, s.AtcFlightNumber, s.AircraftTitle));
    }

    [Fact]
    public void The_scoring_values_parse_the_needles_interpolate_and_the_rest_step()
    {
        var samples = Parse([.. Start,
            """{"t":0,"type":"state","peakG":1.2,"flapsIndex":1,"gearDown":false,"simRate":1,"slew":false,"localiser":0,"glideSlope":20,"hasGlideSlope":true}""",
            """{"t":2,"type":"state","peakG":1.4,"flapsIndex":3,"gearDown":true,"simRate":2,"slew":true,"localiser":10,"glideSlope":0,"hasGlideSlope":false}"""])
            .Signals().OfType<SimSampled>().Select(s => s.Sample).ToList();

        var middle = samples[1];
        Assert.Equal((1.2, 1, false, 1d, false, true), (middle.PeakG, middle.FlapsIndex, middle.GearDown, middle.SimRate, middle.Slew, middle.HasGlideSlope));
        Assert.Equal((5d, 10d), (middle.LocaliserNeedle, middle.GlideSlopeNeedle));
        Assert.Equal((3, true, true), (samples[2].FlapsIndex, samples[2].GearDown, samples[2].Slew));
    }

    [Fact]
    public void An_unknown_field_is_still_refused() =>
        Assert.Throws<FixtureFormatException>(() => Parse([.. Start, """{"t":0,"type":"state","flaps":1}"""]));

    [Fact]
    public void Loading_fields_parse_and_step()
    {
        var samples = Parse([.. Start,
            """{"t":0,"type":"state","gsxRefuel":4,"gsxBoarding":4,"gsxBoarded":0,"any2gsxPort":10001}""",
            """{"t":2,"type":"state","gsxBoarded":100}"""]).Signals().OfType<SimSampled>().Select(s => s.Sample).ToList();

        Assert.Equal([0, 0, 100], samples.Select(s => s.Whole("gsx.boarded")!.Value));
        Assert.All(samples, s => Assert.Equal((4, 4, 10001), (s.Whole("gsx.refuel")!.Value, s.Whole("gsx.boarding")!.Value, s.Whole("any2gsx.port")!.Value)));
    }

    [Fact]
    public void Interpolates_numbers_and_steps_the_rest()
    {
        var samples = Parse([.. Start,
            """{"t":0,"type":"state","altitudeFt":100,"onGround":true,"engines":[false,false]}""",
            """{"t":4,"type":"state","altitudeFt":500,"onGround":false}""",
            """{"t":6,"type":"state","altitudeFt":null}"""]).Signals().OfType<SimSampled>().Select(s => s.Sample).ToList();

        Assert.Equal([100, 200, 300, 400, 500, 500, null], samples.Select(s => s.AltitudeFt));
        Assert.Equal([true, true, true, true, false, false, false], samples.Select(s => s.OnGround!.Value));
        Assert.Equal([false, false, null, null], samples[3].EnginesRunning);
        Assert.Null(samples[0].FuelKg);
    }

    [Fact]
    public void Touchdown_numbers_are_stepped()
    {
        var samples = Parse([.. Start,
            """{"t":0,"type":"state","touchdownVelocityFps":4,"touchdownPitchDeg":-2,"touchdownBankDeg":-1}""",
            """{"t":2,"type":"state","touchdownVelocityFps":2,"touchdownPitchDeg":-3,"touchdownBankDeg":1}"""]).Signals().OfType<SimSampled>().Select(s => s.Sample).ToList();

        Assert.Equal([4d, 4, 2], samples.Select(s => s.TouchdownVelocityFps!.Value));
        Assert.Equal([-2d, -2, -3], samples.Select(s => s.TouchdownPitchDeg!.Value));
        Assert.Equal([-1d, -1, 1], samples.Select(s => s.TouchdownBankDeg!.Value));
    }

    [Fact]
    public void Pause_repeats_the_sample_and_stops_flight_time()
    {
        var signals = Parse([.. Start,
            """{"t":0,"type":"state","altitudeFt":0}""",
            """{"t":2,"type":"pause","flags":8,"seconds":3}""",
            """{"t":4,"type":"state","altitudeFt":400}"""]).Signals().ToList();

        var samples = signals.OfType<SimSampled>().ToList();
        Assert.Equal([0, 100, 200, 200, 200, 200, 300, 400], samples.Select(s => s.Sample.AltitudeFt!.Value));
        Assert.Equal(Enumerable.Range(0, 8).Select(i => At(i)), samples.Select(s => s.At));
        Assert.Equal([8u, 0u], signals.OfType<SimPaused>().Select(p => p.Flags));
    }

    [Fact]
    public void Silence_emits_nothing()
    {
        var samples = Parse([.. Start,
            """{"t":0,"type":"state","altitudeFt":0}""",
            """{"t":2,"type":"silence","seconds":3}""",
            """{"t":6,"type":"state","altitudeFt":600}"""]).Signals().OfType<SimSampled>();

        Assert.Equal([At(0), At(1), At(5), At(6)], samples.Select(s => s.At));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_last_sample_repeats_every_second_after_the_last_line(bool closes)
    {
        var fixture = Parse([.. Start, """{"t":0,"type":"state","altitudeFt":100}""",
            .. closes ? ["""{"t":1,"type":"closed"}"""] : Array.Empty<string>()]);
        var signals = System.Threading.Channels.Channel.CreateUnbounded<SimSignal>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var run = new ReplaySimSource(fixture, 1000, TimeSpan.Zero).RunAsync(signals.Writer, stop.Token);
        async Task<SimSignal> Next() => await signals.Reader.ReadAsync(stop.Token);

        SimSignal signal;
        do signal = await Next();
        while (signal is not SimSampled);
        var first = (SimSampled)signal;
        if (closes)
        {
            while (await Next() is not SimClosed) { }
            await Task.Delay(100);
            Assert.False(signals.Reader.TryRead(out _));
        }
        else
        {
            var one = Assert.IsType<SimSampled>(await Next());
            var two = Assert.IsType<SimSampled>(await Next());
            Assert.Equal((first.At.AddSeconds(1), first.At.AddSeconds(2)), (one.At, two.At));
            Assert.Equal((first.Sample, first.Sample), (one.Sample, two.Sample));
        }
        await stop.CancelAsync();
        await run;
    }

    [Theory]
    [InlineData("""{"t":1,"type":"warp"}""")]
    [InlineData("""{"t":1,"type":"state","altitude":3}""")]
    [InlineData("""{"t":1,"type":"connected","extra":1}""")]
    [InlineData("not json")]
    public void A_bad_line_reports_its_number(string line)
    {
        var error = Assert.Throws<FixtureFormatException>(() => Parse("""{"t":0,"type":"connected"}""", line));
        Assert.Equal(3, error.Line);
    }

    [Fact]
    public void From_replays_the_earlier_state_first()
    {
        var signals = Parse([.. Start,
            """{"t":0,"type":"state","altitudeFt":0}""",
            """{"t":10,"type":"state","altitudeFt":1000}"""]).Signals(TimeSpan.FromSeconds(4)).ToList();

        Assert.Equal(
            [typeof(SimConnected), typeof(SimFlightLoaded), typeof(SimRunning), typeof(SimSampled)],
            signals.Take(4).Select(s => s.GetType()));
        Assert.True(((SimFlightLoaded)signals[1]).Initial);
        Assert.All(signals.Take(4), s => Assert.Equal(At(4), s.At));
        Assert.Equal(400, ((SimSampled)signals[3]).Sample.AltitudeFt);
    }
}
