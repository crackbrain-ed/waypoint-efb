using System.Text.Json.Serialization;

namespace WayPoint.Core.Session;

public enum StepId
{
    Look, Book, Plan, File, AppsHeld, Program, SimReady, TrackerRefresh, TrackerStart, Connect, Recording,
    EndQuestion, TrackerComplete, Report, Disconnect, ClosePrograms,
}

public enum StepAt { Working, Waiting, TryingAgain, NeedsYou, Skipped, DoneByHand, Done }

/// <summary>What a step waits on.</summary>
public enum StepOn
{
    SignIn, AirlineChoice, SecurityCheck, Notices, SiteLimit, Booking, Plan, Filing, Feed, Disconnect, EarlierProgram, Sim, SimGone, Screen,
    Tracker, TrackerBooking, Report, FlightEnd, YourAnswer,
}

/// <summary>Why a step stands where it does.</summary>
public enum StepWhy
{
    // Nobody is at it, or it is the pilot's.
    NotBegun, Yours, YouStopped, YouLeftOut, StepLeftOut, SwitchedOff,
    // What a page or the network's feed showed.
    SignInExpired, OtherBookingOpen, AlreadyBooked, OtherAirline, OtherSite, NotListed, SeveralListed, ListUnread, NoAircraft, SeveralAircraft,
    DayUnclear, Differs, FieldMissing, NotReady, Refused, NoButton, ButtonOff, PageChanged, PageError, NoAnswer, WindowClosed, NoWindow,
    NotFound, FlightChanged, PlanChanged, OtherFiling, NoFilingText, NotConfirmed,
    // The press.
    NotPressed, PressUnknown, NotSaved,
    // Programs.
    NotSeen, NoFile, NeedsAdmin, BadOptions, FileChanged, Gone, Interrupted, TooLate, CantSee, LeftOpen,
    // The sim and the flight.
    SimNotReady, SimClosed, FlightReplaced, Restarted, Moved, FlightNotFinished, FlightUnknown, NotAsPlanned,
    // The tracker and the network's client.
    TrackerStopped, CallsignTaken, ConnectedAlready, NotConnected, StillConnected,
}

/// <summary>The presses that lead on from a step.</summary>
public enum StepOut
{
    LookAgain, GoOn, DidItMyself, NotThere, NotThisTime, SignIn, MakeAgain, ReadAgain, FileMyself, SkipFiling,
    StartWithout, StartNow, StartedIt, StartAppsNow, KeepWaiting, OpenTracker, StartMyself, GoOnWithoutTracker, ConnectNow, Connected, FlyOffline,
    Crashed, Resume, EndFlight, SendAsItIs, NoReport, Later, ItsSent, DoIt, LeaveIt,
}

/// <summary>Where one step of the flight stands. Every word is one of the lists above, so no text of a page or a window can come into it.</summary>
/// <param name="Once">The step can't be undone, and is pressed once.</param>
public sealed record StepState(StepId Step, StepAt State, DateTimeOffset Since, IReadOnlyList<StepOut> Outs, bool Once)
{
    /// <summary>Which program, by its id: only with <see cref="StepId.Program"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Program { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StepOn? On { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StepWhy? Why { get; init; }

    /// <summary>When this state ends by itself. Null: it does not, or wayPoint doesn't know when.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Until { get; init; }

    /// <summary>With <see cref="StepAt.TryingAgain"/>: when, which try it will be, and of how many.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? NextTry { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Try { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Tries { get; init; }
}
