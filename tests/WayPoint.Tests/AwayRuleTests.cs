using WayPoint.Core.Network;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What "Step away" and "I'm back" decide, from what is known.</summary>
public sealed class AwayRuleTests
{
    private static readonly AwayPlan Seen = new("XEXA", "XEXB", "XEXC", "25000", "XTWN", "XAAAB XAAAC");
    private static readonly AwayPlan Other = Seen with { Route = "XAAAB XZZZZ" };
    private static readonly AwayRecord Record = new(At(0), "WPT101", "XTWN", null, null, Seen, false);
    private static readonly AtcRow Station = new("LOVV_CTR", "Wien", "134.350", null, null, false);

    private static AtcAheadView Atc(bool here = false, bool near = false, bool known = true) =>
        new("ok", null, known, here ? [Station] : [], [], near ? ["EDUU_Z_CTR"] : [], []);

    [Fact]
    public void The_pilot_may_leave_in_cruise_while_connected_and_again_after_a_return()
    {
        Assert.True(AwayRule.CanLeave(FlightStage.Cruise, true, null));
        Assert.True(AwayRule.CanLeave(FlightStage.Cruise, true, Record with { EndedAt = At(9) }));
        Assert.False(AwayRule.CanLeave(FlightStage.Cruise, true, Record));
        Assert.False(AwayRule.CanLeave(FlightStage.Cruise, false, null));
        Assert.False(AwayRule.CanLeave(FlightStage.Descent, true, null));
        Assert.False(AwayRule.CanLeave(null, true, null));
    }

    [Fact]
    public void A_controller_covers_or_not_and_what_is_not_known_is_cant_tell()
    {
        Assert.Equal(AwayCover.None, AwayRule.Cover(Atc()));
        Assert.Equal(AwayCover.Station, AwayRule.Cover(Atc(here: true, near: true)));
        Assert.Equal(AwayCover.CantTell, AwayRule.Cover(Atc(near: true)));
        Assert.Equal(AwayCover.CantTell, AwayRule.Cover(Atc(known: false)));
        Assert.Equal(AwayCover.CantTell, AwayRule.Cover(null));
    }

    [Theory]
    [InlineData(false, 59, CallsignUse.Free, false, false, AwayCover.None, AwayStep.Checking)]
    [InlineData(false, 60, CallsignUse.CantTell, false, false, AwayCover.CantTell, AwayStep.CantTellAtc)]
    [InlineData(true, 5, CallsignUse.Free, false, false, AwayCover.None, null)]
    [InlineData(true, 5, CallsignUse.Taken, false, false, AwayCover.Station, AwayStep.Taken)]
    [InlineData(true, 5, CallsignUse.Taken, true, false, AwayCover.Station, AwayStep.Coordinate)]
    [InlineData(true, 5, CallsignUse.Taken, true, false, AwayCover.None, null)]
    [InlineData(true, 5, CallsignUse.Free, false, true, AwayCover.Station, AwayStep.Observer)]
    [InlineData(true, 5, CallsignUse.Free, false, false, AwayCover.CantTell, AwayStep.CantTellAtc)]
    public void Before_the_connect(bool read, int seconds, CallsignUse use, bool anyway, bool observer, AwayCover cover, AwayStep? stop) =>
        Assert.Equal(stop, AwayRule.BeforeConnect(read, TimeSpan.FromSeconds(seconds), use, anyway, false, observer, cover));

    [Theory]
    [InlineData(AwayCover.None)]
    [InlineData(AwayCover.Station)]
    [InlineData(AwayCover.CantTell)]
    public void Another_connection_of_vPilot_always_stops_it(AwayCover cover) =>
        Assert.Equal(AwayStep.ConnectedAs, AwayRule.BeforeConnect(true, TimeSpan.Zero, CallsignUse.Free, false, true, false, cover));

    private sealed class Watched(bool restarted)
    {
        private readonly FlightAlerts _alerts = new();
        private AwayWatch? _watch;
        public void Look(double? tod, AtcAheadView? atc, FlightStage stage = FlightStage.Cruise, bool placed = true, int at = 1) =>
            (_watch ??= new(_alerts, At(0), restarted, "VATSIM")).Look(placed, tod, atc, stage, At(at));
        public string[] Titles => [.. (_alerts.View(false) ?? []).Select(a => a.Title)];
    }

    [Fact]
    public void A_change_of_level_calls_once_and_the_descent_after_it_calls_again()
    {
        var w = new Watched(false);
        void Fly(FlightStage stage, int at) => w.Look(null, null, stage, at: at);
        const string down = "Your aircraft has started down";
        Fly(FlightStage.Cruise, 0);
        Fly(FlightStage.Descent, 10);
        Fly(FlightStage.Cruise, 20);
        Fly(FlightStage.Descent, 139);
        Fly(FlightStage.Cruise, 150);
        Fly(FlightStage.Cruise, 269);
        Assert.Equal([down], w.Titles);
        Fly(FlightStage.Cruise, 270);
        Assert.Empty(w.Titles);
        Fly(FlightStage.Descent, 300);
        Assert.Equal([down], w.Titles);
    }

    private static AtcAheadView Next(double minutes) => new("ok", null, true, [], [Station with { Minutes = minutes }], [], []);

    [Fact]
    public void After_a_restart_what_is_already_so_at_the_first_fresh_look_is_not_told()
    {
        var w = new Watched(restarted: true);
        w.Look(null, null, placed: false);
        w.Look(null, AtcAheadView.Unread("VATSIM"), FlightStage.Descent, placed: false);
        w.Look(8, Atc(here: true), FlightStage.Descent);
        Assert.Empty(w.Titles);
        var later = new Watched(restarted: true);
        later.Look(null, AtcAheadView.Unread("VATSIM"), placed: false);
        later.Look(20, Atc());
        later.Look(9, Atc(here: true));
        Assert.Equal(2, later.Titles.Length);
    }

    [Fact]
    public void Who_comes_to_light_after_a_press_without_data_is_told()
    {
        var w = new Watched(restarted: false);
        w.Look(30, AtcAheadView.Unread("VATSIM"));
        w.Look(30, Atc(here: true));
        Assert.Equal(["ATC is online where you are"], w.Titles);
    }

    [Fact]
    public void An_alert_of_a_station_goes_with_the_station_and_top_of_descent_says_the_real_minutes()
    {
        var w = new Watched(restarted: false);
        w.Look(3.2, Atc());
        Assert.Equal(["Top of descent in about 3 min"], w.Titles);
        w.Look(3, Next(7));
        Assert.Contains("ATC ahead in about 7 min", w.Titles);
        // Not read is not gone.
        w.Look(3, AtcAheadView.Unread("VATSIM"));
        Assert.Equal(2, w.Titles.Length);
        w.Look(3, Atc());
        Assert.Single(w.Titles);
        w.Look(3, Atc(here: true));
        Assert.Contains("ATC is online where you are", w.Titles);
        w.Look(2, Atc());
        Assert.Single(w.Titles);
    }

    private static readonly AwayPlanFacts Online = new(true, false, null, false, false, Seen, false);

    [Fact]
    public void The_plan_still_there_is_the_end_whatever_its_spaces()
    {
        Assert.Equal(AwayStep.Back, AwayRule.AfterConnect(Online with { Attached = Seen with { Route = " xaaab  xaaac " } }));
        // It had not been read at the press: nothing to compare with.
        Assert.Equal(AwayStep.Back, AwayRule.AfterConnect(Online with { Attached = Other, Seen = null }));
    }

    [Fact]
    public void Another_plan_is_the_pilots_to_decide_and_never_filed_over_by_itself()
    {
        Assert.Equal(AwayStep.PlanChanged, AwayRule.AfterConnect(Online with { Attached = Other }));
        Assert.Equal(AwayStep.PlanChanged, AwayRule.AfterConnect(Online with { Attached = Other, Files = true }));
        Assert.Equal(AwayStep.Back, AwayRule.AfterConnect(Online with { Attached = Other, Keep = true }));
        Assert.Equal(AwayStep.Filing, AwayRule.AfterConnect(Online with { Attached = Other, Files = true, Over = Other }));
        Assert.Equal(AwayStep.PlanChanged, AwayRule.AfterConnect(Online with { Attached = Other, Files = true, Over = Other, CanFile = false }));
        // The pilot files it themselves, and may still keep the plan that is there.
        Assert.Equal(AwayStep.PlanChanged, AwayRule.AfterConnect(Online with { Attached = Other, ByHand = true, Over = Other }));
        Assert.Equal(AwayStep.Back, AwayRule.AfterConnect(Online with { Attached = Other, ByHand = true, Over = Other, Keep = true }));
        Assert.Equal(AwayStep.Back, AwayRule.AfterConnect(Online with { Attached = Seen, Files = true, Over = Other }));
    }

    [Fact]
    public void No_plan_is_filed_again_after_two_feeds_unless_a_controller_had_changed_it()
    {
        Assert.Equal(AwayStep.LookingForPlan, AwayRule.AfterConnect(Online));
        Assert.Equal(AwayStep.Filing, AwayRule.AfterConnect(Online with { MissingTwice = true }));
        Assert.Equal(AwayStep.PlanGone, AwayRule.AfterConnect(Online with { MissingTwice = true, SeenDiffered = true }));
        Assert.Equal(AwayStep.PlanWaits, AwayRule.AfterConnect(Online with { MissingTwice = true, Prefiled = true, Files = true }));
        Assert.Equal(AwayStep.PlanByHand, AwayRule.AfterConnect(Online with { MissingTwice = true, CanFile = false, Files = true }));
        Assert.Equal(AwayStep.LookingForPlan, AwayRule.AfterConnect(Online with { MissingTwice = true, ByHand = true, Files = true }));
    }

    [Fact]
    public void AfterConnect_asks_first_when_no_press_covers_the_filing()
    {
        var gone = Online with { MissingTwice = true, AskFirst = true };
        Assert.Equal(AwayStep.PlanGone, AwayRule.AfterConnect(gone));
        Assert.Equal(AwayStep.Filing, AwayRule.AfterConnect(gone with { Files = true }));
        Assert.Equal(AwayStep.PlanByHand, AwayRule.AfterConnect(gone with { CanFile = false }));
        Assert.Equal(AwayStep.PlanWaits, AwayRule.AfterConnect(gone with { Prefiled = true }));
        Assert.Equal(AwayStep.Back, AwayRule.AfterConnect(Online with { Attached = Seen, AskFirst = true }));
        Assert.Equal(AwayStep.PlanChanged, AwayRule.AfterConnect(Online with { Attached = Other, AskFirst = true }));
    }

    [Fact]
    public void What_cant_be_read_files_nothing()
    {
        Assert.Equal(AwayStep.LookingForPlan, AwayRule.AfterConnect(Online with { Known = false, MissingTwice = true }));
        Assert.Equal(AwayStep.PlanUnread, AwayRule.AfterConnect(Online with { Known = false, WaitedLong = true }));
    }

    [Fact]
    public void A_filing_waits_three_minutes_for_the_plan_and_is_not_made_twice()
    {
        var filed = Online with { MissingTwice = true, Files = true, SinceFiled = TimeSpan.FromSeconds(179) };
        Assert.Equal(AwayStep.Filing, AwayRule.AfterConnect(filed));
        Assert.Equal(AwayStep.FilingUnknown, AwayRule.AfterConnect(filed with { SinceFiled = TimeSpan.FromMinutes(3) }));
        Assert.Equal(AwayStep.FilingUnknown, AwayRule.AfterConnect(filed with { SinceFiled = TimeSpan.FromHours(1), Known = false }));
        Assert.Equal(AwayStep.Back, AwayRule.AfterConnect(filed with { Attached = Seen }));
        Assert.Equal(AwayStep.Filing, AwayRule.AfterConnect(filed with { Attached = Other, Over = Other }));
    }

    [Fact]
    public void Two_plans_side_by_side_name_the_first_thing_that_differs()
    {
        Assert.Equal(("XAAAB XZZZZ", "XAAAB XAAAC"), Other.Beside(Seen));
        Assert.Equal(("level 27000", "level 25000"), (Seen with { Level = "27000" }).Beside(Seen));
        Assert.Equal(("XEXA to XEXC", "XEXA to XEXB"), (Seen with { To = "XEXC" }).Beside(Seen));
    }
}
