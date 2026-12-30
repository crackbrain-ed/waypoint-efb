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

/// <summary>Whoever acts at the end of a flight goes by how it ended and by what became of its report.</summary>
public sealed class EndRunsTests : IDisposable
{
    private static readonly ClientState Connected = new ClientState.Connected("XAMPLE1", "XTWN");

    private readonly TempFolder _folder = new();
    private readonly FlightStore _store;
    private readonly FlightSession _session;
    private readonly List<string> _acts = [];
    private DateTimeOffset _now;
    private SimSample _last = null!;
    private ClientState _client = Connected;

    public EndRunsTests()
    {
        _store = QuickStore.Open(_folder.Db);
        var setup = Plans.Setup with
        {
            Tools = Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), Member = MemberId.Parse(NetFacts.Cid),
            HandleTracker = true, SubmitReport = true, ConnectForMe = true,
        };
        _session = new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => setup, plugins: BuiltIns());
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private Snapshot Now => _session.Snapshot(_now);
    private string Id => _session.FlightId!;
    private void Log(params TrackerSign[] signs) => _session.TrackerArrived(Id, new(true, signs), _now);

    /// <summary>From XEXA towards XEXB, 873 NM away, to its stand.</summary>
    /// <param name="trackedLate">The tracker began only in the air, so the report is the pilot's.</param>
    private void Fly(string name, bool trackedLate = false)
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
                Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysVatsim), _now));
                var got = Plans.Read("vamsys.json", SimBriefAddress.StaticId(Id));
                _session.PlanArrived(_session.PlanRead(Id, ReadReason.MadeThePlan).Ticket!, got with { Plan = got.Plan with
                {
                    MadeAt = _now.AddSeconds(30), Callsign = "XAMPLE1", Origin = got.Plan.Origin with { Icao = "XEXA", Lat = -35, Lon = -25 }, Destination = got.Plan.Destination with { Icao = "XEXB", Lat = -35, Lon = -7.226111 },
                } }, _now);
                Assert.NotNull(Now.Flight!.Plan);
                Log(tracked ? [TrackerSign.TrackingStarted] : []);
            }
            else if (!tracked && read.Sample.OnGround == false)
            {
                Log();
                Log(TrackerSign.TrackingStarted, TrackerSign.Flying);
                tracked = true;
            }
        }
        Log(TrackerSign.Flying, TrackerSign.Completed);
    }

    /// <summary>Seconds at the stand, with the tracker and the client looked at in each.</summary>
    private void Stand(int seconds, TrackerLook look)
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

    private static TrackerLook AtItsEnd => (Looks.Look(complete: ControlState.Enabled, cancels: 1, steps: 4, line: FlightMatch.Same) with { MayEnd = true }).Told();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Back_at_the_departure_nothing_of_the_end_runs_before_End_this_flight(bool endedAfterMsfs)
    {
        Fly("returned-flight");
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
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, _now));
        Assert.NotNull(_session.ReportSettled);
    }

    [Fact]
    public void A_flight_that_arrived_as_planned_runs_every_step_of_its_end()
    {
        Fly("returned-flight-second");
        var parked = Now.Flight!;
        Assert.Equal(FlightStatus.Completed, parked.Status);
        Assert.NotNull(_session.TakeCompleted());
        Assert.True(_session.EndWaits);
        Stand(60, AtItsEnd);
        // The client does not wait for the report.
        if (!_acts.Contains("Complete")) Stand(60, AtItsEnd);
        Stand(30, Looks.Summary.Told());
        Assert.Equal(["Complete", "Disconnect", "Submit"], _acts.Order());
        // Its own press is no question to the pilot.
        Assert.False(_session.EndWaits);
        Log(TrackerSign.ReportSending);
        Stand(10, Looks.Empty.Told());
        Assert.Equal((ReportIs.Sent, true), (_store.Load(Id)!.State.Report!.Is, _session.TrackerReportProven));
        Assert.Equal((false, false, true), (_session.EndWaits, _session.OffBlocksUnfinished(), _session.NothingRecorded));
        Assert.Equal(CommandResult.Ok, _session.Done(Id, _now));
        Assert.False(_session.FlightUnderWay);
    }

    [Theory]
    [InlineData("It's sent")]
    [InlineData("No report")]
    [InlineData("sent by hand")]
    [InlineData("may be sent")]
    public void An_end_in_doubt_runs_once_the_pilot_answered(string what)
    {
        Fly("returned-flight-second", trackedLate: true);
        Stand(60, AtItsEnd);
        Assert.Empty(_acts);
        Assert.True(_session.EndWaits);
        if (what is "It's sent") Assert.Equal(CommandResult.Ok, _session.DoneAsk(Id, AskId.TrackerComplete, _now));
        if (what is "No report") Assert.Equal(CommandResult.Ok, _session.SkipAsk(Id, AskId.TrackerComplete, _now));
        if (what is "sent by hand" or "may be sent") Log(TrackerSign.ReportSending);
        Stand(60, (what == "may be sent" ? new PegasusLook(WindowReach.CantRead) : Looks.Empty).Told());
        var answered = what is "It's sent" or "No report";
        Assert.Equal(answered ? ["Disconnect"] : [], _acts);
        Assert.Equal((!answered, answered), (_session.EndWaits, _session.ReportSettled is not null));
        if (answered) return;
        Assert.Equal(CommandResult.Ok, _session.FlyOn(Id, false, _now, default, _client).Result);
        Assert.False(_session.EndWaits);
        Assert.Null(_session.ReportSettled);
    }

    /// <summary>Who may ask whether a flight is finished by its stored status, and how often. What acts at the end asks <c>FlightSession.EndRuns.cs</c>.</summary>
    [Fact]
    public void Nobody_new_reads_the_stored_status()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "WayPoint.Core"))) root = Path.GetDirectoryName(root)!;
        var found = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .Select(f => (Name: Path.GetFileName(f), Reads: Regex.Count(Regex.Replace(File.ReadAllText(f), @"//.*", ""), Path.GetFileName(f).StartsWith("FlightSession", StringComparison.Ordinal) ? @"FlightStatus\.Completed|\bFinished\b" : @"FlightStatus\.Completed")))
            .Where(f => f.Reads > 0).OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => $"{f.Name} {f.Reads}");
        Assert.Equal(Allowed, found);
    }

    private static readonly string[] Allowed =
    [
        "EndJudge.cs 1", "FlightSession.Airline.cs 3", "FlightSession.Away.cs 4", "FlightSession.Backup.cs 1",
        "FlightSession.Book.cs 1", "FlightSession.Brief.cs 2", "FlightSession.Client.cs 1", "FlightSession.Debrief.cs 1",
        "FlightSession.End.cs 7", "FlightSession.EndRuns.cs 3", "FlightSession.Found.cs 1", "FlightSession.Network.cs 2",
        "FlightSession.RealWorld.cs 2", "FlightSession.Steps.cs 1", "FlightSession.Weather.cs 1", "FlightSession.cs 20",
        "FlightStore.cs 1", "HistoryFlights.cs 1", "KeepAwakeRule.cs 1", "Snapshot.cs 1",
    ];
}
