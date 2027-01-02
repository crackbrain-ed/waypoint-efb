using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Back after a long time off the network: the plan is filed and seen first, then the client connects.</summary>
public sealed class PlanSessionPlanFirstTests : PlanSessionSetUp
{
    private const int Long = 900;
    private string Id => _session.FlightId!;
    private static readonly Filing OtherRoute = Filed with { Route = "XAAAB XZZZZ" };

    /// <summary>A list with nobody of the pilot's online, and the plan that waits for them.</summary>
    private void List(Filing? plan, params string[] online) => _session.ApplyNetwork(_session.NetworkRequest()!, new(new NetworkRead<NetworkFeed>.Got(
        VatsimPlugged.Online(At(_t), null, online) with { Prefiles = plan is null ? [] : [new(Cid, plan)] }, At(_t))), At(_t));

    private void Lists(Filing? plan, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Second(15);
            List(plan);
            Second();
        }
    }

    private void GoOff(bool byChoice, int seconds = Long)
    {
        if (byChoice) Leave();
        else Drop();
        Second(seconds);
    }

    private void Back(Filing? plan = null, params string[] online)
    {
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Second();
        Assert.Equal(("checking", 0, 0), (Step, _asked.Count, _jobs.Count));
        List(plan, online);
        Second();
    }

    private Filing New(string? route = null) => Filed with { FiledAt = At(_t), Route = route ?? Filed.Route };
    private FlightAlert? Told => Flight(_t).Alerts?.SingleOrDefault(a => a.Kind == ToastKind.NeedsYou);
    private bool File() => _session.MayFile(Id, _jobs[^1].PlanId, At(_t));

    private void LongReturn(bool byChoice = false)
    {
        Cruise();
        GoOff(byChoice);
        Back();
        Assert.Equal(("filingFirst", 1, 0), (Step, _jobs.Count, _asked.Count));
    }

    [Theory]
    [InlineData(true, 899)]
    [InlineData(false, 899)]
    [InlineData(true, 900)]
    [InlineData(false, 900)]
    public void Under_fifteen_minutes_it_connects_first_and_from_then_on_it_files_first(bool byChoice, int seconds)
    {
        Cruise();
        GoOff(byChoice, seconds - 20);
        List(null);
        Second(20);
        if (!byChoice) Assert.Equal(seconds < Long ? "files" : "first", Away!.IfGone);
        Back();
        var first = seconds >= Long;
        Assert.Equal((first ? "filingFirst" : "connecting", first ? 1 : 0, first ? 0 : 1), (Step, _jobs.Count, _asked.Count));
    }

    [Fact]
    public void A_plan_known_from_its_filing_alone_is_filed_first_after_a_long_time_too()
    {
        OnTheProgramsFile();
        Cruise();
        Filings(Filed);
        RestartNow();
        _plugin = Connected;
        Second(3);
        GoOff(false);
        Assert.Equal((true, false), (Record!.SeenFiled, Record.SinceUnknown));
        Back();
        Assert.Equal(("filingFirst", 1, 0), (Step, _jobs.Count, _asked.Count));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void It_connects_once_the_list_shows_what_it_filed_and_files_once(bool byChoice)
    {
        LongReturn(byChoice);
        Assert.Equal("XAMPLE1", _jobs[0].Text!.Callsign);
        Assert.True(File());
        Assert.Equal(At(_t), Record!.FiledAt);
        Assert.False(File());
        _session.FilingStepped(Id, new(FilingAt.Pressed));
        Lists(null, 3);
        Assert.Equal(("filingFirst", 0), (Step, _asked.Count));
        Lists(New(), 1);
        Assert.Equal(("connecting", Asks), (Step, Assert.Single(_asked)));
        _plugin = Connected;
        Second();
        Assert.Equal(("lookingForPlan", null), (Step, Away!.IfGone));
        Feeds(NoPlan, 3);
        Assert.Equal("filingUnknown", Step);
        Feeds(Pilot(), 1);
        Assert.Equal(("back", true, 1, 1), (Step, Away!.Filed, _jobs.Count, _asked.Count));
    }

    [Theory]
    [InlineData("the plan", "connecting", 0)]
    [InlineData("another route", "planNotFiled", 0)]
    [InlineData("an older flight", "filingFirst", 1)]
    public void What_the_list_holds_already_decides_whether_it_files(string what, string step, int jobs)
    {
        Cruise();
        GoOff(false);
        Back(what switch { "the plan" => New(), "another route" => OtherRoute, _ => Filed with { Arrival = "XEXD", FiledAt = At(-86400) } });
        Second(2);
        Assert.Equal((step, jobs, jobs == 0 && step == "connecting" ? 1 : 0), (Step, _jobs.Count, _asked.Count));
        if (step == "planNotFiled") Assert.StartsWith("VATSIM already shows a plan of yours for these airports, so wayPoint filed nothing.", Away!.Line);
        // The older flight's plan is never taken for this one's.
        if (jobs == 0) return;
        Assert.True(File());
        Lists(Filed with { Arrival = "XEXD", FiledAt = At(-86400) }, 2);
        Assert.Empty(_asked);
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("files off")]
    [InlineData("by hand")]
    [InlineData("another network")]
    public void Where_it_has_to_ask_or_can_not_file_it_connects_first(string what)
    {
        if (what == "another network") _session = New(_store, plugins: TestPlugin.Started([new WayPoint.Plugins.VPilot.VPilotPlugin(), new ExampleNet("vatsim")]).Registry);
        Cruise(files: what != "files off");
        if (what == "changed") Feeds(Pilot(OtherRoute with { FiledAt = null }), 1);
        Drop();
        if (what == "by hand")
        {
            Second(150);
            Reconnect();
            Feeds(NoPlan, 2);
            _session.OpenFilingWindow(Id, true, new NotTold());
            Drop();
            _asked.Clear();
            _jobs.Clear();
        }
        Second(Long);
        Back();
        Assert.Equal(("connecting", 0, 1), (Step, _jobs.Count, _asked.Count));
        if (what != "changed") return;
        _plugin = Connected;
        Feeds(NoPlan, 3);
        Assert.Equal(("planGone", 0), (Step, _jobs.Count));
    }

    /// <param name="at">Null: the window says nothing for three minutes.</param>
    [Theory]
    [InlineData(FilingAt.SignedOut, false, "You're signed out of VATSIM. Once you are signed in, wayPoint files your plan.")]
    [InlineData(FilingAt.NoAnswer, false, "wayPoint did not file: myVATSIM didn't answer. File it on the form.")]
    [InlineData(null, false, "wayPoint did not file: myVATSIM didn't answer. File it on the form.")]
    [InlineData(null, true, "wayPoint doesn't know if the plan was filed. Look on myVATSIM first.")]
    public void A_filing_that_stops_is_told_and_only_a_press_connects(FilingAt? at, bool pressed, string line)
    {
        LongReturn();
        // The three minutes are counted from the press.
        if (pressed) Lists(null, 8);
        if (pressed) Assert.True(File());
        if (at is { } stop) _session.FilingStepped(Id, new(stop));
        else
        {
            Lists(null, 11);
            Assert.Equal("filingFirst", Step);
        }
        Lists(null, 1);
        Assert.Equal(("planNotFiled", line), (Step, Away!.Line));
        Assert.NotNull(Away.Button);
        var told = Told!;
        Assert.Equal(("You are still off VATSIM", line), (told.Title, told.Body));
        Lists(null, 2);
        // It shows late: said, and still the pilot's press.
        if (at == FilingAt.SignedOut) Assert.True(File());
        Lists(New(), 2);
        Assert.Equal(("planNotFiled", "Your flight plan is filed now.", true), (Step, Away!.Line, Away.Filed));
        Lists(null, 1);
        Assert.Equal((0, told.Id), (_asked.Count, Told?.Id));
        // Without a list too, the one press connects.
        if (at == FilingAt.NoAnswer) Second(300);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Connect));
        Second();
        Assert.Equal((Asks, null), (Assert.Single(_asked), Told));
        _plugin = Connected;
        Second();
        Feeds(NoPlan, 14);
        Assert.Equal((at == FilingAt.SignedOut || pressed ? "filingUnknown" : "planGone", 1), (Step, _jobs.Count));
    }

    [Theory]
    [InlineData("files", false)]
    [InlineData("files", true)]
    [InlineData("waits", false)]
    [InlineData("told", false)]
    [InlineData("connect anyway", false)]
    public void Stay_off_ends_it_at_every_moment_before_the_connect(string when, bool byChoice)
    {
        LongReturn(byChoice);
        if (when == "waits") Assert.True(File());
        if (when is "told" or "connect anyway") _session.FilingStepped(Id, new(FilingAt.Closed));
        Second();
        if (when == "connect anyway") Assert.Equal(CommandResult.Ok, Press(AwayPress.Connect));
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Assert.Equal(("away", !byChoice, false), (Step, Away!.Quiet, _session.FilingHeld(Id)));
        Assert.False(File());
        Lists(New(), 15);
        Assert.Null(Told);
        Assert.Equal(("away", 0, 1), (Step, _asked.Count, _jobs.Count));
        Assert.Equal(when == "waits", Record!.FiledAt is not null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Connected_by_hand_meanwhile_the_press_is_not_made_twice(bool pressed)
    {
        LongReturn(byChoice: true);
        if (pressed) Assert.True(File());
        _plugin = Connected;
        Second();
        Assert.Equal((false, false), (File(), _session.StillFiles(Id, _jobs[0].PlanId, "vatsim", At(_t))));
        Feeds(NoPlan, 3);
        Assert.Equal(("filing", pressed ? 1 : 2, 0), (Step, _jobs.Count, _asked.Count));
        Assert.Equal(!pressed, File());
        Assert.False(File());
    }

    [Theory]
    [InlineData("while it files")]
    [InlineData("while it waits")]
    [InlineData("after the connect")]
    public void A_restart_neither_files_nor_connects_a_second_time(string when)
    {
        OnTheProgramsFile();
        LongReturn();
        if (when != "while it files") Assert.True(File());
        if (when == "after the connect") Lists(New(), 1);
        _jobs.Clear();
        _asked.Clear();
        RestartNow();
        Lists(null, 2);
        Assert.Equal((when == "after the connect" ? "connectByHand" : "away", 0, 0), (Step, _jobs.Count, _asked.Count));
        if (when == "after the connect") return;
        var files = when == "while it files";
        Assert.Equal(files ? "first" : "filed", Away!.IfGone);
        Back();
        Assert.Equal(("filingFirst", files ? 1 : 0, files ? null : "Sent. If your plan doesn't show, wayPoint says so here."), (Step, _jobs.Count, Away!.Line));
        if (when == "while it files") Assert.True(File());
        Assert.Equal(0, _asked.Count);
        Lists(New(), 1);
        Assert.Equal(Asks, Assert.Single(_asked));
    }

    [Fact]
    public void Thrown_off_right_after_it_files_nothing_more_and_a_later_return_files_its_own()
    {
        LongReturn();
        Assert.True(File());
        Lists(New(), 1);
        _plugin = Connected;
        Second(10);
        Drop();
        _asked.Clear();
        _jobs.Clear();
        Second(20);
        Back();
        Assert.Equal(("connecting", 0, 1), (Step, _jobs.Count, _asked.Count));
        _plugin = Connected;
        Second(120);
        Feeds(Pilot(), 2);
        Assert.Equal("back", Step);
        Feeds(Pilot(), 9);
        _asked.Clear();
        _jobs.Clear();
        GoOff(false);
        Back();
        Assert.Equal(("filingFirst", 1, true), (Step, _jobs.Count, File()));
    }

    /// <param name="lists">How many in a row showed the pilot online without a plan.</param>
    [Theory]
    [InlineData(1, 20, "connecting")]
    [InlineData(2, 20, "filingFirst")]
    [InlineData(1, Long, "filingFirst")]
    public void A_plan_that_was_missing_goes_first_at_once_and_one_not_read_after_a_long_time(int lists, int seconds, string step)
    {
        Cruise();
        Feeds(NoPlan, lists);
        GoOff(false, seconds);
        Back();
        Assert.Equal((step, step == "connecting" ? 0 : 1), (Step, _jobs.Count));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_came_while_it_files_is_judged_again_before_the_press(bool plan)
    {
        LongReturn();
        if (plan) List(OtherRoute with { FiledAt = At(_t) });
        else _plugin = new ClientState.Connected("XAMPLE9", "XTWN");
        if (!plan) Second();
        Assert.False(File());
        Second();
        Assert.Equal(("planNotFiled", 0, null), (Step, _asked.Count, Record!.FiledAt));
    }

    /// <summary>Two lists showed the pilot online without a plan before the connection ended.</summary>
    [Fact]
    public void A_plan_known_to_be_gone_goes_first_after_a_short_time_too()
    {
        Cruise();
        Drop();
        Second(150);
        Reconnect();
        Feeds(NoPlan, 2);
        Drop();
        _asked.Clear();
        _jobs.Clear();
        Second(20);
        Back();
        Assert.Equal(("filingFirst", 1, 0), (Step, _jobs.Count, _asked.Count));
        Assert.True(File());
    }

    [Theory]
    [InlineData("parked")]
    [InlineData("emergency")]
    public void A_flight_that_ends_or_an_emergency_takes_it_back(string what)
    {
        LongReturn();
        if (what == "parked") Land();
        else Assert.Equal(CommandResult.Ok, _session.Emergency(Id, true, At(_t)));
        Turn();
        Assert.Equal((false, false), (File(), _session.FilingHeld(Id)));
        List(New());
        Turn();
        Turn();
        Assert.Empty(_asked);
        Assert.Equal(what == "parked" ? null : "away", Step);
    }

    /// <summary>Who stepped away keeps the callsign of the plan from before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_plan_with_another_callsign_is_not_filed_for_the_one_it_connects_with(bool meanwhile)
    {
        if (meanwhile) LongReturn(byChoice: true);
        else
        {
            Cruise();
            GoOff(true);
        }
        ConnectTakenBackTests.ReplacePlan(_session, "XAMPLE7");
        if (!meanwhile) Back();
        // The list has the new plan, and the connect would go out as the flight before.
        else Lists(New() with { Callsign = "XAMPLE7" }, 1);
        Assert.False(meanwhile && File());
        Lists(New(), 2);
        Assert.Equal(meanwhile ? ("planNotFiled", 1, 0) : ("connectByHand", 0, 1), (Step, _jobs.Count, _asked.Count));
        Assert.Null(Record!.FiledAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATC_that_came_online_meanwhile_is_asked_before_the_connect(bool observer)
    {
        LongReturn();
        if (observer) _plugin = new ClientState.Connected("XAMPLE1_OBS", null);
        Assert.True(File());
        Second(15);
        List(New(), "SUEO_FSS");
        Second(3);
        Assert.Equal((observer ? "observer" : "coordinate", 0), (Step, _asked.Count));
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Connect));
        Second();
        Assert.Equal(!observer, Assert.Single(_asked).Connect);
    }

    [Fact]
    public void Without_a_list_nothing_is_filed_and_the_pilot_is_asked()
    {
        Cruise();
        GoOff(false);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Second(61);
        Assert.Equal(("cantTellAtc", 0, 0), (Step, _jobs.Count, _asked.Count));
    }
}
