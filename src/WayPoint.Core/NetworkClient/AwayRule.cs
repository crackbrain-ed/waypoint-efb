using System.Text.Json.Serialization;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Stages;

namespace WayPoint.Core.NetworkClient;

/// <summary>A flight plan as the network showed it. No remarks.</summary>
public sealed record AwayPlan(string? From, string? To, string? Alternate, string? Level, string? Aircraft, string? Route)
{
    public static AwayPlan? Of(Filing? f) => f is null ? null : new(f.Departure, f.Arrival, f.Alternate, f.Altitude, f.Aircraft, f.Route);

    private static string Plain(string? text) =>
        string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static readonly Func<AwayPlan, string>[] Told =
    [
        p => Plain(p.Route) is { Length: > 0 } route ? route : "no route", p => $"level {Plain(p.Level)}", p => $"aircraft {Plain(p.Aircraft)}",
        p => $"{Plain(p.From)} to {Plain(p.To)}",
    ];

    /// <summary>The same airports, aircraft, level and route.</summary>
    public bool Same(AwayPlan other) => Told.All(t => t(this) == t(other));

    /// <summary>Both sides of the first thing that differs, in words; the route where nothing does.</summary>
    public (string Mine, string Theirs) Beside(AwayPlan other)
    {
        var told = Told.FirstOrDefault(t => t(this) != t(other)) ?? Told[0];
        return (told(this), told(other));
    }
}

/// <summary>One time away from the network, in the flight's file. Each time is written before what it stands for is done.</summary>
/// <param name="LeftAt">The pilot's press, or when the connection ended by itself.</param>
/// <param name="Seen">The plan on the pilot's connection at the press; null when none could be read.</param>
/// <param name="SeenDiffered">It was not the planner's plan any more: somebody had changed it.</param>
public sealed record AwayRecord(
    DateTimeOffset LeftAt, string Callsign, string? Type, string? Selcal, string? Squawk, AwayPlan? Seen, bool SeenDiffered)
{
    /// <summary>Seen offline.</summary>
    public DateTimeOffset? GoneAt { get; init; }
    /// <summary>On the way back: the connect is asked for, or the pilot was seen connected.</summary>
    public DateTimeOffset? BackAt { get; init; }
    public DateTimeOffset? ConnectSentAt { get; init; }
    /// <summary>"Stay away" after the connect went out: if the client connects all the same, the pilot is told and nothing is filed.</summary>
    public bool Stayed { get; init; }
    /// <summary>The one press of File Plan of this return.</summary>
    public DateTimeOffset? FiledAt { get; init; }
    /// <summary>The plan the pilot chose to file over.</summary>
    public AwayPlan? FiledOver { get; init; }
    /// <summary>The pilot opened a page to file it themselves: wayPoint files nothing in this return.</summary>
    public bool ByHand { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    /// <summary>The connection ended without wayPoint's doing: the pilot is asked, and no filing goes without a press.</summary>
    public bool Unasked { get; init; }
    /// <summary>It ended while wayPoint was closed, or the sim was.</summary>
    public bool SinceUnknown { get; init; }
    /// <summary><see cref="Seen"/> was never on a connection wayPoint saw: it is the filing.</summary>
    public bool SeenFiled { get; init; }
    /// <summary>The plan it belongs to. Another one picked since makes it out of date.</summary>
    public string? PlanId { get; init; }
    /// <summary>"Stay off" came after the connect went out: it may still come.</summary>
    public bool ConnectMayCome { get; init; }
    /// <summary>Two lists in a row showed the pilot connected without a plan before this end.</summary>
    public bool PlanGone { get; init; }
    /// <summary>The network's list had the plan before the connect.</summary>
    public bool Listed { get; init; }
    /// <summary>The filing before the connect stopped, and the pilot was told: none goes by itself any more.</summary>
    public bool NotFiled { get; init; }

    /// <summary>When the connection that ended had begun, by the network's clock. Null when that is not known.</summary>
    public DateTimeOffset? SeenSince { get; init; }

    [JsonIgnore] public bool Over => EndedAt is not null;
    [JsonIgnore] public bool Offline => GoneAt is not null && !Over;
}

/// <summary>Whether a controller covers the aircraft.</summary>
public enum AwayCover { None, Station, CantTell }

/// <summary>What the bar says of a time away. The page has the words.</summary>
public enum AwayStep
{
    AskLeave, Leaving, LeaveByHand, Away,
    // After "I'm back", before anything is sent.
    Checking, Taken, ConnectedAs, Coordinate, Observer, CantTellAtc,
    // The plan goes first.
    FilingFirst, PlanNotFiled,
    Connecting, ConnectByHand,
    // Connected.
    LookingForPlan, PlanUnread, PlanWaits, PlanChanged, PlanGone, PlanByHand, Filing, FilingUnknown,
    Back,
}

/// <param name="Known">The pilot's own entry was in a feed read since they were connected.</param>
/// <param name="MissingTwice">Two feeds in a row showed them connected without a plan.</param>
/// <param name="Prefiled">A plan is filed under the pilot's ID and not attached.</param>
/// <param name="Keep">The pilot keeps the plan that is there.</param>
/// <param name="Files">wayPoint's filing is asked for: by the pilot, or by two feeds without a plan.</param>
/// <param name="Over">The plan the pilot chose to file over.</param>
/// <param name="CanFile">wayPoint may file by itself.</param>
/// <param name="AskFirst">No press covers a filing in this return.</param>
public sealed record AwayPlanFacts(
    bool Known, bool WaitedLong, AwayPlan? Attached, bool MissingTwice, bool Prefiled, AwayPlan? Seen, bool SeenDiffered,
    bool Keep = false, bool Files = false, bool ByHand = false, AwayPlan? Over = null, bool CanFile = true, TimeSpan? SinceFiled = null,
    bool AskFirst = false, bool Listed = false);

/// <summary>The decisions of "Step away" and "I'm back". Pure.</summary>
public static class AwayRule
{
    public static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan BackShown = TimeSpan.FromMinutes(2);
    /// <summary>The network's data still shows the connection before for a while. An entry is believed after it, or when its logon proves it new.</summary>
    public static readonly TimeSpan FeedLag = TimeSpan.FromMinutes(2);

    /// <summary>After so long off, a network may have let go of the plan.</summary>
    public static readonly TimeSpan PlanKept = TimeSpan.FromMinutes(15);

    /// <summary>The plan is filed before the connect, so that nobody is under a controller without one.</summary>
    /// <param name="off">Null when it is not known.</param>
    public static bool PlanFirst(TimeSpan? off, bool gone) => gone || off >= PlanKept;

    /// <summary>Both by the network's clock, never by this PC's. A time that is missing proves nothing.</summary>
    public static bool IsNewer(DateTimeOffset? logon, DateTimeOffset? before) => logon > before;

    /// <param name="online">Connected under this flight's callsign.</param>
    public static bool CanLeave(FlightStage? stage, bool online, AwayRecord? away) =>
        stage == FlightStage.Cruise && online && away is null or { Over: true };

    /// <summary>Nothing known of ATC is can't tell, and so is a station near the aircraft that can't be placed.</summary>
    public static AwayCover Cover(AtcAheadView? atc) => atc is not { HereKnown: true } ? AwayCover.CantTell
        : atc.Here.Count > 0 ? AwayCover.Station : atc.NearUnplaced.Count > 0 ? AwayCover.CantTell : AwayCover.None;

    /// <summary>What stops the return before the connect; null when nothing does.</summary>
    /// <param name="read">A feed was read since the press.</param>
    /// <param name="other">The client is connected as another flight, which the pilot has not said may end.</param>
    public static AwayStep? BeforeConnect(bool read, TimeSpan sincePress, CallsignUse use, bool anyway, bool other, bool observer, AwayCover cover)
    {
        if (!read && sincePress < CheckLimit) return AwayStep.Checking;
        if (use == CallsignUse.Taken && !anyway) return AwayStep.Taken;
        if (other) return AwayStep.ConnectedAs;
        if (read && cover == AwayCover.Station) return observer ? AwayStep.Observer : AwayStep.Coordinate;
        return !read || cover == AwayCover.CantTell ? AwayStep.CantTellAtc : null;
    }

    /// <summary>The plan, once connected. <see cref="AwayStep.Filing"/> without <c>Files</c> means: file it now, once.</summary>
    public static AwayStep AfterConnect(AwayPlanFacts f)
    {
        // Pressed, or still to be pressed. Nothing is sent by this: the one press is judged again before it is made.
        var waits = f.SinceFiled is not null && !f.Listed;
        AwayStep? filing = waits ? f.SinceFiled < new FilingLimits().Confirm ? AwayStep.Filing : AwayStep.FilingUnknown
            : f.SinceFiled is null && f.Files && f.CanFile && !f.ByHand ? AwayStep.Filing : null;
        if (!f.Known) return filing ?? (f.WaitedLong ? AwayStep.PlanUnread : AwayStep.LookingForPlan);
        if (f.Attached is { } plan)
        {
            if (f.Over is { } over && plan.Same(over)) return filing ?? (f.Keep || f.Seen is null ? AwayStep.Back : AwayStep.PlanChanged);
            return f.SinceFiled is not null || f.ByHand || f.Keep || f.Seen is not { } seen || plan.Same(seen) ? AwayStep.Back : AwayStep.PlanChanged;
        }
        if (waits) return filing!.Value;
        if (f.Prefiled) return AwayStep.PlanWaits;
        if (filing is not null) return AwayStep.Filing;
        if (!f.MissingTwice || f.ByHand) return AwayStep.LookingForPlan;
        if (f.SinceFiled is not null) return AwayStep.FilingUnknown;
        return !f.CanFile ? AwayStep.PlanByHand : f.SeenDiffered || f.AskFirst ? AwayStep.PlanGone : AwayStep.Filing;
    }
}
