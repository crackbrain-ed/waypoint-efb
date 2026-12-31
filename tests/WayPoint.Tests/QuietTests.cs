using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Silent while the pilot is busy, through a flown session: what waits, what does not, and that it ends.</summary>
public sealed class QuietTests : IDisposable
{
    private static readonly ToastKind[] Waits = [ToastKind.AtcAhead, ToastKind.AtcOnline, ToastKind.OffNetwork, ToastKind.ArrivalChanged, ToastKind.StandReady];
    private static readonly ToastKind[] Passes = [ToastKind.AtcMessage, ToastKind.TopOfDescent, ToastKind.WrongAltimeter, ToastKind.Away];

    private readonly Rig _rig = new(quick: true);
    private double _feet = 500;
    public QuietTests() => _rig.Connect().Parked().Taxi();
    public void Dispose() => _rig.Dispose();

    private bool Quiet => _rig.Now.Flight!.Quiet;

    private static SimSample Flies(double feet, int t) => Air(feet, t, feet - 500) with { TouchdownVelocityFps = 0, TouchdownPitchDeg = 0, TouchdownBankDeg = 0 };
    private void To(double feet, double each = 40)
    {
        while (_feet != feet)
        {
            _feet = feet > _feet ? Math.Min(feet, _feet + each) : Math.Max(feet, _feet - each);
            _rig.Run(1, t => Flies(_feet, t));
        }
    }
    private void Rolls(int seconds, double speed) => _rig.Run(seconds, t => Ground(speed, true, lon: -25 + t * 0.001) with { TouchdownVelocityFps = 3, TouchdownPitchDeg = 0, TouchdownBankDeg = 0 });

    private void Reach(string phase)
    {
        switch (phase)
        {
            case "roll": Rolls(3, 80); return;
            case "climb": To(6_000); return;
            case "rejected":
                for (var kt = 40; kt <= 100; kt += 5) Rolls(1, kt);
                Rolls(10, 10);
                return;
        }
        To(12_500);
        To(phase is "descent" ? 9_000 : 2_000);
        if (phase == "goAround") To(12_500);
        if (phase == "rollOut") Rolls(6, 120);
    }

    [Theory]
    [InlineData("roll", S.TaxiOut)]
    [InlineData("climb", S.Climb)]
    [InlineData("rejected", S.TaxiOut)]
    [InlineData("descent", S.Descent)]
    [InlineData("approach", S.Approach)]
    [InlineData("goAround", S.Climb)]
    [InlineData("rollOut", S.TaxiIn)]
    public void Every_kind_waits_or_passes_and_afterwards_each_that_waited_is_told_once(string phase, S stage)
    {
        var (rules, told) = (new ToastRules(), new List<Toast>());
        void Look() => told.AddRange(rules.Look(_rig.Now, new(), inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast));
        Look();
        Reach(phase);
        Assert.Equal((stage, true), (_rig.Now.Stage.Id, Quiet));
        foreach (var kind in Waits)
            foreach (var (id, at) in new[] { ("old", _rig.T - 1), ("new", _rig.T) }) _rig.Session.Alerts.Raise(new($"{kind}-{id}", kind, "Title", "Body", At(at)));
        foreach (var kind in Passes) _rig.Session.Alerts.Raise(new($"{kind}", kind, "Title", "Body", At(_rig.T), Loud: true));
        Look();
        Assert.Equal(Passes.Order(), told.Select(t => t.Kind).Order());
        told.Clear();
        for (var i = 0; Quiet; i++)
        {
            Assert.True(i < 700, "it never ends");
            Assert.Empty(told);
            if (phase == "rejected") Rolls(1, 10);
            else if (phase is "roll" or "climb" or "goAround") _rig.Run(1, t => Flies(_feet = Math.Min(_feet + 40, 12_500) + (t % 2), t));
            else if (_feet > 600) To(Math.Max(600, _feet - 40));
            else Rolls(1, i < 400 && stage != S.TaxiIn && _rig.Now.Stage.Id != S.TaxiIn ? 120 : 20);
            Look();
        }
        Look();
        Assert.Equal(Waits.Select(k => $"{k}-new").Order(), told.Where(t => t.Kind != ToastKind.Landing).Select(t => t.Tag[(t.Tag.LastIndexOf(t.Kind.ToString(), StringComparison.Ordinal))..]).Order());
    }

    [Fact]
    public void Down_soon_after_a_go_around_nothing_of_the_end_is_late()
    {
        Reach("approach");
        Assert.Null(_rig.Now.Flight!.GoArounds);
        var low = _rig.T;
        To(4_000);
        Assert.Equal((S.Climb, true), (_rig.Now.Stage.Id, Quiet));
        Assert.InRange(Assert.Single(_rig.Now.Flight!.GoArounds!)!.Value, Support.At(low), Support.At(_rig.T));
        var around = _rig.T;
        To(520, 60);
        Rolls(5, 120);
        Rolls(5, 20);
        Assert.True(Quiet);
        Rolls(1, 20);
        Assert.False(Quiet);
        Assert.Contains(_rig.Now.Flight!.Alerts!, a => a.Kind == ToastKind.Landing);
        _rig.Run(8, t => Ground(lon: -25 + around * 0.001));
        Assert.Equal((FlightStatus.Completed, false), (_rig.Now.Flight!.Status, Quiet));
        Assert.True(_rig.T - around < CriticalPhase.After.TotalSeconds);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void On_the_way_down_no_ground_ends_it_and_a_climb_away_does(bool away)
    {
        Reach("descent");
        for (var i = 0; i < 20; i++)
        {
            _rig.Run(1, t => Flies(_feet -= 20, t) with { HeightAboveGroundFt = 10_500 });
            Assert.Equal((S.Descent, true), (_rig.Now.Stage.Id, Quiet));
        }
        if (!away) return;
        To(12_500);
        Assert.Equal((S.Climb, false), (_rig.Now.Stage.Id, Quiet));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void A_second_landing_after_a_touch_and_go_is_quiet_again(bool? onRunway)
    {
        Reach("rollOut");
        Rolls(10, 20);
        Assert.Equal((S.TaxiIn, false), (_rig.Now.Stage.Id, Quiet));
        int Landings() => _rig.Now.Flight!.Alerts?.Count(a => a.Kind == ToastKind.Landing) ?? 0;
        var told = Landings();
        _rig.Run(3, t => Ground(80, true, lon: -25 + t * 0.001) with { OnRunway = onRunway });
        Assert.Equal(onRunway == true, Quiet);
        To(4_000);
        To(520, 60);
        Rolls(5, 120);
        Assert.Equal((S.TaxiIn, true, told), (_rig.Now.Stage.Id, Quiet, Landings()));
    }

    [Theory]
    [InlineData("rolls out")]
    [InlineData("touch and go")]
    [InlineData("slew")]
    [InlineData("restart")]
    public void A_landing_with_no_way_down_told_is_quiet_through_its_bounces_and_not_for_good(string then)
    {
        using var folder = new TempFolder();
        using var first = new Rig(folder);
        var rig = first.Connect().Parked().Taxi();
        bool IsQuiet() => rig.Now.Flight!.Quiet;
        SimSample Down(int t, double speed) => Ground(speed, true, lon: -25 + t * 1e-5);
        void Low(int seconds) => rig.Run(seconds, t => Flies(1_200, t) with { Longitude = -25 + t * 1e-5 });
        Low(30);
        for (var i = 0; i < 20; i++)
        {
            rig.Run(1, t => i % 2 == 0 ? Down(t, 30) : Flies(505, t) with { Longitude = -25 + t * 1e-5 });
            Assert.Equal((S.Climb, true), (rig.Now.Stage.Id, IsQuiet()));
        }
        if (then == "touch and go")
        {
            rig.Run(2, t => Down(t, 60));
            Low(10);
            Assert.Equal((S.Climb, true), (rig.Now.Stage.Id, IsQuiet()));
        }
        if (then == "slew") rig.Run(310, t => Down(t, 0) with { Slew = true });
        if (then == "restart")
        {
            first.Dispose();
            rig = new Rig(folder) { T = first.T + 60 }.Connect();
        }
        if (then != "slew") rig.Run(12, t => Down(t, 10));
        Assert.False(IsQuiet());
        if (rig != first) rig.Dispose();
    }

    private static SimSample Unread(SimSample s) => s with { AltitudeFt = null, PressureAltitudeFt = null, HeightAboveGroundFt = null };

    [Theory]
    [InlineData("height")]
    [InlineData("speed")]
    [InlineData("silent")]
    [InlineData("slew")]
    public void What_can_t_be_read_keeps_it_quiet_for_five_minutes_and_no_longer(string what)
    {
        if (what is "height") Reach("climb");
        else if (what is "speed") Reach("roll");
        else Reach("approach");
        void Second()
        {
            if (what == "silent") _rig.Session.Tick(At(++_rig.T));
            else _rig.Run(1, t => what switch
            {
                "height" => Unread(Flies(_feet, t)), "slew" => Flies(_feet, t) with { Slew = true }, _ => Ground(lon: -25 + t * 0.001, engines: true) with { GroundSpeedKt = null },
            });
        }
        var from = _rig.T;
        for (; _rig.T - from < 298; Second()) if (_rig.T > from) Assert.True(Quiet, $"{_rig.T - from} s");
        for (var i = 0; i < 5; i++) Second();
        Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status);
        Assert.False(Quiet);
    }

    [Fact]
    public void An_approach_without_a_height_stays_quiet_to_its_end()
    {
        Reach("approach");
        _rig.Run(600, t => Unread(Flies(_feet, t)));
        Assert.Equal((S.Approach, true), (_rig.Now.Stage.Id, Quiet));
    }
}
