using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Mach, the autopilot and the flap lever in the snapshot's values (1.0.12 V1).</summary>
public sealed class CoreValuesTests : IDisposable
{
    private readonly Rig _rig = new();
    public void Dispose() => _rig.Dispose();

    private const string A320 = "ATCCOM.AC_MODEL_A320.0.text";

    private ValueView V(string key) => _rig.Now.Values[key];
    private static (object? Value, ValueState State, string? Reason) Of(ValueView v) => (v.Value, v.State, v.Reason);

    private Rig Run(int seconds, Func<SimSample, SimSample> with) => _rig.Run(seconds, _ => with(Ground()));
    private Rig Autopilot(bool? master) => Run(2, s => s with { AutopilotMaster = master });

    [Fact]
    public void Only_zeros_from_the_autopilot_are_not_told()
    {
        // Risk 2: the Fenix reads 0 all flight on autopilot; a 0 alone is no "off".
        _rig.Connect();
        Autopilot(false);
        Assert.Equal((null, ValueState.Unavailable, "notDriven"), Of(V("autopilot")));
        Autopilot(true);
        Assert.Equal((true, ValueState.Ok, null), Of(V("autopilot")));
        Autopilot(false);
        Assert.Equal((false, ValueState.Ok, null), Of(V("autopilot")));
        Autopilot(null);
        Assert.Equal((null, ValueState.Unavailable, "notReported"), Of(V("autopilot")));
        Autopilot(false);
        Assert.Equal(false, V("autopilot").Value);
    }

    [Theory]
    [InlineData("load")]
    [InlineData("close")]
    public void A_new_flight_forgets_the_1(string how)
    {
        _rig.Connect();
        Autopilot(true);
        Autopilot(false);
        Assert.Equal(false, V("autopilot").Value);
        if (how == "load") _rig.Load();
        else _rig.Close().Connect();
        Autopilot(false);
        Assert.Equal((null, ValueState.Unavailable, "notDriven"), Of(V("autopilot")));
    }

    [Fact]
    public void Without_the_sim_every_new_value_says_so()
    {
        foreach (var key in new[] { "mach", "flaps", "flapPositions", "flapName", "autopilot" })
            Assert.Equal((null, ValueState.Unavailable, "simOff"), Of(V(key)));
    }

    [Fact]
    public void Mach_and_the_flap_lever_are_passed_on_with_the_lever_named_by_type()
    {
        _rig.Connect();
        Run(2, s => s with { Mach = 0.78, FlapsIndex = 2, FlapPositions = 5, AtcModel = A320 });
        Assert.Equal((0.78, 2, 5, "1+F"), (V("mach").Value, V("flaps").Value, V("flapPositions").Value, V("flapName").Value));
        Run(2, s => s with { FlapsIndex = 5, AtcModel = A320 });
        Assert.Equal(("FULL", ValueState.Ok), (V("flapName").Value, V("flapName").State));
        // A type without a row: the index, but no name.
        Run(2, s => s with { FlapsIndex = 1, AtcModel = "ATCCOM.AC_MODEL_XTWN.0.text" });
        Assert.Equal((1, null, "noNames"), (V("flaps").Value, V("flapName").Value, V("flapName").Reason));
        Run(2, s => s with { AtcModel = A320 });
        Assert.Equal((null, "notReported"), (V("flapName").Value, V("flapName").Reason));
    }

    [Fact]
    public void A_value_out_of_range_never_reaches_the_page()
    {
        // Risk 3: a sample that did not come through the assembler (a replay) is checked again.
        _rig.Connect();
        Run(2, s => s with { Mach = 9, FlapsIndex = 99, FlapPositions = 99, AtcModel = A320 });
        foreach (var key in new[] { "mach", "flaps", "flapPositions", "flapName" })
            Assert.Equal((null, ValueState.Unavailable, "notReported"), Of(V(key)));
        Run(2, s => s with { Mach = double.NaN, FlapsIndex = -1 });
        Assert.Equal((null, null), (V("mach").Value, V("flaps").Value));
    }

    [Fact]
    public void The_example_flight_holds_the_new_values_and_every_old_one()
    {
        DateTimeOffset at = default;
        void ReplayTo(double seconds)
        {
            foreach (var signal in Example().Signals())
            {
                if (signal.At <= at) continue;
                if (signal.At > At(seconds)) break;
                _rig.Session.Handle(signal);
                if (signal is SimSampled) _rig.Session.Tick(signal.At);
                at = signal.At;
            }
        }

        ReplayTo(1300);
        var cruise = _rig.Session.Snapshot(at).Values;
        Assert.Equal((0.74, 5, true), (cruise["mach"].Value, cruise["flapPositions"].Value, cruise["autopilot"].Value));
        // The example stands for an aircraft whose lever was never recorded (its debrief has no flap values): not read.
        Assert.Equal((null, "notReported"), (cruise["flaps"].Value, cruise["flaps"].Reason));
        Assert.Equal((null, "notReported"), (cruise["flapName"].Value, cruise["flapName"].Reason));
        // Risk 1: the old values are all still there.
        foreach (var key in new[] { "aircraft", "pressureAltitude", "altitude", "heightAboveGround", "indicatedSpeed", "groundSpeed",
                     "verticalSpeed", "heading", "windFrom", "windSpeed", "temperature", "fuel", "enginesRunning" })
            Assert.Equal((ValueState.Ok, null), (cruise[key].State, cruise[key].Reason));
        Assert.Equal((25000d, 90d, -34d, true), (cruise["altitude"].Value, cruise["heading"].Value, cruise["temperature"].Value, cruise["enginesRunning"].Value));

        // Disconnected for the landing: the 1 from the cruise makes this 0 an "off".
        ReplayTo(2700);
        var landed = _rig.Session.Snapshot(at).Values;
        Assert.Equal((false, null), (landed["autopilot"].Value, landed["autopilot"].Reason));

        // V1.5: Mach and the autopilot are not stored with the track.
        var columns = _rig.Query("SELECT name FROM pragma_table_info('track_samples')").Select(r => (string)r[0]!).ToList();
        Assert.Contains("flaps_index", columns);
        Assert.DoesNotContain(columns, c => c.Contains("mach") || c.Contains("autopilot") || c.Contains("position"));
    }
}
