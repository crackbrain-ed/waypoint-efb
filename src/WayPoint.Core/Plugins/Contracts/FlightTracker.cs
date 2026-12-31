using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a line of the tracker's log says of the flight. Only the kind goes on, never the text.</summary>
public enum TrackerSign { TrackingStarted, OnGround, Flying, Completed, ReportSending, StartFailed, ProgramStarted }

/// <summary>
/// The presses in a tracker's window, each at most once a flight but for Forward. Which there are is the core's list, and it is
/// closed. Forward: the one plain forward button of a page the plugin does not know, before the flight moves.
/// </summary>
public enum TrackerStep { Refresh, Start, Complete, Submit, Continue, Next, Forward }

/// <summary>wayPoint's own values for the flight, to compare with what the window shows.</summary>
/// <param name="Callsign">Null only in the look before a flight, where the airports decide and nothing is pressed.</param>
public sealed record TrackedFlight(string? Callsign, string? From, string? To)
{
    public bool Complete => !string.IsNullOrWhiteSpace(Callsign) && !string.IsNullOrWhiteSpace(From) && !string.IsNullOrWhiteSpace(To);
}

/// <summary>Whether what the window shows is wayPoint's flight.</summary>
public enum FlightMatch { Unknown, Same, Differs }

public enum ControlState { Missing, Several, Disabled, Enabled }

/// <summary>Which page of the tracker's window shows. Notice: what stands before the sign-in. Flights: the list a flight is
/// opened from. Opened: a flight is open. Start: a flight is open where it is started.</summary>
public enum TrackerPage { None, Notice, Flights, Opened, Start, Other }

/// <summary>
/// What one look at the tracker's window comes to. It holds states and matches and never a text of the window. The core decides
/// by it; a page the plugin does not know well has no <see cref="Step"/>, and nothing is pressed there.
/// </summary>
public sealed record TrackerLook(WindowReach Reach)
{
    public TrackerPage Page { get; init; }

    /// <summary>The step of Prepare whose button stands on this page, enabled or not; null for a page that is not known.</summary>
    public TrackerStep? Step { get; init; }

    /// <summary>The state of each step's button. One that is not named is missing.</summary>
    public ImmutableDictionary<TrackerStep, ControlState> Buttons { get; init; } = ImmutableDictionary<TrackerStep, ControlState>.Empty;

    /// <summary>The key of the one declared control that <see cref="TrackerStep.Forward"/> stands for on this page; null without one.</summary>
    public string? Forward { get; init; }

    /// <summary>A second window, one that asks, or a text that warns.</summary>
    public bool Question { get; init; }
    /// <summary>A question of the tracker's own stands over the page and waits for the pilot. <see cref="Question"/> is set too.</summary>
    public bool AsksPilot { get; init; }
    public bool SignedOut { get; init; }
    /// <summary>The window says that no flight is open, and that there is none to open.</summary>
    public bool NoFlight { get; init; }
    public bool NoneListed { get; init; }

    /// <summary>Whether the open flight's line, and the values on the page it is started from, are this flight's.</summary>
    public FlightMatch Line { get; init; }
    public FlightMatch Booking { get; init; }

    /// <summary>A page known well where a flight is completed. Its button may be disabled.</summary>
    public bool Completes { get; init; }
    /// <summary>The report is open to be sent. Said of any page that has its button.</summary>
    public bool ReportOpen { get; init; }
    /// <summary>The page of the report is known well, its button is enabled and its comment is empty.</summary>
    public bool ReportReady { get; init; }
    /// <summary>There is something in the report's comment, or that can't be told.</summary>
    public bool Comment { get; init; }

    /// <summary>Opaque: this window of this run of the program.</summary>
    public string? Window { get; init; }
    /// <summary>Opaque: a mark of all that was seen. Null when nothing was. It is never written down.</summary>
    public string? Shape { get; init; }
    /// <summary>The same for wayPoint's log, in the words of the core's list and no other; else it is not written.</summary>
    public string? Words { get; init; }

    public ControlState Button(TrackerStep step) => Buttons.GetValueOrDefault(step, ControlState.Missing);
}

/// <param name="Number">The press, for <see cref="IOwnWindowPresser.PressAsync"/>.</param>
/// <param name="Flight">What the window was compared with when the press was decided, and is compared with again.</param>
public sealed record TrackerPress(int Number, TrackerStep Step, TrackedFlight? Flight);

/// <summary>
/// The program that follows an airline's flight and sends its report. The core reads the end of its log
/// (<see cref="ProgramAccess.DailyLog"/>), and the plugin knows the words in it. Which flight a line belongs to, and when
/// the report counts as sent, are the core's rules.
/// </summary>
public interface IFlightTracker : IRole
{
    /// <summary>
    /// What these lines say, in their order; one that says nothing is left out. They are text from outside and may hold names:
    /// nothing of them goes into the answer. Without an answer the same lines are given again.
    /// </summary>
    Answer<ImmutableList<TrackerSign>> Hear(ImmutableList<string> lines);

    /// <summary>What the window shows now, compared with this flight. It presses nothing.</summary>
    /// <param name="flight">Null when there is none to compare with.</param>
    Task<Answer<TrackerLook>> LookAsync(TrackedFlight? flight, CancellationToken ct);
}

/// <summary>Everything up to the start of the flight in the tracker: any <see cref="TrackerStep"/> but the two of its end.</summary>
public interface IStartsFlights : IAct
{
    /// <summary>One press. When it may be made is the core's to say, and whether it was made the core sees for itself.</summary>
    Task<Answer<ActState>> StartAsync(TrackerPress press, CancellationToken ct);
}

/// <summary>Completes the flight in the tracker, once it stands at its destination.</summary>
public interface ICompletesFlights : IAct
{
    Task<Answer<ActState>> CompleteAsync(TrackerPress press, CancellationToken ct);
}

/// <summary>Sends the flight's report, with the tracker's own button and in no other way.</summary>
public interface ISubmitsReports : IAct
{
    Task<Answer<ActState>> SubmitAsync(TrackerPress press, CancellationToken ct);
}
