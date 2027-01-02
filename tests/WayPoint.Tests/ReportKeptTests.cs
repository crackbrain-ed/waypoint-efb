using WayPoint.Core.Plugins;
using WayPoint.Tests.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plans;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.ReportKeptLaterTests;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The example flight to its stand, its file and its reminder's, for the classes on the report of a finished flight.</summary>
public abstract class ReportKeptSetUp : IDisposable
{
    private protected readonly TempFolder _folder = new();
    protected FlightStore _store;
    protected FlightSession _session;
    protected int _now = 5000;
    protected int _presses;
    protected PluginRegistry _plugins = SimBriefPlugged.QuietWithTracker;
    protected readonly List<string> _log = [];
    private protected readonly ManualClock _clock = new();
    /// <summary>What becomes of the plan's text before it is read.</summary>
    protected Func<string, string> _planned = raw => raw;
    protected SimSample _parked = Example().Signals().OfType<SimSampled>().Last().Sample;
    protected SetupSettings _setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), Member = MemberId.Parse("9000001"),
        HandleTracker = true, SubmitReport = true,
    };

    protected ReportKeptSetUp()
    {
        _store = FlightStore.Open(_folder.Db);
        _session = Open(_store);
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    /// <summary>Where the reminder's file is looked for; the flight's own plugins when null.</summary>
    protected PluginRegistry? _declares;
    protected IReportKeeper Keeper() => ReportKeeperFile.For(_declares ?? _plugins, _folder.Path, _log.Add)!;
    protected string Kept => Path.Combine(_folder.Path, "pegasus-report.json");

    /// <summary>The airports the session has a list of.</summary>
    protected virtual WayPoint.Core.Airports.AirportDirectory? Listed => null;

    protected FlightSession Open(IFlightStore store) => new(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Real,
        () => _setup, null, Keeper(), _clock, _plugins) { Directory = Listed };

    protected void Restart(TimeSpan later = default, Action<StoredFlight>? change = null)
    {
        _clock.Advance(At(_now) + later - _clock.GetUtcNow());
        _session.Shutdown(At(_now));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        if (change is not null && _store.LoadNewest("real", 1) is [var flight])
        {
            change(flight);
            _store.Save(new FlightBatch(flight, [], [], []));
        }
        _session = Open(_store);
    }

    /// <summary>The example flight to its stand, booked and planned, with nothing of its report seen.</summary>
    /// <param name="from">The second it begins at.</param>
    /// <param name="atTheGate">Runs once everything is ready for the start in the tracker.</param>
    protected string Fly(int from = 0, Action<string, DateTimeOffset>? atTheGate = null)
    {
        string? id = null;
        foreach (var flown in Example().Signals())
        {
            var signal = flown with { At = flown.At + TimeSpan.FromSeconds(from) };
            _session.Handle(signal);
            if (signal is not SimSampled sampled) continue;
            _session.Tick(sampled.At);
            if (id is not null || sampled.At < At(from + 2)) continue;
            Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), sampled.At));
            id = _session.FlightId!;
            // A flown plan, or one made before, is no later flight's.
            var raw = _planned(Plans.Text("vamsys.json")).Replace("900000002", $"{900000002 + from}").Replace("2026-01-10T10:00:30Z", $"{At(from + 30):yyyy-MM-ddTHH:mm:ssZ}");
            _session.SkipAsk(id, AskId.Jumpseat, sampled.At);
            _session.PlanArrived(_session.PlanRead(id, ReadReason.MadeThePlan).Ticket!, new Core.Plans.PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), sampled.At);
            Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.LoadAtOrigin, sampled.At));
            atTheGate?.Invoke(id, sampled.At);
        }
        Assert.Equal(FlightStatus.Completed, Snap().Flight!.Status);
        Assert.NotNull(Snap().Flight!.Report);
        return id!;
    }

    protected Snapshot Snap() => _session.Snapshot(At(_now));

    protected void SimAgain()
    {
        _session.Handle(new SimConnected(At(++_now), "MSFS 2024"));
        _session.Handle(new SimRunning(At(_now), true));
        Second();
    }

    protected void Second()
    {
        _session.Handle(new SimSampled(At(++_now), _parked));
        _session.Tick(At(_now));
    }

    /// <summary>"Fly on from here": the report stays open, and is Fly's reminder from then on.</summary>
    protected CommandResult FlyOn(string id) => _session.FlyOn(id, false, At(_now), TimeSpan.Zero, new ClientState.None()).Result;

    protected void Log(params TrackerSign[] signs) => _session.TrackerArrived(_session.TrackerWatch()!, new TrackerRead(true, signs), At(_now));

    protected static PegasusLook End(FlightMatch line = FlightMatch.Same) =>
        Looks.Look(complete: ControlState.Enabled, cancels: 1, steps: 4, line: line) with { MayEnd = true };

    /// <summary>Seconds of handling on one page of Pegasus, until a press is given.</summary>
    protected TrackerStep? Turns(PegasusLook look, int seconds = 30)
    {
        for (var i = 0; i < seconds; i++)
        {
            Second();
            var at = TimeSpan.FromSeconds(_now);
            if (_session.TrackerTurn(At(_now), at, true, true, look.Told(), _session.TrackerLogNow()) is not { } press) continue;
            _session.TrackerAnswered(press.FlightId, press.Step, new(PressResult.Pressed), at);
            _presses++;
            return press.Step;
        }
        return null;
    }
}

/// <summary>The Pegasus report of a finished flight outlives Done and a restart, and is never pressed twice or for another flight.</summary>
public sealed class ReportKeptTests : ReportKeptSetUp
{
    [Fact]
    public void Done_with_an_open_report_is_refused_and_flying_on_leaves_a_reminder_that_outlives_restarts()
    {
        var id = Fly();
        var before = Snap().Flight!;
        Assert.Equal(CommandResult.ReportOpen, _session.Done(id, At(_now)));
        Assert.False(Snap().Flight!.Closed);
        Assert.Equal(before.Asks.Single(a => a.Id == "completePegasus"), Snap().Flight!.Asks.Single(a => a.Id == "completePegasus"));
        Assert.Null(Snap().UnsentReport);
        // C1-R1: its report is still watched, so the end of wayPoint would cut it.
        Assert.True(_session.FlightUnderWay);

        Assert.Equal(CommandResult.Ok, FlyOn(id));
        var callsign = before.Plan!.Callsign;
        Assert.Equal((true, callsign, id), (Snap().Flight!.Closed, Snap().UnsentReport, Snap().UnsentReportFlight));
        for (var i = 0; i < 2; i++)
        {
            Restart();
            SimAgain();
            // The flight itself does not come back: the pilot finished it.
            Assert.NotEqual(id, Snap().Flight?.Id);
            Assert.Equal((callsign, id), (Snap().UnsentReport, Snap().UnsentReportFlight));
            // Only the reminder is left, with an aircraft that stands in the sim: it is kept over a restart.
            Assert.False(_session.FlightUnderWay);
        }
        Assert.Equal(CommandResult.AskClosed, _session.ReportSent("other", At(_now)));
        Assert.NotNull(Snap().UnsentReport);
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        Assert.Null(Snap().UnsentReport);
        Assert.False(File.Exists(Kept));
        Restart();
        Assert.Null(Snap().UnsentReport);
        Assert.Empty(_log);
    }

    /// <summary>"It's sent" pressed at any time after the end: the booking counts as flown, and is not offered again.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Its_sent_is_kept_with_its_flight_whenever_it_is_pressed(bool restartedBefore, bool restartedAfter)
    {
        var id = Fly();
        Restart(change: f => f.State.Booking = new BookingRecord(null, "900001", At(_now)));
        Log();
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        if (restartedBefore) Restart();
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        Assert.True(_store.Load(id)!.State.Booking!.ReportSaid);
        Assert.Equal((ReportIs.Sent, SaidBy.Pilot), (_store.Load(id)!.State.Report!.Is, _store.Load(id)!.State.Report!.By));
        if (restartedAfter) Restart();
        _session.AirlineSeen(new(Core.Booking.Lists.ListsAt.Ready, false, false, At(_now), new("XEXA", "XEXB", null, null), new("900001", null)));
        _session.LookFirst(Plans.Start(Tools.VamsysOffline) with { Asks = true }, At(_now));
        while (_session.NextOfLook(At(_now)) is LookNext.ReadTracker or LookNext.ReadPlan)
        {
            _session.TrackerFound(TrackerSeen.Nothing(At(_now)));
            _session.PlanLooked(new("none", null, At(_now)), null);
        }
        Assert.Equal(FoundCase.Flown, Snap().Found!.Rows[0].Case);
        Assert.Null(Snap().UnsentReport);
    }

    private (string? Flight, int? Count) Reminds => (Snap().UnsentReportFlight, Snap().UnsentReportCount);

    /// <summary>Two flights with one callsign, and a third Dispatch: each is answered for itself, over restarts.</summary>
    [Fact]
    public void Every_open_report_keeps_its_reminder_until_the_pilot_answers_for_it()
    {
        var first = Fly();
        Assert.Equal(CommandResult.Ok, FlyOn(first));
        var alone = File.ReadAllText(Kept);
        var second = Fly(_now + 10);
        _now += 5010;
        // While the second one asks, the first is only remembered.
        Assert.Equal((first, null), Reminds);
        Assert.Equal(CommandResult.Ok, FlyOn(second));
        var ended = _store.Load(second)!.EndedAt;
        Assert.Equal((second, 2), Reminds);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(++_now)));
        // The tracker's line names no flight, so what comes now is not taken for one of these.
        Log(TrackerSign.ReportSending);
        Second();
        Assert.Equal((second, 2), Reminds);
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(++_now)));
        for (var i = 0; i < 2; i++)
        {
            Restart();
            Assert.Equal((second, 2), Reminds);
            Assert.Equal(("XAMPLE1", ended, "pegasus"), (Snap().UnsentReport, Snap().UnsentReportAt, Snap().UnsentReportTracker));
            Assert.All([first, second], id => Assert.True(_session.ReminderOpens(id)));
        }
        Assert.Equal(CommandResult.Ok, _session.ReportSent(second, At(_now)));
        Assert.Equal((first, null), Reminds);
        Assert.Equal((ReportIs.Sent, false), (_store.Load(second)!.State.Report!.Is, _store.Load(first)!.State.Report!.Is == ReportIs.Sent));
        Assert.Equal(alone, File.ReadAllText(Kept));
        Assert.Equal(CommandResult.AskClosed, _session.ReportSent(second, At(_now)));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(first, At(_now)));
        Assert.Equal((null, null), Reminds);
        Assert.False(File.Exists(Kept));
    }

    /// <summary>A Dispatch right over the finished flight, whose question is still open.</summary>
    [Fact]
    public void A_Dispatch_over_the_open_question_leaves_the_reminder()
    {
        var id = Fly();
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(++_now)));
        Assert.NotEqual(id, _session.FlightId);
        Assert.Equal((id, null), Reminds);
        Second();
        Assert.Contains(id, File.ReadAllText(Kept));
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(++_now)));
        Restart();
        Assert.Equal((id, null), Reminds);
    }

    /// <summary>"Finish without it" at the reminder: neither sent nor still to be sent, and only for the flight it stands at.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Finish_without_it_ends_the_one_reminder_and_says_that_there_is_no_report(bool restarted)
    {
        var first = Fly();
        Assert.Equal(CommandResult.Ok, FlyOn(first));
        var second = Fly(_now + 10);
        _now += 5010;
        Assert.Equal(CommandResult.Ok, FlyOn(second));
        if (restarted) Restart();
        Assert.Equal(CommandResult.Ok, _session.Done(second, At(_now), without: true));
        Assert.Equal((first, null), Reminds);
        Assert.Equal((ReportIs.None, SaidBy.Pilot, false), _store.Load(second)!.State.Report is { } said ? (said.Is, said.By, said.MayBeOut) : default);
        Assert.NotEqual(ReportIs.None, _store.Load(first)!.State.Report!.Is);
        Assert.NotEqual(true, _store.Load(second)!.State.Booking?.ReportSaid);
        Restart();
        Assert.Equal((first, null), Reminds);
    }

    /// <summary>The newest of three still asks: after a restart it asks again, and the other two are remembered.</summary>
    [Fact]
    public void Three_open_reports_outlive_a_restart_one_as_its_question()
    {
        List<string> ids = [];
        for (var i = 0; i < 3; i++)
        {
            if (i > 0) Assert.Equal(CommandResult.Ok, FlyOn(ids[^1]));
            ids.Add(Fly(i == 0 ? 0 : _now + 10));
            if (i > 0) _now += 5010;
        }
        Restart();
        Assert.Equal((ids[2], true), (Snap().Flight!.Id, Snap().Flight!.Report!.AfterRestart));
        Assert.Equal((ids[1], 2), Reminds);
        Assert.Equal(CommandResult.Ok, FlyOn(ids[2]));
        Assert.Equal((ids[2], 3), Reminds);
        Restart();
        foreach (var id in ids.AsEnumerable().Reverse())
        {
            Assert.Equal(id, Snap().UnsentReportFlight);
            Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        }
        Assert.False(File.Exists(Kept));
    }

    /// <summary>A flight file from a backup of before its end: the reminder stands until the flight ends again, and then its question alone.</summary>
    [Fact]
    public void A_flight_that_ends_once_more_is_asked_about_and_not_remembered_beside_it()
    {
        var id = Fly();
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        Restart(change: f => (f.Status, f.EndedAt, f.InterruptedAt, f.State.End) = (FlightStatus.Interrupted, null, At(_now), null));
        Assert.Equal((FlightStatus.Interrupted, id), (Snap().Flight!.Status, Snap().UnsentReportFlight));
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_now)));
        _session.Tick(At(++_now));
        Assert.Equal(FlightStatus.Completed, Snap().Flight!.Status);
        Assert.NotNull(Snap().Flight!.Report);
        Assert.Null(Snap().UnsentReportFlight);
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        Assert.Equal((id, null), Reminds);
    }

    /// <summary>The same file, parked elsewhere: ended by hand it is remembered once.</summary>
    [Fact]
    public void A_flight_parked_elsewhere_that_ends_once_more_is_remembered_once()
    {
        var id = Fly();
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        Restart(change: f => (f.Status, f.EndedAt, f.State.End) = (FlightStatus.Open, null, new(EndKind.Diverted, false, "XEXB", SaidBy.WayPoint, null, null, null)));
        Assert.Equal(id, Snap().UnsentReportFlight);
        Assert.Equal(CommandResult.Ok, _session.End(id, At(_now)));
        Assert.Equal((id, null), Reminds);
    }

    /// <summary>Months old, deleted from the logbook, or its flight file from a backup: the reminder waits for its answer all the same.</summary>
    [Fact]
    public void A_reminder_outlives_its_flight_and_one_answered_does_not_come_back()
    {
        var first = Fly();
        Assert.Equal(CommandResult.Ok, FlyOn(first));
        var second = Fly(_now + 10);
        _now += 5010;
        Assert.Equal(CommandResult.Ok, FlyOn(second));
        _store.Discard(first);
        Restart(TimeSpan.FromDays(90));
        Assert.Equal((second, 2), Reminds);
        // The file is held as the pilot answers, and wayPoint ends before it can be written.
        using (File.Open(Kept, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(CommandResult.Ok, _session.ReportSent(second, At(_now)));
            Restart();
        }
        Assert.Equal((first, null), Reminds);
        Second();
        Assert.DoesNotContain(second, File.ReadAllText(Kept));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(first, At(_now)));
        Assert.Equal((null, null), Reminds);
    }

    [Fact]
    public void A_report_seen_as_sent_asks_nothing_and_leaves_nothing()
    {
        var id = Fly();
        Assert.True(File.Exists(Kept));
        Log(TrackerSign.ReportSending);
        Second();
        Assert.Null(Snap().Flight!.Report);
        Assert.False(File.Exists(Kept));
        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_now)));
        Assert.Null(Snap().UnsentReport);
        Restart();
        Assert.Null(Snap().Flight);
    }

    [Fact]
    public void After_a_restart_the_flight_comes_back_for_its_report_only()
    {
        var id = Fly();
        var saved = _store.Load(id)!;
        Restart();
        SimAgain();
        var flight = Snap().Flight!;
        Assert.Equal((id, FlightStatus.Completed, false, true), (flight.Id, flight.Status, flight.Closed, flight.EndOpen));
        Assert.True(_session.FlightUnderWay);
        Assert.Equal(new ReportView(false, true, true), flight.Report);
        Assert.Null(_session.NetworkRequest());
        for (var i = 0; i < 120; i++) Second();
        Assert.Null(_session.NetworkRequest());
        var after = _store.Load(id)!;
        Assert.Equal((saved.Status, saved.EndedAt, saved.Stages.Count), (after.Status, after.EndedAt, after.Stages.Count));
        Assert.Equal(CommandResult.ReportOpen, _session.Done(id, At(_now)));
        // As before a restart. A report nobody could see any more may have gone out.
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        var left = _store.Load(id)!.State.Report!;
        Assert.Equal((id, ReportIs.MayBeSent, false), (Snap().UnsentReportFlight, left.Is, left.MayBeOut));
    }

    /// <summary>Whether the ask still stands is not known before the plan is read, so the flight is not let go.</summary>
    [Fact]
    public void After_a_restart_without_the_planner_the_flight_is_held_for_its_report()
    {
        var id = Fly();
        // The tracker alone: without that too there is only Fly's line (below).
        _plugins = TrackerAnd();
        Restart();
        Assert.Equal((id, false), (Snap().Flight!.Id, Snap().Flight!.Report!.CanSend));
        Assert.True(Snap().Flight!.EndOpen);
        Assert.Null(Snap().Flight!.Plan);
        Assert.True(File.Exists(Kept));
        // With a plan that can't be read nothing is pressed, whatever the window shows and the pilot presses.
        SimAgain();
        Log(TrackerSign.Completed);
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
        Assert.Null(Turns(End(), 90));
        Assert.Null(Turns(Looks.Summary, 90));
        Assert.Equal(0, _presses);
        _plugins = SimBriefPlugged.QuietWithTracker;
        Restart();
        Assert.Equal(new ReportView(false, true, true), Snap().Flight!.Report);
    }

    /// <summary>The report was seen as sent just before the end, and only the read-back can tell.</summary>
    [Fact]
    public void A_flight_held_for_its_report_is_let_go_when_a_late_read_finds_the_report_answered()
    {
        var id = Fly();
        var file = File.ReadAllText(Kept);
        Log(TrackerSign.ReportSending);
        Second();
        File.WriteAllText(Kept, file);
        // The same with the planner there from the start: its page stands, without a question.
        Restart();
        Assert.Equal((id, null, false), (Snap().Flight!.Id, Snap().Flight!.Report, Snap().Flight!.EndOpen));
        _session.Tick(At(_now));
        Assert.False(File.Exists(Kept));

        File.WriteAllText(Kept, file);
        var planner = new KeepingPlanner { Down = true };
        _plugins = TrackerAnd(() => planner);
        // An older version left no more than its closed ask.
        Restart(change: f => (f.State.Report, f.State.Ended) = (null, null));
        Assert.Equal(id, Snap().Flight!.Id);
        planner.Down = false;
        _clock.Advance(TimeSpan.FromSeconds(10));
        _now += 10;
        _session.Tick(At(_now));
        Assert.Null(Snap().Flight);
        Assert.Null(Snap().UnsentReport);
        _session.Tick(At(++_now));
        Assert.False(File.Exists(Kept));
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(_now)));
    }

    [Fact]
    public void After_a_restart_nothing_is_pressed_before_Send_it_and_then_by_the_rules_of_always()
    {
        var id = Fly();
        Restart();
        ToastRules rules = new();
        List<string> told = [];
        TrackerStep? Told(PegasusLook page, int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                var press = Turns(page, 1);
                told.AddRange(rules.Look(Snap(), new(), inFront: false).OfType<ToastChange.Show>().Select(t => t.Toast.Tag));
                if (press is not null) return press;
            }
            return null;
        }
        rules.Look(Snap(), new(), inFront: false);
        SimAgain();
        Log();
        Assert.Null(Told(End(), 90));
        // Pegasus's log was not read while wayPoint was closed: it does not say completed.
        Assert.Equal(new ReportView(false, false, true), Snap().Flight!.Report);
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
        Log(TrackerSign.Completed);
        Assert.Null(Told(End(), 90));
        Assert.Equal(new ReportView(true, false, true), Snap().Flight!.Report);
        Assert.Empty(told);

        Assert.Equal(CommandResult.Ok, _session.SendReport(id, At(_now)));
        Assert.Equal(0, _presses);
        Assert.Equal(TrackerStep.Complete, Turns(End()));
        Assert.Equal(TrackerStep.Submit, Turns(Looks.Summary));
        Log(TrackerSign.ReportSending);
        Assert.Null(Turns(Looks.Empty));
        Assert.Null(Snap().Flight!.Report);
        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_now)));
    }

    /// <summary>Its plugin is refused, or fails at its start: the reminder is told as it is, survives another flight, and is whole once the plugin is back.</summary>
    [Theory]
    [InlineData("refused")]
    [InlineData("failed")]
    [InlineData("gone")]
    public void A_reminder_whose_tracker_is_not_here_is_kept_and_told(string how)
    {
        var id = Fly();
        var was = File.ReadAllText(Kept);
        _plugins = Without(how);
        Restart();
        SimAgain();
        for (var i = 0; i < 90; i++) Second();
        Assert.Equal(was, File.ReadAllText(Kept));
        Assert.Equal((id, "XAMPLE1"), (Snap().UnsentReportFlight, Snap().UnsentReport));
        Assert.Null(Snap().Flight?.Report);
        Assert.Equal(CommandResult.NoFlight, _session.SendReport(id, At(_now)));
        // Another flight leaves the line and the file.
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefOffline), At(++_now)));
        Second();
        Assert.Equal(id, Snap().UnsentReportFlight);
        Assert.Equal(was, File.ReadAllText(Kept));
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(++_now)));
        Assert.Equal(0, _presses);
        _plugins = SimBriefPlugged.QuietWithTracker;
        Restart();
        SimAgain();
        Assert.Equal((id, new ReportView(false, true, true)), (Snap().Flight?.Id, Snap().Flight?.Report));
    }

    [Theory]
    [InlineData("refused", false)]
    [InlineData("failed", false)]
    [InlineData("refused", true)]
    public void Its_sent_ends_a_reminder_whose_tracker_is_not_here(string how, bool held)
    {
        var id = Fly();
        _plugins = Without(how);
        Restart();
        // A file that is held for a moment is tried again on the tick.
        using (held ? File.Open(Kept, FileMode.Open, FileAccess.Read, FileShare.Read) : null)
            Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        Assert.Null(Snap().UnsentReportFlight);
        Assert.Equal(held, File.Exists(Kept));
        Second();
        Assert.False(File.Exists(Kept));
    }
}

/// <summary>A reminder whose tracker is not here or is another one, a file that is not valid, and whom the reminder names.</summary>
public sealed class ReportKeptLaterTests : ReportKeptSetUp
{
    /// <summary>"It's sent" is about the flight the pilot answered for, and the file may hold another one's reminder.</summary>
    [Fact]
    public void Its_sent_for_a_later_flight_leaves_the_reminder_of_the_one_before()
    {
        var first = Fly();
        var was = File.ReadAllText(Kept);
        _plugins = Without("failed");
        Restart();
        Assert.Equal(first, Snap().UnsentReportFlight);
        var later = Fly(_now + 10);
        _now += 5010;
        Assert.NotEqual(first, later);
        Assert.Equal(first, Snap().UnsentReportFlight);
        Assert.Equal(CommandResult.Ok, FlyOn(later));
        Assert.Equal((later, 2), (Snap().UnsentReportFlight, Snap().UnsentReportCount));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(later, At(_now)));
        Assert.Equal(first, Snap().UnsentReportFlight);
        Second();
        Assert.Equal(was, File.ReadAllText(Kept));

        _plugins = SimBriefPlugged.QuietWithTracker;
        Restart();
        Assert.Equal(first, Snap().UnsentReportFlight);
    }

    /// <summary>One that is not valid is nobody's reminder: it stays until the next report takes its place. One that can't be opened may be one, and is read later.</summary>
    [Theory]
    [InlineData("{ not", true)]
    [InlineData("null", true)]
    [InlineData("{}", true)]
    [InlineData("""{"flightId":"example","callsign":"WPT101","left":true}""", false)]
    public void An_invalid_file_does_not_keep_a_later_report_out_and_one_that_is_held_is_not_written_over(string text, bool opens)
    {
        File.WriteAllText(Kept, text);
        _plugins = Without("failed");
        string id;
        using (opens ? null : File.Open(Kept, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Restart();
            id = Fly(_now + 10);
            _now += 5010;
            Assert.Equal(CommandResult.Ok, FlyOn(id));
        }
        Second();
        Assert.Contains(id, File.ReadAllText(Kept));
        Assert.Equal((id, opens ? null : 2), (Snap().UnsentReportFlight, Snap().UnsentReportCount));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        Assert.Equal(opens ? null : "example", Snap().UnsentReportFlight);
        Assert.Equal(!opens, File.Exists(Kept));
    }

    /// <summary>Which of two files it would be nobody can tell, so neither is told or touched.</summary>
    [Fact]
    public void Two_files_without_their_trackers_are_left_alone()
    {
        File.WriteAllText(Kept, "{}");
        File.WriteAllText(Path.Combine(_folder.Path, "other-report.json"), "{}");
        Assert.Null(ReportKeeperFile.For(Without("gone"), _folder.Path, _log.Add));
        Assert.Equal(2, Directory.GetFiles(_folder.Path, "*-report.json").Length);
    }

    internal static PluginRegistry TrackerAnd(params Func<IPlugin>[] others) => Registries.Start([.. others, () => new WayPoint.Plugins.Pegasus.PegasusPlugin()], _ => { }, clock: Registries.Standing);

    internal static PluginRegistry Without(string how)
    {
        var good = new WayPoint.Plugins.Pegasus.PegasusPlugin().Manifest;
        Func<IPlugin>[] its = how switch
        {
            "gone" => [],
            "refused" => [() => Plugins.Whatever.Make(good with { ReportFile = "settings.json" }, _ => null)],
            _ => [() => new Plugins.PressingPegasus { StartFails = true }],
        };
        // The airline too: without it nobody knows how its plans are told, and the pilot is asked for each.
        return Registries.Start([() => new WayPoint.Plugins.Vamsys.VamsysPlugin(), () => new WayPoint.Plugins.SimBrief.SimBriefPlugin(), .. its], _ => { });
    }

    /// <summary>X33: the flight goes on with the tracker that had its report, and another one answers neither for it nor for its reminder.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_a_restart_another_tracker_never_has_the_report(bool both)
    {
        const string Another = Tools.ActiveSky;
        var its = new WayPoint.Plugins.Pegasus.PegasusPlugin().Manifest;
        IPlugin other = Plugins.Whatever.Make(its with
        {
            Id = Another, Name = "Other Tracker", Routes = [], Settings = [], ReportFile = "other-report.json",
            Program = its.Program! with { Process = "OtherExample", Called = "Other", Record = new(RecordBy.UserKey, "Other-Example") },
        }, _ => null);
        // Under the id of a program that is in the flight's flow, for the flow has no other tracker yet.
        var rest = WayPoint.Plugins.BuiltIn.All.Where(make => make().Manifest.Id is not Another).ToList();
        _plugins = Registries.Start([.. rest, () => other], _ => { });
        _session = Open(_store);
        var id = Fly();
        Assert.Equal("pegasus", _session.TrackerId);
        // Then the other one first: whoever asks for "a" tracker gets it.
        _plugins = Registries.Start([() => other, .. rest.Where(make => both || make().Manifest.Id != "pegasus")], _ => { });
        Assert.Equal(Another, _plugins.Filling<IFlightTracker>()[0].Plugin.Id);
        // Whose file it is does not hang on the order yet (one tracker has one).
        _declares = SimBriefPlugged.QuietWithTracker;
        Restart();
        SimAgain();
        Assert.Equal(both ? "pegasus" : null, _session.TrackerId);
        Assert.Equal(both ? "pegasus" : null, _session.TrackerOf(id)?.Of<IFlightTracker>()?.Plugin.Id);
        if (both) return;
        Assert.NotEqual(CommandResult.Ok, _session.SendReport(id, At(_now)));
        Assert.Null(Turns(End(), 90));
        Assert.Equal(0, _presses);
        Assert.True(File.Exists(Kept));
    }

    /// <summary>C3-R1 and C3-R2: the reminder's own tracker is named while it can be opened, and no other flight's or program's.</summary>
    [Fact]
    public void The_reminder_names_the_tracker_of_its_flight_only_while_it_can_be_opened()
    {
        var id = Fly();
        // On the stand the flight's own question has it, and there is no reminder.
        Assert.Null(Snap().UnsentReportTracker);
        Assert.Equal((true, "pegasus", "Pegasus"), _session.TrackerToOpen(id));
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal("pegasus", Snap().UnsentReportTracker);
            Assert.Equal((true, "pegasus", "Pegasus"), _session.TrackerToOpen(id));
            Assert.False(_session.TrackerToOpen("other").Known);
            _plugins.SwitchedOn = p => p.Id != "pegasus";
            Assert.Equal((id, null), (Snap().UnsentReportFlight, Snap().UnsentReportTracker));
            Assert.Null(_session.TrackerToOpen(id).Tracker);
            _plugins.SwitchedOn = _ => true;
            if (i == 0) Restart();
        }
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        Assert.Null(Snap().UnsentReportTracker);
        Assert.False(_session.TrackerToOpen(id).Known);
    }

    /// <summary>The same in the run that flew it: the flight that was put away is still held, and its tracker is not opened after "It's sent".</summary>
    [Fact]
    public void A_flight_put_away_has_a_tracker_to_open_only_by_its_reminder()
    {
        var id = Fly();
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        Assert.True(_session.HoldsFlight(id) && _session.TrackerToOpen(id).Known);
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        Assert.True(_session.HoldsFlight(id));
        Assert.False(_session.TrackerToOpen(id).Known);
    }

    /// <summary>C3-R2: refused, failed or gone, there is nothing to open, and the reminder stands.</summary>
    [Theory]
    [InlineData("refused")]
    [InlineData("failed")]
    [InlineData("gone")]
    public void A_reminder_whose_tracker_is_not_here_names_none(string how)
    {
        var id = Fly();
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        _plugins = Without(how);
        Restart();
        Assert.Equal((id, null), (Snap().UnsentReportFlight, Snap().UnsentReportTracker));
        Assert.Equal((true, null), (_session.TrackerToOpen(id).Known, _session.TrackerToOpen(id).Tracker));
    }
}

/// <summary>No report is sent by a flight not known to have ended as planned, nor pressed again after a restart; and the small file.</summary>
public sealed class ReportKeptRestartTests : ReportKeptSetUp
{
    // The aircraft stands at the destination all along, loaded there since: only where the flight itself ended holds the report back.
    [Theory]
    [InlineData("-20.965000", "-20.765000", "This flight did not end at its planned airport, so wayPoint sends no report. Finish it in Pegasus yourself.")]
    [InlineData("-25.000000", "", "Not known if you landed at your planned airport, so wayPoint sends no report. Finish it in Pegasus yourself.")]
    public void No_way_sends_the_report_of_a_flight_not_known_to_have_ended_as_planned(string was, string now, string why)
    {
        _planned = raw => raw.Replace(was, now);
        var id = Fly();
        if (now.Length > 0) _parked = _parked with { Longitude = double.Parse(now, System.Globalization.CultureInfo.InvariantCulture) };
        void Tried()
        {
            Log(TrackerSign.Completed);
            foreach (var page in new[] { End(), Looks.Summary, End() })
            {
                Assert.Null(Turns(page, 80));
                Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
                Assert.Null(Turns(page, 80));
                var report = Snap().Flight!.Report!;
                Assert.False(report.CanSend);
                // After a restart a page without this flight's line leaves open whether it was sent.
                if (report.MayBeSent) Assert.StartsWith("wayPoint presses nothing, as ", report.Held);
                else Assert.Equal(why, report.Held);
            }
            Assert.Equal(why, Snap().Flight!.Asks.Single(a => a.Id == "completePegasus").Line);
            Assert.Equal(0, _presses);
        }
        Tried();
        for (var i = 0; i < 2; i++)
        {
            Restart();
            SimAgain();
            Assert.Equal(id, Snap().Flight!.Id);
            Tried();
        }
        // The pilot's own press in Pegasus still ends it.
        Log(TrackerSign.ReportSending);
        Assert.Null(Snap().Flight!.Report);
    }

    [Theory]
    [InlineData("-20.765000", "wayPoint presses nothing, as this flight did not end at its planned airport.")]
    [InlineData("", "wayPoint presses nothing, as it doesn't know if you landed at your planned airport.")]
    public void A_report_that_may_be_sent_is_not_also_said_to_be_unsent(string destination, string why)
    {
        _planned = raw => raw.Replace("-20.965000", destination);
        Fly();
        Restart();
        SimAgain();
        // Pegasus shows no flight: it may have been sent while wayPoint was closed.
        Log(TrackerSign.Completed);
        Assert.Null(Turns(Looks.Empty));
        Assert.Equal(new ReportView(false, true, true, why), Snap().Flight!.Report);
        var ask = Snap().Flight!.Asks.Single(a => a.Id == "completePegasus");
        Assert.Equal(("Report not confirmed", "Your report may already be sent. Look in Pegasus before you press anything."), (ask.Title, ask.Line));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public void A_last_place_not_known_to_be_on_the_ground_is_no_end_at_the_planned_airport(bool? grounded)
    {
        var id = Fly();
        Restart(change: f => f.State.Detector.Grounded = grounded);
        SimAgain();
        Log(TrackerSign.Completed);
        Assert.Null(Turns(End()));
        Assert.Equal(grounded == true, Snap().Flight!.Report!.CanSend);
        Assert.Equal(grounded == true ? CommandResult.Ok : CommandResult.ReportYours, _session.SendReport(id, At(_now)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Gone_on_without_the_tracker_its_report_is_never_offered_to_be_sent_and_the_pilot_answers_for_it(bool sent)
    {
        var id = Fly(atTheGate: (its, at) =>
        {
            Assert.Equal(CommandResult.Ok, _session.SkipAsk(its, AskId.TrackerStart, at));
            _session.TrackerArrived(its, new(true, [TrackerSign.TrackingStarted]), at);
        });
        Restart();
        SimAgain();
        Log(TrackerSign.Completed);
        Assert.Null(Turns(End()));
        Assert.Equal(new ReportView(false, false, true), Snap().Flight!.Report);
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
        Assert.Null(Turns(End()));
        Assert.True(_session.TrackerToOpen(id).Known);
        Assert.Equal(CommandResult.Ok, sent ? _session.DoneAsk(id, AskId.TrackerComplete, At(_now)) : _session.SkipAsk(id, AskId.TrackerComplete, At(_now)));
        Assert.Equal((sent ? ReportIs.Sent : ReportIs.None, null), (_store.Load(id)!.State.Report!.Is, Snap().Flight!.Report));
    }

    /// <summary>X9.</summary>
    [Theory]
    [InlineData(FlightMatch.Differs)]
    [InlineData(FlightMatch.Unknown)]
    public void Send_it_after_a_restart_never_presses_on_a_booking_not_matched_to_this_flight(FlightMatch line)
    {
        var id = Fly();
        Restart();
        SimAgain();
        Log(TrackerSign.Completed);
        // The page that is pressed without a line in the same run, too.
        foreach (var page in new[] { End(line), Looks.Completed with { UserLine = line } })
        {
            Assert.Null(Turns(page));
            Assert.False(Snap().Flight!.Report!.CanSend);
            Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
            Assert.Null(Turns(page));
        }
        // It named this flight at the press, and another one or none right after.
        Assert.Null(Turns(End()));
        Assert.Equal(CommandResult.Ok, _session.SendReport(id, At(_now)));
        Assert.Null(Turns(Looks.Completed with { UserLine = line }, 120));
        Assert.Equal(0, _presses);
        Assert.False(Snap().Flight!.Report!.CanSend);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_was_pressed_before_the_restart_is_never_pressed_again(bool submitted)
    {
        var id = Fly();
        Log(TrackerSign.Completed);
        Assert.Equal(TrackerStep.Complete, Turns(End()));
        if (submitted) Assert.Equal(TrackerStep.Submit, Turns(Looks.Summary));
        Restart();
        SimAgain();
        Log(TrackerSign.Completed);
        foreach (var page in new[] { End(), Looks.Summary })
        {
            Assert.Null(Turns(page));
            Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
            Assert.Null(Turns(page));
        }
        Assert.False(Snap().Flight!.Report!.CanSend);
        Assert.Equal(submitted ? 2 : 1, _presses);
    }

    /// <summary>Told as a fact after "Send it": it is at work, or waits for what it says. There is no "no report" while it may be going out.</summary>
    [Theory]
    [InlineData("stopped")]
    [InlineData("submitted, not proven")]
    public void After_Send_it_the_report_says_if_it_is_being_sent(string ends)
    {
        var id = Fly();
        Restart();
        SimAgain();
        Log(TrackerSign.Completed);
        Assert.Null(Turns(End()));
        ReportView Report() => Snap().Flight!.Report!;
        void AtWork(bool submitted = false)
        {
            Assert.Equal(("works", null), (Report().Sends, Report().WaitsFor));
            Assert.Equal(CommandResult.ReportGoes, _session.Done(id, At(_now), without: true));
            if (submitted) Assert.Equal(CommandResult.ReportGoes, _session.SkipAsk(id, AskId.TrackerComplete, At(_now)));
        }
        Assert.Null(Report().Sends);
        Assert.Equal(CommandResult.Ok, _session.SendReport(id, At(_now)));
        Assert.Equal(("waits", "Waiting for Pegasus."), (Report().Sends, Report().WaitsFor));
        // wayPoint's window is minimised: nobody could stop a countdown.
        Second();
        Assert.Null(_session.TrackerTurn(At(_now), TimeSpan.FromSeconds(_now), false, true, End().Told(), _session.TrackerLogNow()));
        Assert.Equal(("waits", "wayPoint needs you: open wayPoint, or press Complete Flight in Pegasus yourself."), (Report().Sends, Report().WaitsFor));
        Assert.Null(Turns(End(), 2));
        AtWork();
        if (ends == "stopped") Assert.Equal(CommandResult.Ok, _session.LeaveTracker(id, Snap().Tracker!.Round));
        else
        {
            Assert.Equal(TrackerStep.Complete, Turns(End()));
            AtWork();
            Assert.Null(Turns(Looks.Summary, 2));
            AtWork();
            Assert.Equal(TrackerStep.Submit, Turns(Looks.Summary));
            AtWork(submitted: true);
            Assert.Null(Turns(Looks.Empty, 60));
        }
        Assert.Equal((null, false, ends != "stopped"), (Report().Sends, Report().CanSend, Report().MayBeSent));
        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_now), without: true));
    }

    /// <summary>"Fly on from here" ends the flight at any time. Its reminder knows if Submit was pressed, also after a restart.</summary>
    [Theory]
    [InlineData("counting", "notSent")]
    [InlineData("submitted", "maybe")]
    [InlineData("taken back", "notSent")]
    public void Flying_on_while_the_report_is_sent_leaves_a_reminder_that_knows_of_Submit(string at, string stands)
    {
        var id = Fly();
        Log(TrackerSign.Completed);
        Assert.Null(Turns(End(), 2));
        if (at != "counting") Assert.Equal((TrackerStep.Complete, TrackerStep.Submit), (Turns(End()), Turns(Looks.Summary)));
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        if (at != "counting") Assert.Equal(("goes", CommandResult.ReportGoes), (Snap().UnsentReportStands, _session.Done(id, At(_now), without: true)));
        if (at == "taken back") _session.TrackerAnswered(id, TrackerStep.Submit, new(PressResult.NotPressed), TimeSpan.FromSeconds(_now));
        else if (at == "submitted") for (var i = 0; i < 61; i++) Second();
        Assert.Equal((id, stands), (Snap().UnsentReportFlight, Snap().UnsentReportStands));
        Assert.Null(Turns(End()));
        Restart();
        Assert.Equal((id, stands), (Snap().UnsentReportFlight, Snap().UnsentReportStands));
        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_now), without: true));
        Assert.Null(Snap().UnsentReportStands);
    }

    [Fact]
    public void In_the_same_run_Send_it_leaves_what_is_under_way_and_ends_with_Leave_it_to_me()
    {
        var id = Fly();
        Log(TrackerSign.Completed);
        Assert.Null(Turns(End(), 2));
        var round = Snap().Tracker!.Round;
        Assert.Equal(new ReportView(true, false, false, Sends: "works"), Snap().Flight!.Report);
        Assert.Equal(CommandResult.NoFlight, _session.SendReport("other", At(_now)));
        Assert.Equal(CommandResult.Ok, _session.SendReport(id, At(_now)));
        Assert.Equal((round, 0), (Snap().Tracker!.Round, _presses));
        Assert.Equal(CommandResult.Ok, _session.LeaveTracker(id, round));
        Assert.False(Snap().Flight!.Report!.CanSend);
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
        Assert.Null(Turns(End()));
    }

    [Fact]
    public void Without_the_handling_the_question_comes_and_the_pilot_sends_it()
    {
        _setup = _setup with { HandleTracker = false };
        var id = Fly();
        // Its log can't be read, or was not yet: it may be sent.
        Assert.Equal(new ReportView(false, true, false), Snap().Flight!.Report);
        Log();
        Assert.Equal(new ReportView(false, false, false), Snap().Flight!.Report);
        Assert.Equal(CommandResult.ReportOpen, _session.Done(id, At(_now)));
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
        Restart();
        Assert.Equal(new ReportView(false, true, true), Snap().Flight!.Report);
    }

    [Fact]
    public void A_flight_that_can_not_be_followed_leaves_the_reminder()
    {
        var id = Fly();
        // A later flight is held after the restart.
        _session.Shutdown(At(_now));
        _store.Save(new FlightBatch(new StoredFlight
        {
            Id = "later", Status = FlightStatus.Completed, Source = "real", StartedAt = At(6000), EndedAt = At(7000), LastSavedAt = At(7000),
        }, [], [], []));
        Restart();
        Assert.Null(Snap().Flight);
        Assert.Equal(id, Snap().UnsentReportFlight);
    }

    [Theory]
    [InlineData(6, true)]
    [InlineData(8, false)]
    public void A_flight_that_ended_over_seven_days_ago_brings_the_reminder_and_no_question(int days, bool asks)
    {
        var id = Fly();
        Restart(TimeSpan.FromDays(days));
        Assert.Equal(asks ? id : null, Snap().Flight?.Id);
        Assert.Equal(asks ? null : id, Snap().UnsentReportFlight);
    }

    [Fact]
    public void The_flight_that_is_held_unfinished_gets_no_reminder_that_would_outlive_its_report()
    {
        string? id = null;
        foreach (var signal in Example().Signals().TakeWhile(s => s.At < At(1500)))
        {
            _session.Handle(signal);
            if (signal is not SimSampled sampled) continue;
            _session.Tick(sampled.At);
            if (id is not null || sampled.At < At(2)) continue;
            Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), sampled.At));
            id = _session.FlightId!;
        }
        // Its end reached the small file and not the flight file.
        _session.Shutdown(At(1500));
        File.WriteAllText(Kept, $$"""{"flightId":"{{id}}","callsign":"WPT101","left":false}""");
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = Open(_store);
        Assert.Equal(id, _session.FlightId);
        Assert.NotEqual(FlightStatus.Completed, Snap().Flight!.Status);
        Assert.Null(Snap().UnsentReport);
        _session.Tick(At(1600));
        Assert.False(File.Exists(Kept));
    }

    [Fact]
    public void A_flight_begun_before_the_file_opened_is_kept_and_the_report_is_only_a_reminder()
    {
        var id = Fly();
        _session.Shutdown(At(_now));
        _store.Dispose();
        var locked = true;
        using var late = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "locked") : FlightStore.Open(_folder.Db));
        _session = Open(late);
        for (var i = 0; i < 40; i++)
        {
            if (i == 20) locked = false;
            _session.Handle(new SimSampled(At(++_now), _parked with { EnginesRunning = [true, true, null, null], GroundSpeedKt = 10, Longitude = _parked.Longitude + i * 0.0001 }));
            _session.Tick(At(_now));
        }
        Assert.NotEqual(id, _session.FlightId);
        Assert.True(Snap().Flight!.Active);
        Assert.Equal(id, Snap().UnsentReportFlight);
    }

    [Fact]
    public void A_flight_file_that_opens_late_brings_the_question_and_the_small_file_is_kept_until_then()
    {
        var id = Fly();
        _session.Shutdown(At(_now));
        _store.Dispose();
        var locked = true;
        using var late = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "locked") : FlightStore.Open(_folder.Db));
        _session = Open(late);
        for (var i = 0; i < 30; i++) Second();
        Assert.True(File.Exists(Kept));
        locked = false;
        for (var i = 0; i < 30; i++) Second();
        Assert.Equal((id, true), (Snap().Flight?.Id, Snap().Flight?.Report?.AfterRestart));
    }

    [Theory]
    [InlineData("not json", null)]
    [InlineData("""{"flightId":"","callsign":"WPT101","left":true}""", null)]
    [InlineData("""{"flightId":"example","callsign":"WPT101 <b>","left":true}""", "")]
    [InlineData("""{"flightId":"example","callsign":null,"left":true}""", "")]
    [InlineData("""{"flightId":"example","callsign":"WPT101","left":true}""", "WPT101")]
    [InlineData("""{"flightId":"example","callsign":"WPT101","left":true,"older":"none"}""", "WPT101")]
    [InlineData("""{"flightId":"example","callsign":"WPT101","left":true,"older":[{"flightId":7},null,{"flightId":"example"},{"flightId":"older","callsign":"WPT102"}]}""", "WPT101,WPT102")]
    [InlineData("""{"flightId":7,"older":[{"flightId":"older","callsign":"WPT102"}]}""", "WPT102")]
    public void The_small_file_is_not_trusted(string text, string? callsigns)
    {
        File.WriteAllText(Kept, text);
        Assert.Equal(callsigns, Keeper().Load() is { Count: > 0 } kept ? string.Join(',', kept.Select(k => k.Callsign)) : null);
        Assert.DoesNotContain(_log, l => l.Contains(_folder.Path, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_small_file_that_can_not_be_written_is_said_once_and_tried_again()
    {
        var keeper = Keeper();
        ReportKept[] kept = [new("example", "WPT101", true) { Tracker = "pegasus" }, new("older", "WPT101", true, true, At(1)) { Tracker = "pegasus" }];
        Assert.Empty(keeper.Load());
        Directory.CreateDirectory(Kept + ".tmp");
        Assert.False(keeper.Save(kept));
        Assert.False(keeper.Save(kept));
        Assert.Single(_log);
        Directory.Delete(Kept + ".tmp");
        Assert.True(keeper.Save(kept));
        Assert.Equal(kept, Keeper().Load());
        // What a version before 1.0.19 reads of it.
        Assert.StartsWith("""{"flightId":"example","callsign":"WPT101","left":true""", File.ReadAllText(Kept));
    }
}
