namespace WayPoint.Core.Session;

/// <summary>What wayPoint does next, whatever it was that happened: in each its own order, and what it never does by itself.</summary>
public enum Sequence
{
    /// <summary>The booking, the plan, the feed, the tracker and the network's client are looked at, each alone. Nothing is pressed.</summary>
    LookFirst,
    /// <summary>The report, the disconnect and the closing wait together for one answer.</summary>
    HoldTheEnd,
    /// <summary>The report is proven or answered, then the client goes off, then the programs close, the tracker last.</summary>
    WindDown,
    /// <summary>The flight is held and its programs stay open until the sim is back.</summary>
    KeepAtTheGate,
    /// <summary>The flight is held until the pilot resumes it where it was, and the gap is marked.</summary>
    PickUpInFlight,
    /// <summary>The first try is closed in the logbook, and the same booking goes through Dispatch again.</summary>
    StartFresh,
    /// <summary>The recording goes off, what still exists is named, and one press disconnects and closes.</summary>
    StopAndPutAway,
    /// <summary>The old end is brought to its end first, then a new Dispatch.</summary>
    NextFlight,
    /// <summary>A program that is gone is looked for and named once.</summary>
    WatchQuietly,
}

/// <summary>What has happened. The names say it by the role of a program, never by its product.</summary>
public enum SequenceCase
{
    Returned, Diverted,
    SimGoneAtGate, SimGoneInFlight,
    RestartedAtGate, RestartedInFlight,
    TrackerGoneAtGate, TrackerGoneInFlight,
    /// <summary>wayPoint and the sim both went, as when the PC goes off.</summary>
    AllGoneAtGate, AllGoneInFlight,
    StoppedAtGate, StoppedInFlight,
    SameFlightAgain, NextAfterAnEnd, StoppedForTonight,
    /// <summary>Dispatch was pressed and the look found a flight, a booking or a tracking that is already there. No flight is held yet.</summary>
    FoundAtDispatch,
}

/// <summary>What a case means for one step.</summary>
public enum SequenceWord
{
    /// <summary>It is not touched, and nothing is started for it.</summary>
    Leave,
    /// <summary>It is read again. What was seen says how it goes on.</summary>
    Look,
    /// <summary>wayPoint does it without a press: only what can be undone.</summary>
    Do,
    /// <summary>It is done on the pilot's press or answer alone.</summary>
    Ask,
    /// <summary>It waits for the answer or the event that the case waits for. A press of the pilot's own on it stays free.</summary>
    Hold,
}

/// <summary>Where the last step of a case stands when the case is over.</summary>
/// <param name="State">What <see cref="StepTable.Of"/> finds the row by. <see cref="StepCase.NotBegun"/>: it is open again.</param>
public sealed record SequenceEnd(StepId Step, object State);

/// <param name="First">What the case begins with. More than one: where the aircraft is says which.</param>
/// <param name="Then">What may follow it.</param>
public sealed record SequenceRow(SequenceCase Case, IReadOnlyList<Sequence> First, IReadOnlyList<Sequence> Then)
{
    /// <summary>The steps the case has a word for. Every other one is left.</summary>
    public required IReadOnlyDictionary<StepId, SequenceWord> Words { get; init; }

    /// <summary>The ends it can come to.</summary>
    public required IReadOnlyList<SequenceEnd> Ends { get; init; }

    public SequenceWord this[StepId step] => Words.GetValueOrDefault(step, SequenceWord.Leave);
}
