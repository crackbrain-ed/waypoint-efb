using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

// In here, or "Recording" is the namespace of that name.
using static WayPoint.Core.Session.Sequence;
using static WayPoint.Core.Session.SequenceCase;
using static WayPoint.Core.Session.StepId;

/// <summary>Every case of "what next": its sequences, and for each step whether it is left, looked at, done, asked or held.</summary>
public static class SequenceTable
{
    private static readonly Dictionary<SequenceCase, SequenceRow> Table = [];

    /// <summary>All that is pressed, opened or started somewhere.</summary>
    private static readonly StepId[] Presses =
        [Book, Plan, File, AppsHeld, Program, SimReady, TrackerRefresh, TrackerStart, Connect, TrackerComplete, Report, Disconnect, ClosePrograms];

    private static readonly Dictionary<Sequence, StepId[]> ByItself = new()
    {
        [LookFirst] = Presses,
        [HoldTheEnd] = [TrackerRefresh, TrackerStart, TrackerComplete, Report, Disconnect, ClosePrograms],
        // It closes and disconnects itself, but begins no new flight before it is over.
        [WindDown] = [Book, TrackerRefresh, TrackerStart],
        [KeepAtTheGate] = [SimReady, TrackerRefresh, TrackerStart, Disconnect, ClosePrograms],
        // An aircraft far from where the flight was last seen is not recorded into it without a word of the pilot.
        [PickUpInFlight] = [SimReady, Program, TrackerRefresh, TrackerStart, Connect, Recording],
        [StartFresh] = [Book, File, TrackerRefresh, TrackerStart],
        [StopAndPutAway] = [Book, Plan, File, TrackerRefresh, TrackerStart, TrackerComplete, Report, Disconnect, ClosePrograms],
        [NextFlight] = [Book, TrackerRefresh, TrackerStart, TrackerComplete, Report],
        [WatchQuietly] = Presses,
    };

    public static IReadOnlyCollection<SequenceRow> Rows => Table.Values;

    public static SequenceRow Of(SequenceCase what) => Table[what];

    /// <summary>A step wayPoint does not do by itself while this sequence runs. The end question is the pilot's in all of them.</summary>
    public static bool Never(Sequence sequence, StepId step) => step == EndQuestion || ByItself[sequence].Contains(step);

    static SequenceTable()
    {
        // The ends that more than one case comes to.
        SequenceEnd putAway = new(ClosePrograms, StepCase.Made), startOpen = new(TrackerStart, StepCase.NotBegun),
            simToStart = new(SimReady, "closed"), reportSeen = new(Report, StepCase.SeenDone), toResume = new(Recording, InterruptionCause.CoreRestart);

        // Before a flight is held: the one question of Dispatch.
        Row(FoundAtDispatch, [LookFirst], [StartFresh],
            ask: [Book, EndQuestion, Report],
            look: [Plan, File, TrackerRefresh, TrackerStart],
            ends: [new(Book, StepCase.SeenDone), new(Book, StepCase.NotBegun)]);

        Row(Returned, [HoldTheEnd], [WindDown, StartFresh],
            ask: [EndQuestion, Report],
            hold: [Recording, TrackerRefresh, TrackerStart, TrackerComplete, Disconnect, ClosePrograms],
            look: [Book],
            ends: [putAway, startOpen]);
        Row(Diverted, [HoldTheEnd], [WindDown, NextFlight],
            ask: [EndQuestion, Report],
            hold: [Recording, TrackerRefresh, TrackerStart, TrackerComplete, Disconnect, ClosePrograms],
            ends: [putAway, startOpen]);

        Row(SimGoneAtGate, [KeepAtTheGate], [],
            ask: [SimReady, Connect],
            hold: [Recording],
            look: [TrackerRefresh, TrackerStart],
            ends: [simToStart, putAway]);
        Row(SimGoneInFlight, [PickUpInFlight], [HoldTheEnd],
            ask: [SimReady, Disconnect],
            hold: [Recording, EndQuestion, TrackerComplete, Report],
            look: [TrackerStart],
            ends: [reportSeen, toResume]);

        Row(RestartedAtGate, [KeepAtTheGate], [],
            look: [Book, Plan, File, Program, TrackerRefresh, TrackerStart, Connect],
            does: [Recording],
            ends: [startOpen]);
        // The recording: the place is looked at, and only where it fits does the flight go on.
        Row(RestartedInFlight, [PickUpInFlight], [],
            look: [File, Program, TrackerStart, Connect, Recording],
            ends: [toResume]);

        Row(TrackerGoneAtGate, [LookFirst], [],
            look: [TrackerRefresh, TrackerStart],
            ends: [startOpen, new(TrackerStart, StepCase.SeenDone)]);
        Row(TrackerGoneInFlight, [WatchQuietly], [HoldTheEnd],
            ask: [Program, EndQuestion, Report],
            ends: [reportSeen]);

        Row(AllGoneAtGate, [KeepAtTheGate], [],
            ask: [SimReady, Program, Connect],
            hold: [Recording],
            look: [Book, Plan, File, TrackerRefresh, TrackerStart],
            ends: [simToStart, startOpen]);
        Row(AllGoneInFlight, [PickUpInFlight], [HoldTheEnd],
            ask: [SimReady, Program, Connect, EndQuestion, Report],
            hold: [Recording],
            look: [File, TrackerStart],
            ends: [reportSeen, toResume]);

        Row(StoppedAtGate, [StopAndPutAway], [],
            ask: [Disconnect, ClosePrograms],
            does: [Recording],
            ends: [putAway]);
        Row(StoppedInFlight, [StopAndPutAway], [],
            ask: [Disconnect, ClosePrograms],
            does: [Recording],
            ends: [putAway]);

        // Not moved, under way, or ended without a report: the look says which of the three it is.
        Row(SameFlightAgain, [KeepAtTheGate, PickUpInFlight, StartFresh], [],
            ask: [SimReady, Program, Connect, EndQuestion, Report],
            look: [Book, Plan, File, TrackerRefresh, TrackerStart, Recording],
            ends: [startOpen]);
        // The recording: a new flight of its own, beside the old one's end.
        Row(NextAfterAnEnd, [NextFlight], [],
            ask: [EndQuestion, Report, Disconnect],
            look: [Book, Plan, File, TrackerRefresh, TrackerStart, TrackerComplete, Connect],
            does: [Recording],
            ends: [startOpen]);
        Row(StoppedForTonight, [StopAndPutAway, HoldTheEnd], [],
            ask: [EndQuestion, Report, Disconnect, ClosePrograms],
            hold: [TrackerComplete],
            does: [Recording],
            ends: [putAway]);
    }

    private static void Row(SequenceCase what, Sequence[] first, Sequence[] then, SequenceEnd[] ends,
        StepId[]? ask = null, StepId[]? hold = null, StepId[]? look = null, StepId[]? does = null)
    {
        Dictionary<StepId, SequenceWord> words = [];
        foreach (var (steps, word) in new[] { (ask, SequenceWord.Ask), (hold, SequenceWord.Hold), (look, SequenceWord.Look), (does, SequenceWord.Do) })
            foreach (var step in steps ?? []) words.Add(step, word);
        Table.Add(what, new(what, first, then) { Words = words, Ends = ends });
    }
}
