using System.Globalization;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>The landing told once while the aircraft taxis in.</summary>
public sealed class LandingAlertTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static FlightAlert? Landing(Snapshot now) => now.Flight?.Alerts?.SingleOrDefault(a => a.Kind == ToastKind.Landing);

    private sealed record Told(string Id, FlightAlert? Alert, Snapshot? First, List<Toast> Windows, DateTimeOffset? FiguresAt, DateTimeOffset? TaxiInAt, DateTimeOffset? SlowAt);

    /// <summary>The recorded example flown to its end, with a look for notifications after each sample.</summary>
    private static Told Fly(Rig rig, Func<SimSample, SimSample> change, NotificationSettings? on = null, FlightAlert? other = null)
    {
        var rules = new ToastRules();
        var windows = new List<Toast>();
        FlightAlert? alert = null;
        Snapshot? first = null;
        DateTimeOffset? figures = null, taxiIn = null, slow = null;
        foreach (var signal in Flown.Fixture("example-flight-approach.jsonl").Signals())
        {
            rig.Session.Handle(signal is SimSampled s ? s with { Sample = change(s.Sample) } : signal);
            var now = rig.Session.Snapshot(signal.At);
            windows.AddRange(rules.Look(now, on ?? new(), inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast).Where(t => t.Kind == ToastKind.Landing));
            if (now.Flight?.Figures.Touchdown is not null) figures ??= signal.At;
            if (now.Stage.Id == S.TaxiIn)
            {
                if (taxiIn is null && other is not null) rig.Session.Alerts.Raise(other);
                taxiIn ??= signal.At;
                if (signal is SimSampled { Sample.GroundSpeedKt: < 40 }) slow ??= signal.At;
            }
            if (Landing(now) is { } told)
            {
                first ??= now;
                Assert.Equal(alert ??= told, told);
            }
            if (now.Flight is { Status: FlightStatus.Completed } done) return new(done.Id, alert, first, windows, figures, taxiIn, slow);
        }
        throw new InvalidOperationException("The example did not end.");
    }

    private static Func<SimSample, SimSample> Peak(double? g) => s => s with { PeakG = g };
    private static SimSample Unread(SimSample s) => s with { TouchdownVelocityFps = null, TouchdownPitchDeg = null, TouchdownBankDeg = null };

    [Fact]
    public void A_recorded_landing_is_told_once_in_taxi_in_with_the_g_of_the_debrief()
    {
        using var rig = new Rig(_folder, quick: true);
        var told = Fly(rig, Peak(1.34), other: new("other", ToastKind.AtcOnline, "Title", "Body", At(0)));
        Assert.Equal(("Your landing", "Landing rate 150 ft/min, 1.3 G."), (told.Alert!.Title, told.Alert.Body));
        var (_, debrief) = rig.Session.Debrief(told.Id, At(3000));
        var g = debrief!.Figures.Touchdown!.G!.Value;
        Assert.Equal(1.34, g);
        Assert.Contains($", {g.ToString("0.0", CultureInfo.InvariantCulture)} G.", told.Alert.Body);
        // The figures are there with the first sample of taxi in, long before the landing is told.
        Assert.Equal(told.TaxiInAt, told.FiguresAt);
        Assert.Equal(told.SlowAt!.Value.AddSeconds(5), told.Alert.At);
        // One that is not loud, raised as the taxi in began, is still held back there, and told on the stand.
        Assert.Equal((S.TaxiIn, true), (told.First!.Stage.Id, told.First.Flight!.Quiet));
        Assert.Equal([ToastKind.Landing], told.First.Flight.Alerts!.Select(a => a.Kind));
        Assert.Equal([ToastKind.AtcOnline, ToastKind.Landing], rig.Session.Snapshot(At(3000)).Flight!.Alerts!.Select(a => a.Kind));
        var windows = Assert.Single(told.Windows);
        Assert.Equal((told.Alert.Title, told.Alert.Body), (windows.Title, windows.Body));
    }

    [Fact]
    public void Switched_off_it_is_not_told()
    {
        using var rig = new Rig(_folder, quick: true);
        var told = Fly(rig, Peak(1.34), new() { Landing = false });
        Assert.NotNull(told.Alert);
        Assert.Empty(told.Windows);
    }

    /// <summary>N5-R1. A peak that can be no reading, or of a landing that can't be judged, is no G either.</summary>
    [Theory]
    [InlineData(null, 1d)]
    [InlineData(15d, 1d)]
    [InlineData(1.3, 4d)]
    public void Risk_1_without_a_g_it_says_so(double? peak, double simRate)
    {
        using var rig = new Rig(_folder, quick: true);
        Assert.Equal("Landing rate 150 ft/min. wayPoint can't tell the G.", Fly(rig, s => s with { PeakG = peak, SimRate = simRate }).Alert!.Body);
    }

    [Fact]
    public void Risk_1_without_a_rate_it_says_so_and_without_both_nothing_is_told()
    {
        using (var rig = new Rig(quick: true)) Assert.Equal("1.3 G. wayPoint can't tell the landing rate.", Fly(rig, s => Unread(s) with { PeakG = 1.3 }).Alert!.Body);
        using (var rig = new Rig(quick: true)) Assert.Null(Fly(rig, s => Unread(s) with { PeakG = null }).Alert);
    }

    [Theory]
    [InlineData(182.4, 1.2, "Landing rate 182 ft/min, 1.2 G.")]
    [InlineData(1204d, 1.96, "Landing rate 1,204 ft/min, 2.0 G.")]
    [InlineData(182d, 1.15, "Landing rate 182 ft/min, 1.2 G.")]
    [InlineData(182d, null, "Landing rate 182 ft/min. wayPoint can't tell the G.")]
    [InlineData(null, 1.2, "1.2 G. wayPoint can't tell the landing rate.")]
    [InlineData(null, null, null)]
    public void Risk_1_a_value_that_is_missing_is_never_a_number(double? rate, double? g, string? words)
    {
        // The peak as it was read is never the G.
        var told = FlightSession.LandingWords(new(At(0), rate, null, null, null, null, null) { G = g, PeakG = 3.3 });
        Assert.Equal(words, told);
        Assert.True(words is null || words.Length <= ToastRules.BodyLength);
    }

    private static SimSample Down(double speed, int t, double rateFps = 2.5) => Ground(speed, true, lon: -25 + t * 0.001) with
    {
        TouchdownVelocityFps = rateFps, TouchdownPitchDeg = -3, TouchdownBankDeg = 1, PeakG = 1.3,
    };

    private static SimSample Up(double feet, int t, double rateFps = 1) => Air(feet, t, feet - 500) with
    {
        TouchdownVelocityFps = rateFps, TouchdownPitchDeg = 0, TouchdownBankDeg = 0, PeakG = 1,
    };

    private static string? BodyOf(Rig rig) => Landing(rig.Now)?.Body;

    /// <summary>Taxi out, a circuit up to 5,000 ft, and down to just before the contact.</summary>
    private static Rig Circuit(Rig rig)
    {
        rig.Connect().Parked().Taxi();
        return Again(rig, 1);
    }

    private static Rig Again(Rig rig, double heldFps)
    {
        var start = rig.T;
        rig.Run(130, t => Up(500 + (t - start) * 35, t, heldFps));
        var top = rig.T;
        rig.Run(250, t => Up(5050 - (t - top) * 18, t, heldFps));
        Assert.Equal(S.Approach, rig.Now.Stage.Id);
        return rig;
    }

    [Fact]
    public void A_touch_and_go_tells_nothing_and_the_landing_after_it_is_told_with_its_own_figures()
    {
        using var rig = Circuit(new Rig(_folder, quick: true));
        rig.Run(8, t => Down(120, t));
        Assert.Equal(S.TaxiIn, rig.Now.Stage.Id);
        Again(rig, 2.5);
        Assert.Null(Landing(rig.Now));
        rig.Run(10, t => Down(120, t, 4)).Run(10, t => Down(20, t, 4));
        Assert.Equal("Landing rate 240 ft/min, 1.3 G.", BodyOf(rig));
    }

    /// <summary>N5-R2.</summary>
    [Fact]
    public void Risk_2_it_is_never_raised_on_approach_or_before_5_seconds_under_40_kt()
    {
        using var rig = Circuit(new Rig(_folder, quick: true));
        // Slow in the air is no taxi.
        rig.Run(10, t => Up(560, t) with { GroundSpeedKt = 30 });
        Assert.Equal(S.Approach, rig.Now.Stage.Id);
        Assert.Null(Landing(rig.Now));
        rig.Run(20, t => Down(41, t)).Run(20, t => Down(40, t));
        Assert.Equal(S.TaxiIn, rig.Now.Stage.Id);
        Assert.Null(Landing(rig.Now));
        // A speed that rises, that can't be read, a pause and a silence all start the 5 s anew.
        rig.Run(5, t => Down(39, t)).Run(1, t => Down(41, t));
        rig.Run(5, t => Down(39, t)).Run(1, t => Down(39, t) with { GroundSpeedKt = null });
        rig.Run(5, t => Down(39, t)).Pause(1).Run(10, t => Down(39, t)).Pause(0);
        rig.Run(5, t => Down(39, t)).T += 60;
        rig.Run(5, t => Down(39, t));
        Assert.Null(Landing(rig.Now));
        rig.Run(1, t => Down(39, t));
        Assert.Equal("Landing rate 150 ft/min, 1.3 G.", BodyOf(rig));
        var told = Landing(rig.Now);
        rig.Run(5, t => Down(60, t)).Run(20, t => Down(10, t));
        Assert.Equal(told, Landing(rig.Now));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_restart_in_taxi_in_tells_no_old_landing(bool toldBefore)
    {
        int t;
        string id;
        using (var before = Circuit(new Rig(_folder)))
        {
            before.Run(10, i => Down(120, i));
            if (toldBefore) before.Run(8, i => Down(20, i));
            Assert.Equal((S.TaxiIn, toldBefore), (before.Now.Stage.Id, Landing(before.Now) is not null));
            (t, id) = (before.T, before.Id);
            before.Session.Shutdown(At(t));
        }
        using var after = new Rig(_folder) { T = t + 5 };
        after.Connect().Run(10, i => Down(20, i));
        Assert.Equal(CommandResult.Ok, after.Session.Resume(id, At(after.T)));
        // A slip of the sim is no other landing either.
        after.Run(10, i => Down(20, i)).Run(1, i => Down(20, i) with { OnGround = false }).Run(20, i => Down(20, i));
        Assert.Equal((id, FlightStatus.Open, S.TaxiIn), (after.Id, after.Now.Flight!.Status, after.Now.Stage.Id));
        Assert.NotNull(after.Now.Flight!.Figures.Touchdown);
        Assert.Null(Landing(after.Now));
    }
}
