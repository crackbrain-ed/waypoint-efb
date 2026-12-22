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
        public void BriefingSeen() { }
        public void NoWindow() { }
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
        _setup = _setup with { SimBriefInBrowser = true };
        var id = Start();
        Assert.Null(Job(id));
        Assert.False(_session.MayPress(id, At(1)));
        Assert.Equal(("Generate the plan", "SimBrief is open in your browser with this flight filled in. Press Generate there, then come back and press I've generated it."), (Ask().Title, Ask().Line));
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
    public void A_press_that_cannot_be_saved_is_refused_and_stays_used()
    {
        var id = Start();
        _fails.Fail = true;
        Assert.False(_session.MayPress(id, At(1)));
        Assert.Equal("wayPoint can't save right now, so it did not press. Press Look at the form, then Generate Flight there.", Ask().Line);
        Assert.False(_session.MayPress(id, At(30)));
    }

    [Fact]
    public void With_the_switch_off_the_window_opens_and_the_press_is_the_pilots()
    {
        _setup = _setup with { MakePlan = false };
        var id = Start();
        Assert.False(Job(id)!.Presses);
        Assert.False(_session.MayPress(id, At(1)));
        Assert.Equal("SimBrief is filled in. Press Generate it in SimBrief, then Generate Flight there; wayPoint reads the plan after that.", Ask().Line);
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
        Assert.Equal("Press Fill in SimBrief: wayPoint fills in its form with this flight.", Ask().Line);
        Assert.True(_session.MayPress(id, At(1)));
        Assert.Equal("SimBrief is open in your browser with this flight filled in. Press Generate there, then come back and press I've generated it.", Ask().Line);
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

        Assert.Equal(("Making your plan", "wayPoint fills in SimBrief's form, checks it and presses Generate Flight once. Nothing to press."), Shown(new(MakingAt.Working)));
        Assert.Equal(("Generate the plan", "To is empty on SimBrief's page, and wayPoint sent XEXB. Press Look at the form, correct it, then press Generate Flight there."),
            Shown(new(MakingAt.Differs, "To", "XEXB", "")));

        Assert.True(_session.MayPress(id, At(1)));
        Assert.Equal("SimBrief's page is closed. Press Open SimBrief again to go on, or I've generated it if the plan is made. wayPoint pressed it once for this Dispatch and does not press again.",
            Shown(new(MakingAt.Closed)).Item2);
        Assert.DoesNotContain("does not press again", Shown(new(MakingAt.Reading)).Item2);

        // In the pilot's browser, the ask is exactly today's.
        _setup = _setup with { SimBriefInBrowser = true };
        Assert.Equal(("Generate the plan", "SimBrief is open in your browser with this flight filled in. Press Generate there, then come back and press I've generated it."), (Ask().Title, Ask().Line));
    }
}
