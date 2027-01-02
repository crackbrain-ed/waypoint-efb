using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Tests.Net;
using static WayPoint.Tests.Looks;
using static WayPoint.Tests.StageSnapshotTests;

namespace WayPoint.Tests;

/// <summary>Every line of an ask: one that names what to press or to do is told once and counted, one where wayPoint goes on is neither.</summary>
public sealed class WhoseAskTests
{
    private const string Id = "0123456789abcdef0123";
    private static readonly DateTimeOffset T0 = Support.At(0);

    private static void Tells(bool pilots, Snapshot s, AskView ask, string line)
    {
        Snapshot With(params AskView[] asks) => s with { Sim = s.Sim with { State = SimState.Running }, Found = null, Flight = s.Flight! with { Asks = asks } };
        var asked = With(ask with { State = "current" });
        ToastRules rules = new();
        rules.Look(With(), new(), inFront: false);
        var told = Enumerable.Range(0, 2).Sum(_ => rules.Look(asked, new(), inFront: false).Count(c => c is ToastChange.Show { Toast.Kind: ToastKind.NeedsYou }));
        var count = pilots ? 1 : 0;
        Assert.True((count, count, count) == (told, OpenAsks.Count(asked), Rule7.Asking(asked)), $"{line}: told {told}, counted {OpenAsks.Count(asked)}, asked {Rule7.Asking(asked)}, \"{ask.Title}\" \"{ask.Line}\"");
    }

    private static AskView The(PlanFlow flow, AskId id) => flow.Asks().Single(a => a.Id == AskIds.Shown(id));

    /// <summary>A state nobody has named here has no word in the lists, and fails.</summary>
    private static bool Pilots(IReadOnlyDictionary<string, string> words, Enum at)
    {
        var word = AskActivity.Of(at, null).At;
        return words[word] is Waits.Asks || word is "stillConnected" or "limited" || words[word].EndsWith("the pilot", StringComparison.Ordinal);
    }

    [Fact]
    public void Of_the_booking_the_plan_and_the_filing()
    {
        using (var drive = State("vamsys-window-working"))
            foreach (var at in Enum.GetValues<BookingAt>())
            {
                drive.Session.Booking(drive.Session.FlightId!, new(at, "x", "x", "x"), drive.Snapshot.Now);
                Tells(Pilots(Waits.Booking, at), drive.Snapshot, drive.Snapshot.Flight!.Asks.Single(a => a.Id == "makePlan"), $"booking {at}");
            }
        using (var drive = State("plan-window-working"))
            foreach (var at in Enum.GetValues<MakingAt>())
            {
                drive.Session.Making(drive.Session.FlightId!, new(at, "x", "x", "x"));
                Tells(Pilots(Waits.Making, at), drive.Snapshot, drive.Snapshot.Flight!.Asks.Single(a => a.Id == "makePlan"), $"plan {at}");
            }
        using (var drive = State("vatsim-file-working"))
            foreach (var at in Enum.GetValues<FilingAt>())
            {
                drive.Session.FilingStepped(drive.Session.FlightId!, new(at, "x", "x", "x"));
                Tells(Pilots(Waits.Filing, at), drive.Snapshot, drive.Snapshot.Flight!.Asks.Single(a => a.Id == "submitFiling"), $"filing {at}");
            }
    }

    [Fact]
    public void With_a_part_switched_off_or_the_one_press_used_the_same_state_is_the_pilots()
    {
        using var airline = State("vamsys-window-working");
        using var planner = State("plan-window-working");
        using var network = State("vatsim-file-working");
        var booked = new PlanFlow(Id, new(Tools.VamsysVatsim, "XEXA", "XEXB", T0), [ProgramId.SimBrief], new("X-EXMP", "XTWN", null, T0), plugins: Support.BuiltIns()) { PlannerOff = true };
        foreach (var at in new[] { BookingAt.Booked, BookingAt.NoPlanYet })
        {
            booked.Booking = new(at);
            Assert.EndsWith("wayPoint goes on once you say it is booked.", The(booked, AskId.MakePlan).Line);
            Tells(true, airline.Snapshot, The(booked, AskId.MakePlan), $"planner off, {at}");
        }
        var made = new PlanFlow(Id, new(Tools.SimBriefOffline, "XEXA", "XEXB", T0), [], plugins: Support.BuiltIns()) { PlannerOff = true };
        foreach (var at in Enum.GetValues<MakingAt>())
        {
            made.Making = new(at);
            Tells(at != MakingAt.Pressed, planner.Snapshot, The(made, AskId.MakePlan), $"planner off, {at}");
        }
        (made.PlannerOff, made.Making) = (false, null);
        made.Checking();
        Tells(false, planner.Snapshot, The(made, AskId.MakePlan), "the plan is read");
        var filed = new PlanFlow(Id, new(Tools.SimBriefVatsim, "XEXA", "XEXB", T0), [], plugins: Support.BuiltIns()) { FilingPressed = true };
        filed.Read(Plans.Read("matching.json", SimBriefAddress.StaticId(Id)), T0.AddSeconds(40));
        foreach (var at in Enum.GetValues<FilingAt>())
        {
            filed.Filing = new(at, "x", "x", "x", T0.AddYears(9));
            Tells(at is not (FilingAt.Checking or FilingAt.Working or FilingAt.Pressed), network.Snapshot, The(filed, AskId.SubmitFiling), $"filing pressed, {at}");
        }
        (filed.NetworkOff, filed.Filing) = (true, new(FilingAt.Working));
        Tells(true, network.Snapshot, The(filed, AskId.SubmitFiling), "network off");
    }

    private static readonly ClientState Off = new ClientState.Disconnected(), On = new ClientState.Connected("XAMPLE1", "XTWN");
    private static ClientFacts Ready => new(true, Off, true, "XAMPLE1", "XTWN", false, true, true, true, true, false, false, true, false);
    private static ClientFacts Parked => Ready with { Link = On, BeforeOffBlocks = false, OnStand = true, ParkedEnginesOff = true };

    /// <summary>What the client says to the command, if one is sent, and what the looks after it find.</summary>
    private static readonly (string Name, bool Pilots, bool Connect, bool Used, ClientAnswer? Answer, ClientFacts After, int Looks)[] Client =
    [
        ("asked", false, true, false, ClientAnswer.Taken, Ready, 1), ("connected", false, true, false, ClientAnswer.Taken, Ready with { Link = On }, 1),
        ("not shown", true, true, false, ClientAnswer.Taken, Ready with { Link = On }, 200), ("no event", true, true, false, ClientAnswer.Taken, Ready, 40),
        ("already connected", true, true, false, ClientAnswer.AlreadyConnected, Ready, 1), ("no answer", true, true, false, ClientAnswer.NoAnswer, Ready, 1),
        ("failed", true, true, false, ClientAnswer.Failed, Ready, 1), ("refused, asks again", false, true, false, ClientAnswer.SimNotReady, Ready, 1),
        ("refused, MSFS gone", false, true, false, ClientAnswer.SimNotReady, Ready with { SimRunning = false }, 40), ("refused, not running", true, true, false, ClientAnswer.SimNotReady, Ready with { Link = new ClientState.None() }, 1),
        ("not running", true, true, false, null, Ready with { Link = new ClientState.None() }, 1), ("used", true, true, true, null, Ready, 1),
        ("observer", true, true, false, null, Ready with { Link = new ClientState.Connected("XAMPLE1", null) }, 1), ("another callsign", true, true, false, null, Ready with { Link = new ClientState.Connected("XAMPLE2", "XTWN") }, 1),
        ("off blocks", true, true, false, null, Ready with { BeforeOffBlocks = false }, 1), ("out of sight", true, true, false, null, Ready with { BeforeOffBlocks = false, LostSight = true }, 1),
        ("cut, MSFS gone", false, true, false, null, Ready with { SimRunning = false }, 1), ("cut, paused", true, true, false, null, Ready with { SimRunning = false, SimPaused = true }, 1),
        ("asked to disconnect", false, false, false, ClientAnswer.Taken, Parked, 1), ("disconnect failed", true, false, false, ClientAnswer.Failed, Parked, 1),
        ("disconnect not answered", true, false, false, ClientAnswer.NoAnswer, Parked, 1), ("disconnect not seen", true, false, false, ClientAnswer.Taken, Parked, 40),
    ];

    [Fact]
    public void Of_the_connect_and_the_disconnect()
    {
        foreach (var c in Client)
        {
            using var drive = State(c.Connect ? "vatsim-connect" : "vatsim-disconnect");
            ClientHandling handling = new(Id, c.Used, false, Support.Client);
            var at = TimeSpan.Zero;
            void Look(ClientFacts facts, int looks) { for (var i = 0; i < looks; i++) handling.Step(facts, at += TimeSpan.FromSeconds(1)); }
            // Off its stand no countdown is seen that something could cut.
            Look(c.Connect ? Ready : Parked, c.Answer is null ? c.Name.StartsWith("cut", StringComparison.Ordinal) ? 3 : 0 : 11);
            if (c.Answer is { } answer) handling.Answered(c.Connect, answer);
            Look(c.After, c.Looks);
            var flow = new PlanFlow(Id, new(Tools.SimBriefVatsim, "XEXA", "XEXB", T0), [], plugins: Support.BuiltIns());
            flow.RaiseClient(c.Connect, T0);
            flow.Client = new(handling.Counting, handling.Words, handling.HoldsDisconnect, handling.Held, handling.CanAgain) { ConnectAt = handling.At(true), DisconnectAt = handling.At(false) };
            Tells(c.Pilots, drive.Snapshot, The(flow, c.Connect ? AskId.Connect : AskId.Disconnect), c.Name);
        }
    }

    private static readonly TrackerLogFacts Log = new(true, false, 0, 0, 0);
    private static TrackerFacts Before => new(false, true, true, true, false, true, false, true, false, true, true, true, true, Log, true, null, null) { RefreshAsk = true, StartAsk = true };
    private static TrackerFacts Stand => Before with { Unmoved = false, OnStand = true, AtOrigin = false, AtDestination = true, Log = Log with { Completed = true }, RefreshAsk = false, StartAsk = false, CompleteAsk = true, EndedAsPlanned = true };
    private static PegasusLook Asks => Empty with { Question = true, Box = true };
    private static PegasusLook AtTheEnd => Look(complete: ControlState.Enabled, cancels: 1, steps: 4, line: FlightMatch.Same) with { MayEnd = true };

    /// <summary>The turns that lead to the line, each with its look and for how long.</summary>
    private static readonly (string Name, bool Pilots, AskId Id, TrackerFacts Facts, TrackerStep? Pressed, (PegasusLook Look, int Turns)[] Seen)[] Tracker =
    [
        ("ready", false, AskId.TrackerRefresh, Before, null, [(Empty, 1)]), ("counts", false, AskId.TrackerRefresh, Before, null, [(Empty, 5)]), ("pressed", false, AskId.TrackerRefresh, Before, null, [(Empty, 12)]),
        ("hidden", true, AskId.TrackerRefresh, Before, null, [(new(WindowReach.TrayOnly), 1)]), ("asks", true, AskId.TrackerRefresh, Before, null, [(Asks, 1)]),
        ("not running", false, AskId.TrackerRefresh, Before with { Running = false }, null, [(new(WindowReach.NotRunning), 1)]), ("MSFS gone", false, AskId.TrackerRefresh, Before with { SimGone = true, SimRunning = null }, null, [(Empty, 1)]),
        ("nobody looks", true, AskId.TrackerRefresh, Before with { ScreenSeen = false }, null, [(Empty, 1)]), ("nothing came of it", true, AskId.TrackerRefresh, Before, null, [(Empty, 60)]),
        ("once the booking shows", false, AskId.TrackerStart, Before, null, [(Empty, 1)]), ("paused", false, AskId.TrackerStart, Before with { SimRunning = false }, null, [(Looks.Booking, 1)]),
        ("no sim found", false, AskId.TrackerStart, Before, null, [(Start(start: ControlState.Disabled), 60)]), ("unknown page", true, AskId.TrackerStart, Before, null, [(Look(view: PegasusView.Pilot, cancels: 1, steps: 4, line: FlightMatch.Same), 60)]),
        ("another flight", true, AskId.TrackerStart, Before, null, [(Pilot(FlightMatch.Differs), 1)]), ("may be started", true, AskId.TrackerStart, Before, TrackerStep.Start, [(Empty, 1)]),
        ("after a restart, not running", true, AskId.TrackerStart, Before with { LooksAgain = true, Running = false }, null, [(new(WindowReach.NotRunning), 2)]),
        ("after a restart, not started", true, AskId.TrackerStart, Before with { LooksAgain = true }, null, [(Empty, 2)]), ("after a restart, asks", true, AskId.TrackerStart, Before with { LooksAgain = true }, null, [(Asks, 2)]),
        ("after a restart, unknown", true, AskId.TrackerStart, Before with { LooksAgain = true }, null, [(new(WindowReach.CantRead), 2)]),
        ("on stand", false, AskId.TrackerComplete, Stand, null, [(new(WindowReach.CantRead), 1)]), ("on stand, counts", false, AskId.TrackerComplete, Stand, null, [(AtTheEnd, 5)]), ("on stand, pressed", false, AskId.TrackerComplete, Stand, null, [(AtTheEnd, 12)]),
        ("on stand, asks", true, AskId.TrackerComplete, Stand, null, [(AtTheEnd with { Question = true, Box = true }, 1)]), ("on stand, never known", true, AskId.TrackerComplete, Stand, null, [(new(WindowReach.CantRead), 70)]),
        ("on stand, nobody looks", true, AskId.TrackerComplete, Stand with { ScreenSeen = false }, null, [(AtTheEnd, 1)]), ("on stand, another flight", true, AskId.TrackerComplete, Stand, null, [(AtTheEnd with { UserLine = FlightMatch.Differs }, 1)]),
        ("hidden, brought back", false, AskId.TrackerRefresh, Before with { MayShow = true }, null, [(new(WindowReach.TrayOnly), 1)]), ("hidden, and stays so", true, AskId.TrackerRefresh, Before with { MayShow = true }, null, [(new(WindowReach.TrayOnly), 2)]),
        ("on stand, brought back", false, AskId.TrackerComplete, Stand with { MayShow = true }, null, [(new(WindowReach.TrayOnly), 1)]), ("on stand, stays hidden", true, AskId.TrackerComplete, Stand with { MayShow = true }, null, [(new(WindowReach.TrayOnly), 2)]),
        ("landed elsewhere", true, AskId.TrackerComplete, Stand with { EndedAsPlanned = false }, null, [(AtTheEnd, 1)]), ("landing unseen", true, AskId.TrackerComplete, Stand with { EndedAsPlanned = null, Yours = ReportYours.LandingUnseen }, null, [(AtTheEnd, 1)]),
        ("the summary", true, AskId.TrackerComplete, Stand, null, [(AtTheEnd, 11), (Summary, 2)]), ("a second window over the summary", true, AskId.TrackerComplete, Stand, null, [(AtTheEnd, 11), (Summary, 2), (new(WindowReach.CantRead), 1)]),
        ("sent, not proven", true, AskId.TrackerComplete, Stand with { Submits = true }, null, [(AtTheEnd, 11), (Summary, 60)]),
    ];

    [Fact]
    public void Of_the_tracker()
    {
        using var drive = State("vatsim-connect");
        foreach (var t in Tracker)
        {
            HashSet<TrackerStep> pressed = t.Pressed is { } before ? [before] : [];
            TrackerHandling handling = new(Id, "Pegasus", PegasusNames.Shipped.Steps(), pressed.Contains);
            var at = TimeSpan.Zero;
            foreach (var look in t.Seen.SelectMany(x => Enumerable.Repeat(x.Look.Told(), x.Turns)))
                if (handling.Step(t.Facts with { Look = look, LogAtLook = t.Facts.Log }, at += TimeSpan.FromSeconds(1)) is { } press)
                {
                    pressed.Add(press.Step);
                    handling.Answered(press.Step, new(PressResult.Pressed), at);
                }
            var flow = new PlanFlow(Id, new(Tools.VamsysVatsim, "XEXA", "XEXB", T0), [ProgramId.SimBrief, ProgramId.Pegasus], new("X-EXMP", "XTWN", null, T0), plugins: Support.BuiltIns());
            flow.Read(Plans.Read("vamsys.json", "unused"), T0.AddSeconds(40));
            flow.Skip(AskId.LoadAtOrigin, T0.AddSeconds(41));
            if (t.Facts.OnStand) flow.OnStand(T0.AddSeconds(60));
            flow.Handling = handling.Words;
            Tells(t.Pilots, drive.Snapshot, The(flow, t.Id), t.Name);
        }
    }
}
