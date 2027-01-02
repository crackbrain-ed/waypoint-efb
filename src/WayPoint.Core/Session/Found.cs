using System.Text.Json.Serialization;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Session;

/// <summary>What was found before a flight is started, by the one question it raises. The order is that of the questions.</summary>
public enum FoundCase
{
    EndNotOver, EndInTracker, Tracked, StaysBooked, RouteUnread, Flown, PlanProven, PlanAsked, PlanMissing,
    /// <summary>A booking is open, and the planner was not asked yet or did not answer.</summary>
    PlanUnread,
    SignedOut, Unread,
}

public enum FoundPress
{
    FlyBooking, ItsPlan, NotItsPlan, AnotherFlight, OpenBookings, LookAgain, GoOn, SignIn, WithoutAirline, AnswerEnd, EndAsItIs,
}

public enum FoundPlace { Airline, Tracker, Planner }

public enum FoundPlaceAt { Waiting, Reading, Read, NotRead }

/// <summary>Where the look as a whole stands: what its row of the step table is found by.</summary>
public enum LookAt { Reading, SignedOut, ChooseAirline, RobotCheck, Limited, Unread, Asks }

/// <param name="Why">With NotRead, and with Reading while the pilot is needed: where the reading stands, in the list's own words.</param>
public sealed record FoundPlaceView(FoundPlace Place, FoundPlaceAt At)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ListsAt? Why { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ReadAt { get; init; }
    /// <summary>From when wayPoint may look again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Again { get; init; }
}

public sealed record FoundPlan(string Id, string From, string To, DateTimeOffset MadeAt);

/// <summary>One thing that was found. The first of them is the question; the others stand as lines under it.</summary>
/// <param name="Main">The one filled press; null where nothing is to be pressed here.</param>
public sealed record FoundRow(FoundCase Case, FoundPress? Main, IReadOnlyList<FoundPress> Links)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? From { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? To { get; init; }
    /// <summary>The planner's latest plan: the booking's own, the one asked about, or another flight's, by the case.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FoundPlan? Plan { get; init; }
    /// <summary>When the place it was found in was read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ReadAt { get; init; }
    /// <summary>When the booking was flown.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? FlownAt { get; init; }
    /// <summary>The flight whose end is not over: its presses are that flight's own.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Flight { get; init; }
    /// <summary>From when wayPoint may look again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Again { get; init; }
}

/// <summary>What wayPoint looked at before a flight, and what it found. The number of a booking is never in it.</summary>
/// <param name="Rows">Empty while nothing is asked.</param>
public sealed record FoundView(IReadOnlyList<FoundPlaceView> Places, IReadOnlyList<FoundRow> Rows)
{
    /// <summary>The look goes on, since then and until then at the latest. Without an end it waits for the pilot.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Since { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Until { get; init; }
    /// <summary>A flight waits for the look, and starts by itself when nothing stands against it.</summary>
    public bool Starts { get; init; }
    /// <summary>The way to fly that was asked for, while a press still waits for the look or for the pilot's answer.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Scenario { get; init; }
    /// <summary>"Go on" is taken now.</summary>
    public bool GoesOn { get; init; }
    /// <summary>No booking is open, read then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? NoBooking { get; init; }
}

/// <summary>What the airline's list says of a booking.</summary>
/// <param name="Busy">A reading is under way.</param>
/// <param name="Shown">Its window is before the pilot.</param>
/// <param name="ReadAt">When the flights held were read.</param>
/// <param name="Again">With Limited: from when it may be read.</param>
public sealed record AirlineSeen(ListsAt At, bool Busy, bool Shown, DateTimeOffset? ReadAt, OpenBooking? Open, BookingMark? Mark, DateTimeOffset? Again = null)
{
    /// <summary>Read before a flight, or before the pilot's own visit to the airline.</summary>
    public bool Old { get; init; }
    /// <summary>It is old, or was read longer ago than a look before a flight trusts: it does not show that no booking is open.</summary>
    public bool Aged { get; init; }
    /// <summary>The list was read to its end, its airport with it: only then can it show that no booking is open.</summary>
    public bool Whole { get; init; }
}

/// <param name="Read">False: it runs, and what it tracks could not be read.</param>
/// <param name="Match">Whether the flight it tracks is the open booking.</param>
public sealed record TrackerSeen(bool Tracks, FlightMatch Match, bool Read, DateTimeOffset At)
{
    public static TrackerSeen Nothing(DateTimeOffset at) => new(false, FlightMatch.Unknown, true, at);
}

/// <summary>What a look needs done next.</summary>
public abstract record LookNext
{
    public sealed record ReadTracker(TrackedFlight? Booking) : LookNext;
    public sealed record ReadPlan : LookNext;
    /// <summary>Nothing stands against the flight that was asked for.</summary>
    public sealed record Start(StartRequest Asked) : LookNext;
    /// <summary>Nobody could see whether a booking is open, and the page can't ask: it is started so that nothing books.</summary>
    public sealed record StartUnseen(StartRequest Asked) : LookNext;
    /// <summary>The booking is there still: it is flown.</summary>
    public sealed record Fly(string Scenario) : LookNext;
}
