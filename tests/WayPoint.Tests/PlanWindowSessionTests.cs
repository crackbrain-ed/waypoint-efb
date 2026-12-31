using WayPoint.Tests.Plugins;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The session's side of the window: what may be pressed, what survives and what is said.</summary>
public sealed class PlanMakingSessionTests : IDisposable
{
    private sealed class Silent : IPlanJobTold
    {
        public void Step(MakingStep step) { }
        public Task<bool> MayPressAsync() => Task.FromResult(false);
        public bool SwitchedOn => false;
        public void NotPressed() { }
        public void BriefingSeen() { }
        public void NoWindow() { }
        public void NoPage() { }
    }

    private readonly TempFolder _folder = new();
    private FlightStore _store;
    private FailsOnce _fails;
    private FlightSession _session;
    private SetupSettings _setup = Plans.Setup with { MakePlan = true };
    private static readonly StartRequest Offline = Plans.Start(Tools.SimBriefOffline);

    public PlanMakingSessionTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _fails = new(_store);
        _session = New();
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private FlightSession New() => new(new FlightRecorder(_fails), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: SimBriefPlugged.Quiet);

    private void Reopen()
    {
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _fails = new(_store);
        _session = New();
    }

    private string Start(int t = 0)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(t)));
        return _session.FlightId!;
    }

    private AskView Ask(int t = 100) => _session.Snapshot(At(t)).Flight!.Asks.Single(a => a.Id == "makePlan");
    private PlanJob? Job(string id) => _session.PlanJobFor(id, new Silent());

    private void Load(int t)
    {
        _session.Handle(new SimConnected(At(t), "MSFS 2024"));
        _session.Handle(new SimFlightLoaded(At(t + 1), false, false));
    }

    [Fact]
    public void In_the_pilots_browser_there_is_no_job_and_the_ask_says_so()
    {
        _setup = _setup with { PlanInBrowser = true };
        var id = Start();
        Assert.Null(Job(id));
        Assert.False(_session.MayPress(id, At(1)));
        Assert.Equal(("Generate the plan", "SimBrief is open in your browser, filled in. Press Generate Flight there, then press I've generated it."), (Ask().Title, Ask().Line));
    }

    [Fact]
    public void One_press_per_Start_and_it_is_in_the_file_over_a_re_hold_and_a_restart()
    {
        var id = Start();
        Assert.False(Job(id)!.Pressed);
        Assert.True(_session.MayPress(id, At(1)));
        Assert.Contains(_store.LoadEvents(id), e => e.Kind == EventKind.PlanPressed);
        Assert.False(_session.MayPress(id, At(2)));
        var generation = _session.Generation;
        Load(3);
        Assert.NotEqual(generation, _session.Generation);
        Assert.Contains(_store.LoadEvents(id), e => e.Kind == EventKind.PlanPressed);
        Assert.True(_session.WindowWanted(id));
        Assert.True(Job(id)!.Pressed);
        Reopen();
        Assert.False(_session.MayPress(id, At(10)));

        // A flow built from the file, as after a restart of a flight that had moved, has the press used.
        var restored = new PlanFlow(id, new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), [], plugins: SimBriefPlugged.Quiet);
        restored.Restore(null, [new EventRow(1, At(1), EventKind.PlanPressed, "{}", 0)]);
        Assert.True(restored.Pressed);
    }

    [Fact]
    public void In_an_emergency_no_plan_is_made()
    {
        var id = Start();
        Load(1);
        for (var t = 3; t < 60; t++) _session.Handle(new SimSampled(At(t), Ground(t < 10 ? 0 : 12, t >= 10, lon: -25 + t * 1e-5)));
        Assert.Equal(CommandResult.Ok, _session.Emergency(id, true, At(60)));
        Assert.True(_session.WindowWanted(id));
        Assert.False(_session.MayPress(id, At(60)));
        _session.Emergency(id, false, At(61));
        Assert.True(_session.MayPress(id, At(61)));
    }

    [Fact]
    public void A_press_that_cannot_be_saved_is_refused_and_stays_used()
    {
        var id = Start();
        _fails.Fail = true;
        Assert.False(_session.MayPress(id, At(1)));
        Assert.Equal("wayPoint can't save the flight, so it did not press Generate Flight. Press it there.", Ask().Line);
        Assert.False(_session.MayPress(id, At(30)));
        // It did not press, and nothing says that it did.
        _session.Making(id, new(MakingAt.Closed));
        Assert.Equal("SimBrief's page is closed.", Ask().Line);
    }

    [Fact]
    public void With_the_switch_off_the_window_opens_and_the_press_is_the_pilots()
    {
        _setup = _setup with { MakePlan = false };
        var id = Start();
        Assert.False(Job(id)!.Presses);
        Assert.False(_session.MayPress(id, At(1)));
        Assert.Equal("SimBrief is filled in. Press Generate Flight there: wayPoint reads the plan after that.", Ask().Line);
        Assert.DoesNotContain(_store.LoadEvents(id), e => e.Kind == EventKind.PlanPressed);
    }

    [Fact]
    public void No_press_after_the_ask_was_skipped_or_the_switch_went_off()
    {
        var id = Start();
        _setup = _setup with { MakePlan = false };
        Assert.False(_session.MayPress(id, At(1)));
        _setup = _setup with { MakePlan = true };
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        Assert.False(_session.WindowWanted(id));
        Assert.False(_session.MayPress(id, At(3)));
    }

    [Fact]
    public void With_the_switch_on_and_no_window_the_ask_says_what_Open_SimBrief_does()
    {
        var id = Start();
        Assert.Equal("SimBrief's form is not filled in yet.", Ask().Line);
        Assert.True(_session.MayPress(id, At(1)));
        // Pressed, and no window that would show what came of it: a plan may be there.
        Assert.Equal(NotAgain, Ask().Line);
    }

    /// <summary>A flight in the middle of planning, over a restart: only the row of the press is left of it.</summary>
    [Fact]
    public void After_a_restart_a_press_that_has_no_plan_yet_is_said()
    {
        _session.Handle(new SimConnected(At(0), "MSFS 2024"));
        _session.Handle(new SimRunning(At(0), true));
        var id = Start();
        Assert.True(_session.MayPress(id, At(1)));
        for (var t = 2; t < 7; t++) _session.Handle(new SimSampled(At(t), Ground()));
        for (var t = 7; t < 17; t++) _session.Handle(new SimSampled(At(t), Ground(10, true, lon: -25 + t * 1e-5)));
        _session.Shutdown(At(20));
        Reopen();
        // The file has the press before it is made: whether it went out is not known any more, and nothing says that it did.
        Assert.Equal((id, NotAgain), (_session.FlightId, Ask().Line));
    }

    private const string NotAgain = "The plan may already be in SimBrief. Generate it only if it is missing. wayPoint does not press Generate Flight again for this Dispatch.";

    /// <summary>A flight stored by 1.0.12 between its press and its plan: its row in the file is all there is.</summary>
    [Fact]
    public void A_flight_of_an_earlier_release_that_was_pressed_says_so()
    {
        var restored = new PlanFlow("f1", new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), [], plugins: SimBriefPlugged.Quiet) { OpensWindow = true };
        AskView Made() => restored.Asks().Single(a => a.Id == "makePlan");
        Assert.StartsWith("SimBrief's form is not filled in yet", Made().Line);
        restored.Restore(null, [new EventRow(1, At(1), EventKind.PlanPressed, """{"at":"2026-01-10T09:00:01+00:00"}""", 0)]);
        Assert.Equal((NotAgain, null), (Made().Line, Made().Open));
        // A look that found nothing does not make it "not made".
        restored.PageOpened();
        restored.Read(new PlanAnswer.NotFound(), At(100));
        Assert.Equal("No answer from SimBrief. wayPoint does not generate it again. Generate it only if it is missing, then press I've generated it.", Made().Line);
        // Its page opened again.
        restored.Making = new(MakingAt.Pressed);
        Assert.Equal("Waiting for SimBrief's plan. If none comes, wayPoint says so here.", Made().Line);
        restored.Making = new(MakingAt.Closed);
        Assert.Equal("SimBrief's page is closed. The plan may already be in SimBrief. wayPoint does not press Generate Flight again for this Dispatch.", Made().Line);
        // Its plugin is not there at all.
        var alone = new PlanFlow("f1", new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), []);
        alone.Restore(null, [new EventRow(1, At(1), EventKind.PlanPressed, "{}", 0)]);
        Assert.StartsWith("The plan may already be in ", alone.Asks().Single(a => a.Id == "makePlan").Line);
    }

    [Fact]
    public void A_press_that_was_given_back_is_the_pilots_and_is_not_said_to_be_made()
    {
        var id = Start();
        // Nothing was allowed yet: there is nothing to give back.
        _session.PressGivenBack(id);
        Assert.True(Job(id)!.Presses);
        Assert.True(_session.MayPress(id, At(1)));
        _session.PressGivenBack(id);
        Assert.Equal((false, false), (Job(id)!.Pressed, Job(id)!.Presses));
        Assert.False(_session.MayPress(id, At(2)));
        _session.Making(id, new(MakingAt.Closed));
        Assert.Equal("SimBrief's page is closed.", Ask().Line);
        _session.Making(id, new(MakingAt.Changed));
        Assert.Equal("Your flight or SimBrief ID changed, so wayPoint did not press Generate Flight. SimBrief's form needs filling in again.", Ask().Line);
        Assert.False(_session.WindowUp(id));
    }

    [Fact]
    public void Without_a_window_the_words_say_why_only_when_the_browser_cant_run()
    {
        var id = Start();
        _session.Making(id, new(MakingAt.NoRuntime));
        Assert.Equal("wayPoint can't open its own window on this PC. SimBrief is open in your browser, filled in. Press Generate Flight there, then press I've generated it.", Ask().Line);
        _session.Making(id, new(MakingAt.InBrowser));
        Assert.Equal("SimBrief is open in your browser, filled in. Press Generate Flight there, then press I've generated it.", Ask().Line);
        Assert.True(_session.MayPress(id, At(1)));
        Assert.Equal(NotAgain, Ask().Line);
        _session.Making(id, new(MakingAt.NoRuntime));
        Assert.Equal(NotAgain, Ask().Line);
    }

    /// <summary>The pilot's press of "I've generated it", as the worker makes it.</summary>
    private ReadTicket Generated(string id)
    {
        var (result, ticket) = _session.PlanRead(id, ReadReason.MadeThePlan);
        Assert.Equal(CommandResult.Ok, result);
        _session.PlanChecking(ticket!);
        return ticket!;
    }

    [Fact]
    public void Without_the_browser_runtime_the_ask_says_that_the_plan_is_read_and_then_that_it_is_not_there()
    {
        var id = Start();
        _session.Making(id, new(MakingAt.NoRuntime));
        Assert.Equal("wayPoint can't open its own window on this PC. SimBrief is open in your browser, filled in. Press Generate Flight there, then press I've generated it.", Ask().Line);
        var ticket = Generated(id);
        Assert.Equal(("Reading your plan", "Waiting for SimBrief."), (Ask().Title, Ask().Line));
        _session.PlanArrived(ticket, AirlinePlanTests.Older(), At(5));
        Assert.Equal(("SimBrief has an older plan", "XEXA to XEXB, made 08:00Z, before you pressed Dispatch. If it is this flight's, press Use this plan."), (Ask().Title, Ask().Line));
        // No answer at all, on the next press.
        _session.PlanArrived(Generated(id), new PlanAnswer.NotFound(), At(9));
        Assert.Equal("The plan was not read", Ask().Title);
        Assert.Equal("No answer from SimBrief. wayPoint reads it again when you press I've generated it.", Ask().Line);
        Assert.DoesNotContain("Press Generate", Ask().Line);
        Assert.Null(Ask().Open);
    }

    /// <summary>B2-R1: a plan may be there by wayPoint's press, so the words of the plan that is not there never stand alone.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void B2_R1_Without_the_browser_runtime_a_plan_that_is_not_there_still_names_the_press(bool thisRun)
    {
        var flow = new PlanFlow("f1", new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), [], plugins: SimBriefPlugged.Quiet) { OpensWindow = true };
        AskView Made() => flow.Asks().Single(a => a.Id == "makePlan");
        if (thisRun) flow.Press(At(1));
        else flow.Restore(null, [new EventRow(1, At(1), EventKind.PlanPressed, "{}", 0)]);
        flow.PageOpened();
        flow.Making = new(MakingAt.NoRuntime);
        Assert.Equal(NotAgain, Made().Line);
        foreach (PlanAnswer answer in new PlanAnswer[] { AirlinePlanTests.Older(), new PlanAnswer.NotFound() })
        {
            flow.Checking();
            Assert.Equal(("Reading your plan", "Waiting for SimBrief."), (Made().Title, Made().Line));
            flow.Read(answer, At(5));
            const string older = "XEXA to XEXB, made 08:00Z, before you pressed Dispatch. If it is this flight's, press Use this plan.", read = "wayPoint reads it again when you press I've generated it.",
                first = " wayPoint does not generate another, so look in SimBrief first.", again = "wayPoint does not generate it again. Generate it only if it is missing, then press I've generated it.";
            Assert.Equal(answer is PlanAnswer.Got ? older + first : $"No answer from SimBrief. {again}", Made().Line);
            // With no press of wayPoint's nothing is said of one.
            var own = new PlanFlow("f2", new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), [], plugins: SimBriefPlugged.Quiet) { OpensWindow = true, Making = new(MakingAt.NoRuntime) };
            own.PageOpened();
            own.Read(answer, At(5));
            Assert.Equal(answer is PlanAnswer.Got ? older : $"No answer from SimBrief. {read}", own.Asks().Single(a => a.Id == "makePlan").Line);
            Assert.DoesNotContain("Press Generate", Made().Line);
            Assert.Null(Made().Open);
        }
    }

    [Fact]
    public void The_step_gives_the_line_and_the_title()
    {
        var id = Start();
        (string, string) Shown(MakingStep step)
        {
            _session.Making(id, step);
            return (Ask().Title, Ask().Line);
        }

        Assert.Equal(("Generating your plan", "wayPoint fills in SimBrief's form and presses Generate Flight once."), Shown(new(MakingAt.Working)));
        Assert.Equal(("Generate the plan", "To is empty on SimBrief's page, and wayPoint sent XEXB. Correct it there, then press Generate Flight."),
            Shown(new(MakingAt.Differs, "To", "XEXB", "")));

        Assert.True(_session.MayPress(id, At(1)));
        Assert.Equal("SimBrief's page is closed. The plan may already be in SimBrief. wayPoint does not press Generate Flight again for this Dispatch.",
            Shown(new(MakingAt.Closed)).Item2);
        const string may = "The plan may already be in SimBrief.", again = "wayPoint does not press Generate Flight again for this Dispatch.";
        Assert.Equal($"The site was opened too often. {may} Generate it only if it is missing. {again}", Shown(new(MakingAt.Limited, Shown: "The site was opened too often.")).Item2);
        Assert.Equal($"wayPoint can't find Generate Flight on SimBrief's page. {may} Generate it there only if it is missing. {again}", Shown(new(MakingAt.NoButton)).Item2);
        // Wherever the press may have made a plan both are said, and no line has another generated without a look.
        foreach (var at in Enum.GetValues<MakingAt>().Where(a => a is not (MakingAt.Working or MakingAt.Yours or MakingAt.Pressed or MakingAt.Reading or MakingAt.NotRecorded or MakingAt.SignedOut or MakingAt.RobotCheck or MakingAt.NoAnswer or MakingAt.NotFound)))
        {
            var line = Shown(new(at, "To", "XEXB", "XEXC")).Item2;
            Assert.Contains(may, line);
            Assert.EndsWith(again, line);
        }
        Assert.DoesNotContain("does not press", Shown(new(MakingAt.Reading)).Item2);

        // In the pilot's browser too, a plan may be there.
        _setup = _setup with { PlanInBrowser = true };
        Assert.Equal(("Generate the plan", NotAgain), (Ask().Title, Ask().Line));
    }
}
