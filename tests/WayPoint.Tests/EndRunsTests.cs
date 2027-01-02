using System.Text.RegularExpressions;
using WayPoint.Core.Lock;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A flight to its stand, and the seconds there with the tracker and the client looked at.</summary>
public abstract class EndRunsSetUp : IDisposable
{
    protected static readonly ClientState Connected = new ClientState.Connected("XAMPLE1", "XTWN");

    private protected readonly TempFolder _folder = new();
    protected SetupSettings _setup;
    protected FlightStore _store;
    protected FlightSession _session;
    protected readonly List<string> _acts = [];
    protected DateTimeOffset _now;
    protected SimSample _last = null!;
    protected ClientState _client = Connected;

    protected EndRunsSetUp()
    {
        _store = QuickStore.Open(_folder.Db);
        _setup = Plans.Setup with
        {
            Tools = Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), Member = MemberId.Parse(NetFacts.Cid),
            HandleTracker = true, SubmitReport = true, ConnectForMe = true,
        };
        _session = Open();
    }

    protected FlightSession Open()
    {
        var clock = new ManualClock();
        if (_now != default) clock.SetWall(_now);
        return new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup,
            reports: ReportKeeperFile.For(BuiltIns(), _folder.Path, _ => { }), clock: clock, plugins: BuiltIns());
    }

    protected void Restart()
    {
        _session.Shutdown(_now);
        _store.Dispose();
        _store = QuickStore.Open(_folder.Db);
        _session = Open();
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    protected Snapshot Now
    {
        get
        {
            var now = _session.Snapshot(_now);
            // What the updater and the reset read, and what the session itself says.
            Assert.True(now.FlightOpen == (_session.FlightUnderWay || now.Finishing));
            return now;
        }
    }
    protected string Id => _session.FlightId!;
    protected void Log(params TrackerSign[] signs) => _session.TrackerArrived(Id, new(true, signs), _now);

    /// <summary>From XEXA towards XEXB, 873 NM away, to its stand.</summary>
    /// <param name="trackedLate">The tracker began only in the air, so the report is the pilot's.</param>
    protected void Fly(string name, bool trackedLate = false, string scenario = Tools.VamsysVatsim, Action? inTheAir = null, Action? atTheGate = null)
    {
        var tracked = !trackedLate;
        foreach (var signal in Flown.Fixture(name + ".jsonl").Signals().TakeWhile(s => s is not SimClosed))
        {
            _now = signal.At;
            _session.Handle(signal);
            _session.Tick(_now);
            if (signal is not SimSampled read) continue;
            _last = read.Sample;
            if (_session.FlightId is null || Now.Flight!.Start is null)
            {
                Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(scenario), _now));
                var got = Plans.Read("vamsys.json", SimBriefAddress.StaticId(Id));
                // The file keeps the text: after a restart its destination is read from there.
                _session.PlanArrived(_session.PlanRead(Id, ReadReason.MadeThePlan).Ticket!, got with { Raw = got.Raw.Replace("-20.965000", "-7.226111"), Plan = got.Plan with
                {
                    MadeAt = _now.AddSeconds(30), Callsign = "XAMPLE1", Origin = got.Plan.Origin with { Icao = "XEXA", Lat = -35, Lon = -25 }, Destination = got.Plan.Destination with { Icao = "XEXB", Lat = -35, Lon = -7.226111 },
                } }, _now);
                Assert.NotNull(Now.Flight!.Plan);
                atTheGate?.Invoke();
                Log(tracked ? [TrackerSign.TrackingStarted] : []);
            }
            else if (!tracked && read.Sample.OnGround == false)
            {
                Log();
                Log(TrackerSign.TrackingStarted, TrackerSign.Flying);
                tracked = true;
            }
            if (read.Sample.OnGround == false) inTheAir?.Invoke();
        }
        Log(TrackerSign.Flying, TrackerSign.Completed);
    }

    /// <summary>Seconds at the stand, with the tracker and the client looked at in each. Whenever something waits for the pilot, the page asks.</summary>
    protected void Stand(int seconds, TrackerLook look)
    {
        Look(seconds, look);
        Assert.True(!_session.EndWaits || Now.Flight is { StaysOpen: not null } or { Report: not null });
    }

    protected void Look(int seconds, TrackerLook look)
    {
        for (var i = 0; i < seconds; i++)
        {
            _now = _now.AddSeconds(1);
            if (_session.SimLinked) _session.Handle(new SimSampled(_now, _last));
            _session.Tick(_now);
            var at = _now - T0;
            if (_session.TrackerTurn(_now, at, true, true, look, _session.TrackerLogNow()) is { } press)
            {
                _session.TrackerAnswered(press.FlightId, press.Step, new(PressResult.Pressed), at);
                _acts.Add(press.Step.ToString());
                return;
            }
            if (_session.ClientTurn(_now, at, true, _client) is not { } command) continue;
            _session.ClientAnswered(command.FlightId, command.Command.Connect, ClientAnswer.Taken);
            _acts.Add(command.Command.Connect ? "Connect" : "Disconnect");
            _client = new ClientState.Disconnected();
        }
    }

    protected static TrackerLook AtItsEnd => (Looks.Look(complete: ControlState.Enabled, cancels: 1, steps: 4, line: FlightMatch.Same) with { MayEnd = true }).Told();
}

/// <summary>Whoever acts at the end of a flight goes by how it ended and by what became of its report.</summary>
public sealed class EndRunsTests : EndRunsSetUp
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(false, Tools.SimBriefVatsim)]
    [InlineData(true, Tools.SimBriefVatsim)]
    public void Back_at_the_departure_nothing_of_the_end_runs_before_End_this_flight(bool endedAfterMsfs, string scenario = Tools.VamsysVatsim)
    {
        Fly("returned-flight", scenario: scenario);
        Stand(60, AtItsEnd);
        var id = Id;
        Assert.Empty(_acts);
        Assert.False(Now.Flight!.DisconnectsOnNext);
        Assert.NotEqual(CommandResult.Ok, _session.SkipAsk(id, AskId.TrackerComplete, _now));
        Assert.NotEqual(CommandResult.Ok, _session.SkipAsk(id, AskId.Disconnect, _now));
        Assert.Equal(CommandResult.NotCompleted, _session.Done(id, _now));
        Assert.Equal(CommandResult.NotCompleted, _session.FlyOn(id, true, _now, default, _client).Result);
        Assert.True(_session.FlightUnderWay);
        Assert.Equal((false, null), (_session.NothingRecorded, _session.TakeCompleted()));
        Assert.True(OpenAsks.Count(Now) > 0);
        Assert.True(_session.EndWaits);

        if (endedAfterMsfs)
        {
            _session.Handle(new SimClosed(_now));
            Stand(5, AtItsEnd);
            Assert.True(_session.EndWaits);
        }
        Assert.Equal(CommandResult.Ok, _session.End(id, _now));
        if (!endedAfterMsfs) _session.Handle(new SimClosed(_now));
        Assert.Empty(_acts);
        Assert.Equal("XAMPLE1", Now.StillConnected);
        Assert.Equal((false, false), (_session.EndWaits, _session.OffBlocksUnfinished()));
        // Nobody said what became of its report, so its tracker is held back for a while.
        Assert.Null(_session.ReportSettled);
        Assert.NotNull(_session.TakeCompleted());
        Assert.True(_session.NothingRecorded);
        if (!Tools.Airline(scenario)) return;
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, _now));
        Assert.Equal((ProgramId.Pegasus, ReportIs.Sent), (_session.ReportSettled!.Value.Tracker, _session.ReportSettled.Value.Report.Is));
    }

    [Fact]
    public void Ended_while_its_report_may_be_sent_the_report_is_not_settled()
    {
        Fly("returned-flight");
        Log(TrackerSign.ReportSending);
        Stand(5, new PegasusLook(WindowReach.CantRead).Told());
        var id = Id;
        Assert.Equal(CommandResult.Ok, _session.End(id, _now));
        Assert.Equal(ReportIs.MayBeSent, _store.Load(id)!.State.Report!.Is);
        Assert.Null(_session.ReportSettled);
    }

    [Fact]
    public void Gone_on_without_the_tracker_a_flight_it_tracked_is_asked_about_and_nothing_is_pressed()
    {
        Fly("returned-flight-second", atTheGate: () =>
        {
            string Said() => string.Join(" ", Now.Flight!.Asks.Select(a => a.Line));
            foreach (var later in new[] { TimeSpan.Zero, TrackerRules.RunWait })
            {
                Assert.DoesNotContain("Pegasus is not running.", Said());
                Assert.Null(_session.TrackerTurn(_now, _now - T0 + later, true, false, new PegasusLook(WindowReach.NotRunning).Told(), _session.TrackerLogNow()));
            }
            Assert.Contains("Pegasus is not running.", Said());
            Assert.Contains(Now.Steps!, s => s is { Step: StepId.TrackerRefresh, Why: StepWhy.NotSeen } && s.Outs.SequenceEqual([StepOut.StartNow, StepOut.StartMyself, StepOut.GoOnWithoutTracker]));
            Assert.Equal(CommandResult.Ok, _session.SkipAsk(Id, AskId.TrackerRefresh, _now));
            // Said once for the tracker: its start is not asked for again.
            Assert.Equal(["skipped", "skipped"], Now.Flight!.Asks.Where(a => a.Id is "refreshPegasus" or "startPegasus").Select(a => a.State));
        });
        Look(60, AtItsEnd);
        Assert.DoesNotContain("Complete", _acts);
        Assert.DoesNotContain("Submit", _acts);
        var ask = Now.Flight!.Asks.Single(a => a.Id == "completePegasus");
        Assert.Equal(("current", "wayPoint needs you: press Complete Flight, then Submit in Pegasus."), (ask.State, ask.Line));
    }

    [Fact]
    public void A_flight_that_arrived_as_planned_runs_every_step_of_its_end()
    {
        Fly("returned-flight-second");
        var parked = Now.Flight!;
        Assert.Equal((FlightStatus.Completed, true), (parked.Status, parked.EndOpen));
        Assert.NotNull(_session.TakeCompleted());
        Assert.False(_session.EndWaits);
        Stand(60, AtItsEnd);
        // The client does not wait for the report.
        if (!_acts.Contains("Complete")) Stand(60, AtItsEnd);
        Stand(30, Looks.Summary.Told());
        Assert.Equal(["Complete", "Disconnect", "Submit"], _acts.Order());
        Log(TrackerSign.ReportSending);
        Stand(10, Looks.Empty.Told());
        Assert.Equal((ReportIs.Sent, true), (_store.Load(Id)!.State.Report!.Is, _session.TrackerReportProven));
        Assert.Equal((false, false, true), (_session.EndWaits, _session.OffBlocksUnfinished(), _session.NothingRecorded));
        Assert.False(Now.Flight!.EndOpen);
        Assert.Equal(CommandResult.Ok, _session.Done(Id, _now));
        Assert.False(_session.FlightUnderWay);
    }

    [Fact]
    public void Without_an_airline_a_flight_that_arrived_is_disconnected_and_holds_no_program()
    {
        Fly("returned-flight-second", scenario: Tools.SimBriefVatsim);
        Assert.Equal((FlightStatus.Completed, false), (Now.Flight!.Status, _session.EndWaits));
        Stand(60, AtItsEnd);
        Assert.Equal(["Disconnect"], _acts);
        _session.Handle(new SimClosed(_now));
        Assert.Equal((false, false), (_session.EndWaits, _session.OffBlocksUnfinished()));
        Assert.Equal(CommandResult.Ok, _session.Done(Id, _now));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void An_emergency_ends_with_the_flight_or_two_minutes_at_another_stand_and_nothing_of_the_end_runs_in_it(bool elsewhere)
    {
        Fly(elsewhere ? "returned-flight" : "returned-flight-second", inTheAir: () => _session.Emergency(Id, true, _now));
        Assert.Equal(elsewhere ? FlightStatus.Open : FlightStatus.Completed, Now.Flight!.Status);
        var held = 0;
        for (; _session.EmergencyOn; held++)
        {
            Assert.True(held < 125, "it never ends");
            Assert.True(_session.EndWaits);
            Assert.False(_session.TrackerWants(_now, _now - T0));
            Assert.False(Now.Flight!.DisconnectsOnNext);
            Look(1, AtItsEnd);
            Assert.Empty(_acts);
        }
        Assert.Equal(elsewhere, held > 0);
        Assert.False(Now.Flight!.Quiet);
        Assert.Equal(CommandResult.NoEmergency, _session.Emergency(Id, true, _now));
        Look(60, AtItsEnd);
        if (elsewhere)
        {
            Assert.Empty(_acts);
            Assert.NotNull(Now.Flight!.StaysOpen);
            return;
        }
        if (!_acts.Contains("Complete")) Look(60, AtItsEnd);
        Look(30, Looks.Summary.Told());
        Assert.Equal(["Complete", "Disconnect", "Submit"], _acts.Order());
    }

    /// <summary>Only its tracker waits for the report, and that by its own word.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MSFS_closed_before_the_report_is_sent_holds_no_program_after_a_flight_that_arrived(bool takenBack)
    {
        Fly("returned-flight-second");
        Stand(3, AtItsEnd);
        _session.Handle(new SimClosed(_now));
        if (takenBack) _session.ClosingSeen(new("countdown", 1, 30, []));
        Stand(3, AtItsEnd);
        Assert.Equal((ReportIs.NotSent, false, false), (_store.Load(Id)!.State.Report!.Is, _session.EndWaits, _session.OffBlocksUnfinished()));
        Assert.Null(_session.ReportSettled);
        Assert.DoesNotContain("Complete", _acts);
    }

    [Fact]
    public void The_pilots_own_Stop_is_known_on_the_ask_and_another_end_is_not_taken_for_it()
    {
        Fly("returned-flight-second");
        Stand(5, AtItsEnd);
        AskView Disconnect() => Now.Flight!.Asks.Single(a => a.Id == AskIds.Shown(AskId.Disconnect));
        Assert.False(Disconnect().StoppedByPilot);
        Assert.Equal(CommandResult.Ok, _session.StopClient(Id, Disconnect().Countdown!.Round, _now));
        Assert.Equal(("stopped", true), (Disconnect().Activity!.At, Disconnect().StoppedByPilot));
    }

    [Theory]
    [InlineData("It's sent")]
    [InlineData("No report")]
    [InlineData("sent by hand")]
    [InlineData("may be sent")]
    [InlineData("sent by hand, and still in the window")]
    public void An_end_in_doubt_runs_once_the_pilot_answered(string what)
    {
        Fly("returned-flight-second", trackedLate: true);
        Stand(60, AtItsEnd);
        Assert.Empty(_acts);
        Assert.True(_session.EndWaits);
        if (what is "It's sent") Assert.Equal(CommandResult.Ok, _session.DoneAsk(Id, AskId.TrackerComplete, _now));
        if (what is "No report") Assert.Equal(CommandResult.Ok, _session.SkipAsk(Id, AskId.TrackerComplete, _now));
        var byHand = what is not ("It's sent" or "No report");
        if (byHand) Log(TrackerSign.ReportSending);
        if (what.EndsWith("window", StringComparison.Ordinal))
        {
            // The log's line has nothing against it for a while, so the client goes; what is closed later waits.
            for (var i = 0; i < 2; i++) Stand(60, AtItsEnd);
            Assert.True(_session.EndWaits);
            Assert.Equal(CommandResult.Ok, _session.DoneAsk(Id, AskId.TrackerComplete, _now));
            Assert.Equal((false, true), (_session.EndWaits, _session.ReportSettled is not null));
        }
        Stand(60, (what == "may be sent" ? new PegasusLook(WindowReach.CantRead) : Looks.Empty).Told());
        Assert.Equal(["Disconnect"], _acts);
        // What the log alone says holds its tracker back until that is proven.
        Assert.Equal((false, !byHand), (_session.EndWaits, _session.ReportSettled is not null));
    }

    /// <summary>Who may ask whether a flight is finished by its stored status, and how often. What acts at the end asks <c>FlightSession.EndRuns.cs</c>.</summary>
    [Fact]
    public void Nobody_new_reads_the_stored_status()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "WayPoint.Core"))) root = Path.GetDirectoryName(root)!;
        var files = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)).ToList();
        var found = files.Select(f => (Name: Path.GetFileName(f), Reads: Regex.Count(Regex.Replace(File.ReadAllText(f), @"//.*", ""), Path.GetFileName(f).StartsWith("FlightSession", StringComparison.Ordinal) ? @"FlightStatus\.Completed|\bFinished\b" : @"FlightStatus\.Completed")))
            .Where(f => f.Reads > 0).OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => $"{f.Name} {f.Reads}");
        Assert.Equal(Allowed, found);
        Assert.Equal(OnTheStand, files.SelectMany(f => Askers(File.ReadAllLines(f)).Select(member => $"{Path.GetFileName(f)} {member}")).Distinct().Order(StringComparer.Ordinal));
    }

    /// <summary>The members that ask whether a flight stands at its end: of the recording, of the page's view, or as a fact they were given.</summary>
    private static IEnumerable<string> Askers(string[] lines)
    {
        var member = "";
        foreach (var line in lines)
        {
            if (Regex.Match(line, @"^    (?:public|private|internal|protected)\b(?:[^=({]|\([^)]*\)\??\s)*?\b(?!static\b)(\w+)\s*(?:[(={]|$)") is { Success: true } its) member = its.Groups[1].Value;
            if (member != "" && Regex.IsMatch(Regex.Replace(line, "//.*", ""), @"(?<!AskIds\.|plan\.|FlightStage\.|MomentName\.|bool |PlanEffects )\bOnStand\b(?! = |:)|(?<!bool )\bRecordingOver\(")) yield return member;
        }
    }

    private static readonly string[] OnTheStand =
    [
        "ClientHandling.cs Ready", "FlightSession.Airline.cs JudgeOnStand", "FlightSession.Client.cs ToDisconnect",
        "FlightSession.EndKept.cs EndLeft", "FlightSession.EndKept.cs KeepApps", "FlightSession.EndKept.cs KeepOnStand", "FlightSession.EndKept.cs KeepRuns", "FlightSession.EndKept.cs LeaveStand", "FlightSession.EndKept.cs SeeClientOff", "FlightSession.EndKept.cs StampStand",
        "FlightSession.EndOver.cs IsOver", "FlightSession.EndOver.cs SeeOver", "FlightSession.EndRuns.cs EndRuns", "FlightSession.EndRuns.cs EndWaits", "FlightSession.EndRuns.cs Finished",
        "FlightSession.EndRuns.cs OnStand", "FlightSession.EndRuns.cs ReportSettled", "FlightSession.Network.cs JudgeDisconnect", "FlightSession.Network.cs NetworkRequest",
        "FlightSession.ParkedDisconnect.cs HasEnded", "FlightSession.ParkedDisconnect.cs SayDisconnect", "FlightSession.Plan.cs Answer", "FlightSession.Report.cs OpenReport",
        "FlightSession.Report.cs SeeReport", "FlightSession.Tracker.cs Facts", "FlightSession.Tracker.cs MarkTracked", "FlightSession.cs HoldsOpen", "FlightSession.cs Sampled", "FlightSession.cs View", "OpenAsks.cs ForPilot", "OpenAsks.cs OfFlight",
        "TrackerHandling.cs LeftToDo", "TrackerHandling.cs OnStandStillFits", "TrackerHandling.cs PilotsReport", "TrackerHandling.cs ReportHeld", "TrackerHandling.cs Step", "TrackerHandling.cs Wants",
    ];

    private static readonly string[] Allowed =
    [
        "EndJudge.cs 2", "FlightSession.Airline.cs 2", "FlightSession.Away.cs 4", "FlightSession.Backup.cs 1", "FlightSession.Book.cs 1", "FlightSession.Brief.cs 2", "FlightSession.Client.cs 1",
        "FlightSession.End.cs 7", "FlightSession.EndQuestion.cs 1", "FlightSession.EndRuns.cs 3", "FlightSession.Found.cs 1", "FlightSession.Network.cs 2", "FlightSession.RealWorld.cs 1", "FlightSession.Steps.cs 1",
        "FlightSession.Weather.cs 1", "FlightSession.cs 21", "FlightStore.cs 1", "HistoryFlights.cs 1", "KeepAwakeRule.cs 1", "Snapshot.cs 2",
    ];
}
