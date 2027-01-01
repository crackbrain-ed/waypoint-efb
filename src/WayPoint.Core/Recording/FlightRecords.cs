using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Recording;

public enum FlightStatus { Open, Interrupted, Completed, Incomplete }
public enum InterruptionCause { SimClosed, FlightReplaced, CoreRestart }
public enum EventKind
{
    PauseOn, PauseOff, SilentFrom, SilentTo, Interrupted, PickedUp, Resumed, AskSeen, AskDone, AskSkipped, PlanPicked, AirportsChanged, NetworkForgotten, PlanPressed, BookingStep,
    [System.Text.Json.Serialization.JsonStringEnumMemberName(OldNames.TrackerPressed)] TrackerPressed,
    TakeOffRejected,
}

/// <summary>What interrupts a flight. A pause is an event of the flight, and never a row of its own.</summary>
public enum GapKind { Away, NoContact, Paused }

/// <summary>What the ground handling does at the stand, and the pushback.</summary>
public enum StandService { Boarding, Fuel, Catering, Pushback }

/// <summary>Who said when a service ran: the ground handling, or the program that loads the aircraft.</summary>
public enum ServiceSource { Handling, Loading }

/// <summary>What was online where the aircraft was: a position of this kind, none that was seen, or not known. Not known is never none.</summary>
public enum AtcKind { Centre, Approach, Tower, NoneSeen, Unknown }

public enum RecorderState { Idle, Recording, Waiting, Failed }

/// <summary>What the session needs to carry on after a restart, beyond the columns.</summary>
public sealed record SavedState
{
    public DetectorState Detector { get; set; } = new();

    /// <summary>0 = confirmed. Above 0: recorded while the question is unanswered.</summary>
    public int Segment { get; set; }
    public InterruptionCause? SegmentCause { get; set; }
    public DateTimeOffset? RecordingSince { get; set; }

    /// <summary>First sample of the current segment, and the aircraft seen in it.</summary>
    public DateTimeOffset? SegmentFirstAt { get; set; }
    public string? SegmentTitle { get; set; }

    /// <summary>Every segment holding a different flight that moved or ran an engine, oldest first.</summary>
    public List<KeptSegment> Kept { get; set; } = [];

    /// <summary>First sample recorded since a core restart: End as incomplete drops those.</summary>
    public DateTimeOffset? DroppedSince { get; set; }

    /// <summary>The flight reached On stand while the question was open: nothing more is recorded.</summary>
    public bool Stopped { get; set; }

    /// <summary>The segment in which the flight reached On stand, kept when a later flight is put under the question.</summary>
    public int? LandedSegment { get; set; }

    /// <summary>The last reading that is the flight's own, once it was interrupted. Null in older files.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OwnPlace? OwnLast { get; set; }

    /// <summary>The segments recorded where this flight can't be, oldest first. Resume takes none of them. Null in older files and while there is none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ElsewhereSegment>? Elsewhere { get; set; }

    /// <summary>A version before 1.0.19 read it parked under the question: its report waits for "Send it", also after more restarts.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StoodInOlder { get; set; }

    /// <summary>
    /// Kept when a detector that had seen the aircraft airborne is thrown away: the flight may have no stage row
    /// that says it flew. Empty in older files, where only the rows tell.
    /// </summary>
    public List<FlownMark> Flown { get; set; } = [];

    /// <summary>The flight's emergencies, oldest first. Null in older files and without one.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Emergency>? Emergencies { get; set; }

    /// <summary>What is passed on to the planner. Null in older files: it then reads as the typed airports alone.</summary>
    public Session.FlightValues? Values { get; set; }

    /// <summary>The flight's plugins by role, as its start has them: written and read with the flight. Null in older files and for a scenario whose id says them.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FlightPlugins? Plugins { get; set; }

    /// <summary>What the pilot chose on Start for the plan. Null in older files and for a flight with no plan.</summary>
    public Aircraft.FlightPick? Pick { get; set; }

    /// <summary>Where the logbook last saw the pilot arrive, read at Start of an airline flight. Null when not known.</summary>
    public string? LastArrival { get; set; }

    /// <summary>The last time the pilot stepped away from the network. Null in older files and for a flight without one.</summary>
    public NetworkClient.AwayRecord? Away { get; set; }

    /// <summary>Every stretch flown off the network, oldest first. Empty in older files and for a flight without one.</summary>
    public IReadOnlyList<NetworkClient.AwayStretch> Aways { get; set; } = [];

    /// <summary>wayPoint's press of Create Booking, and the booking seen. Null in older files and for a flight without either.</summary>
    public BookingRecord? Booking { get; set; }

    /// <summary>What was seen of the booking as the tracker starts. Null in older files and before that.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Session.BookingStanding? Standing { get; set; }

    /// <summary>That the network showed the flight's plan, and when it was gone from there. Null in older files and before that.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Session.PlanStanding? PlanStanding { get; set; }

    /// <summary>
    /// A silence, restart or reload of an active flight ended where wayPoint can't tell that the aircraft stayed: it may
    /// have left the blocks unseen, so the flight can no longer be cancelled.
    /// </summary>
    public bool MovedUnseen { get; set; }

    /// <summary>wayPoint stopped with the aircraft in the air, and nothing else has hidden it since.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnlyRestartHid { get; set; }

    /// <summary>The sim went silent with the aircraft in the air, and no reading has come since.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SilentInAir { get; set; }

    /// <summary>When the sim's program was started that is read. Null when that can't be told, and in older files: then a restart can't tell it is the same one.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? SimStartedAt { get; set; }

    /// <summary>The tracker followed a flight already at Dispatch, and none was started in it since: its report is the pilot's to send.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool TrackedBefore { get; set; }

    /// <summary>The landing was concluded, and more than wayPoint's own restart hid it: its report is the pilot's to send.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LandingUnknown { get; set; }

    /// <summary>What was seen after off blocks that leaves the report to the pilot. Null in older files and while there is nothing.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ReportMarks? ReportMarks { get; set; }

    /// <summary>Where the aircraft last stood before off blocks. Null while that is not known, and in older files.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public BlocksPlace? LeftFrom { get; set; }

    /// <summary>The stands it left and came to, and the runway of each take-off and landing; read them through <see cref="StoredFlight.PlacesKept"/>. Null in older files and while none was read.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<StagePlace>? Places { get; set; }

    /// <summary>How far the taxi to the runway has come. Null in older files, outside of that taxi and while nothing tells it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Places.TaxiWay? Way { get; set; }

    /// <summary>How and where the flight ended, and who said so. Null while it goes on, where nobody judged it, and in older files.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Session.FlightEnd? End { get; set; }

    /// <summary>What the pilot corrected of its end and its report, beside what was seen: read through <see cref="Session.EndJudge.Told"/>. Null in older files and while nothing was.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Session.EndCorrection? Corrected { get; set; }

    /// <summary>What the pilot said to the question at its end, and when. Null while nothing was said, and in older files.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Session.EndAnswer? EndAnswer { get; set; }

    /// <summary>How far its end has come beyond the report, the answer and the client. Null until it is finished, and in older files.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Session.EndKept? Ended { get; set; }

    /// <summary>What became of its report. Null while it flies, for a flight without a tracker and in older files: read it through <see cref="Session.FlightReport.Of"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Session.FlightReport? Report { get; set; }

    /// <summary>Where it had landed and parked before it flew on. Null in older files and for a flight with one landing.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LandedBefore? FirstLanding { get; set; }

    /// <summary>Whether it goes back or to another airport than booked: what was asked and what the pilot said. Null in older files and while neither was.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Session.GoingRecord? Going { get; set; }

    /// <summary>The programs wayPoint starts for this flight. Null in older files and when none are started.</summary>
    public StartRun? Starts { get; set; }

    /// <summary>The filing this flight may make by itself, and its one press. Null in older files and off the network.</summary>
    public FilingRecord? Filing { get; set; }

    /// <summary>The connect and disconnect wayPoint used up. Null in older files and while neither was.</summary>
    [System.Text.Json.Serialization.JsonPropertyName(OldNames.Client)]
    public ClientRecord? Client { get; set; }

    /// <summary>The programs whose tick the pilot took away during this flight: their steps are the pilot's until it is over. Not in the file while there are none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? TakenOff { get; set; }
}

/// <param name="Airport">Null: away from any airport, or not known.</param>
/// <param name="FlownOn">It was in the air again after that, or was next read at its destination. A taxi to another stand is no other landing.</param>
public sealed record LandedBefore(string? Airport, DateTimeOffset? At,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool FlownOn = false);

public sealed record BlocksPlace(double Lat, double Lon);

/// <summary>
/// The place at which a stage began, as the sim names it: the stand left (TaxiOut), returned to (Prepare) or parked on (OnStand), or the
/// runway of the take-off (Climb). The time is the row's own.
/// </summary>
/// <param name="Seq">Of the stage row.</param>
/// <param name="Airport">Null: not known, as for a stand of an older file.</param>
/// <param name="RollBegan">Of a runway only; null when that was not seen.</param>
public sealed record StagePlace(long Seq, string Name,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Airport = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? RollBegan = null);

/// <summary>Who said that it is an emergency: the pilot's press, or the code sent to the network.</summary>
public enum EmergencyBy { Pilot, Network }

/// <param name="To">Null while it is on, and where its end was not seen.</param>
public sealed record Emergency(DateTimeOffset From, DateTimeOffset? To, EmergencyBy By)
{
    /// <summary>The network showed its code last, or the pilot ended it, and no other code was seen since.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Coded { get; init; }
}

/// <summary>The detail of <see cref="EventKind.TakeOffRejected"/>, whose time is when the aircraft was slow again.</summary>
/// <param name="TopKt">Over the ground; null when the roll was not read from its beginning.</param>
/// <param name="Runway">Null where it was not read, as the airport.</param>
public sealed record RejectedRoll(DateTimeOffset? Began, double? TopKt, string? Runway, string? Airport)
{
    public string ToDetail() => System.Text.Json.JsonSerializer.Serialize(this, System.Text.Json.JsonSerializerOptions.Web);

    /// <summary>Null for an event of another kind, or one that can't be read.</summary>
    public static RejectedRoll? Of(EventRow row)
    {
        if (row is not { Kind: EventKind.TakeOffRejected, Detail: { } detail }) return null;
        try { return System.Text.Json.JsonSerializer.Deserialize<RejectedRoll>(detail, System.Text.Json.JsonSerializerOptions.Web); }
        catch (System.Text.Json.JsonException) { return null; }
    }
}

/// <summary>Only what was seen: a fact that could not be read sets none.</summary>
/// <param name="SlewedDown">Only read, for older flights: see <see cref="Slewed"/>.</param>
/// <param name="Interrupted">The sim closed, or its flight was replaced. wayPoint's own restart is none.</param>
public sealed record ReportMarks(bool TrackedLate = false, bool SlewedDown = false, bool Interrupted = false, bool Froze = false, bool TrackerGone = false)
{
    /// <summary>The first slew after the take-off, but for one that corrects the parking at the destination. It is never taken back.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SlewStart? Slewed { get; init; }

    public static ReportMarks? Both(ReportMarks? a, ReportMarks? b) => a is null || b is null ? a ?? b
        : new(a.TrackedLate || b.TrackedLate, a.SlewedDown || b.SlewedDown, a.Interrupted || b.Interrupted, a.Froze || b.Froze, a.TrackerGone || b.TrackerGone) { Slewed = a.Slewed ?? b.Slewed };
}

/// <param name="Lat">Null: not known.</param>
/// <param name="LandedElsewhere">It had landed before, and not at its destination.</param>
public sealed record SlewStart(double? Lat, double? Lon, bool LandedElsewhere);

/// <param name="PlanId">The plan the filing ask was first raised for: only that one can ever be filed by itself.</param>
/// <param name="PressedAt">Written before the click of File Plan.</param>
public sealed record FilingRecord(string PlanId, DateTimeOffset? PressedAt)
{
    /// <summary>With the press: what it filed.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FiledFlight? Of { get; init; }

    /// <summary>The press was made for a flight that was stopped or has ended, and this one takes its plan: it is not made again.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Before { get; init; }

    /// <summary>The pilot opened the filing page themselves: whether it was filed is not known, and wayPoint never presses.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ByHand { get; init; }

    /// <summary>The plan may be filed, by wayPoint's press or by the pilot.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool MayBeFiled => PressedAt is not null || ByHand;
}

/// <summary>The flight a press filed.</summary>
/// <param name="MadeAt">When its plan was made: a filing after that is of this press.</param>
public sealed record FiledFlight(string? Callsign, string From, string To, DateTimeOffset? Departure, DateTimeOffset MadeAt)
{
    /// <summary>Less than the gap between a daily flight and the next: a plan made again may leave after midnight.</summary>
    private static readonly TimeSpan OneDay = TimeSpan.FromHours(12);

    public static FiledFlight Of(Plans.PlanSummary plan) => new(plan.Callsign, plan.Origin.Icao, plan.Destination.Icao, plan.Times.EstOut, plan.MadeAt);

    /// <summary>What one side does not say does not make it another flight; the route alone is no flight.</summary>
    public bool Same(Plans.PlanSummary plan) => (Callsign, Departure) is not (null, null) && (From, To) == (plan.Origin.Icao, plan.Destination.Icao)
        && (Callsign is null || plan.Callsign is null || Callsign.Equals(plan.Callsign, StringComparison.OrdinalIgnoreCase))
        && (Departure is not { } left || plan.Times.EstOut is not { } leaves || left.UtcDateTime.Date == leaves.UtcDateTime.Date || (left - leaves).Duration() < OneDay);
}

/// <summary>A step is used when its command was sent or the pilot stopped it. Written before the command.</summary>
public sealed record ClientRecord(DateTimeOffset? ConnectUsedAt, DateTimeOffset? DisconnectUsedAt)
{
    /// <summary>The pilot stopped the disconnect, which is used with it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LeftOn { get; init; }

    /// <summary>When it was first seen off after the flight, whoever disconnected it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? OffAt { get; init; }
}

/// <param name="PressedAt">Written before the click. Null when the pilot booked alone.</param>
/// <param name="RetryAt">Counts without PressedAt alone: the press was not made, and one may be made after a look that finds no booking.</param>
/// <param name="Again">Written by older versions: an earlier press may have booked too.</param>
/// <param name="PilotBooked">The pilot said "I've booked it", and has not asked for wayPoint's booking since. Older versions read a record without a press.</param>
public sealed record BookingRecord(DateTimeOffset? PressedAt, string? Number, DateTimeOffset? BookedAt, DateTimeOffset? RetryAt = null, bool Again = false,
    bool PilotBooked = false)
{
    /// <summary>The flight was started with this booking, read as open: wayPoint neither made it nor may make another.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Found { get; init; }

    /// <summary>With <see cref="Found"/>: the plan the booking's page links to.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PlanId { get; init; }

    /// <summary>The pilot went on while nobody could see whether a booking is open. It goes with "Book it for me" after a look that found none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unseen { get; init; }

    /// <summary>For older versions, and of them: the pilot said that the report of the flight is sent.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReportSaid { get; init; }

    /// <summary>A booking that is known to be there.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Known => Found || Number is not null;

    /// <summary>The number is in no log.</summary>
    public override string ToString() => nameof(BookingRecord);
}

/// <param name="Held">Nothing of it is started yet: the flight's booking, plan or filing is still to be seen.</param>
public sealed record StartRun(IReadOnlyList<StartMark> Tools, bool Held = false);

/// <summary>States are stored as words; one that is not known reads as left, stopped.</summary>
/// <param name="Tool">A tool's id, or the id of an app of the pilot's.</param>
/// <param name="Name">Set for an app alone.</param>
/// <param name="HasOptions">The app has start options. That it has them, never what they are. False in older files.</param>
public sealed record StartMark(
    string Tool, string State, string? Why, DateTimeOffset? TriedAt, DateTimeOffset RaisedAt, DateTimeOffset? ClosedAt,
    string? ClosedHow, string? Fact, string? Name = null, bool AfterSim = false, bool HasOptions = false);

/// <param name="Grounded">Null when it can't be told.</param>
/// <param name="HeightFt">Above the ground. Null where it was not read.</param>
public sealed record OwnPlace(double Lat, double Lon, DateTimeOffset At, bool? Grounded, double? HeightFt = null);

/// <param name="Since">The flight's last own reading before it.</param>
/// <param name="Until">The first reading back at the flight's place. Null until then.</param>
public sealed record ElsewhereSegment(int Segment, DateTimeOffset Since, DateTimeOffset? Until);

/// <param name="Seq">The next stage seq at that moment: stage rows from it on came after the flying.</param>
public sealed record FlownMark(int Segment, long Seq);

/// <summary>A different flight recorded while the question is open. End as incomplete keeps it.</summary>
public sealed record KeptSegment
{
    public required int Segment { get; init; }
    public required DateTimeOffset FirstAt { get; init; }
    public string? Title { get; init; }
    public bool Completed { get; set; }

    /// <summary>Set once a later close or load has taken its place.</summary>
    public DateTimeOffset? ReplacedAt { get; set; }
    public InterruptionCause? ReplacedBy { get; set; }
}

/// <summary>What was typed when Start was pressed. Null for a flight that began by itself.</summary>
/// <param name="At">To the millisecond, as the file keeps it.</param>
public sealed record StartInfo(string Scenario, string From, string? To, DateTimeOffset At)
{
    /// <summary>The flight's plugins by role, where its scenario does not mean the same ones for good. Read them through <see cref="Setup.ScenarioTable.Of(StartInfo)"/>.</summary>
    public FlightPlugins? Plugins { get; init; }
}

/// <summary>An airport at the position a plan gave.</summary>
public sealed record AirportSeen(string Icao, double Lat, double Lon, DateTimeOffset PlanMadeAt, string? Name = null);

/// <summary>A finished flight, as the list of recent flights shows it.</summary>
public sealed record RecentFlight(
    string Id, FlightStatus Status, StartInfo? Start, string? AircraftTitle, DateTimeOffset StartedAt,
    DateTimeOffset? OnBlocksAt, DateTimeOffset? EndedAt, FlightStage? LastStage, Session.FlightEnd? End = null);

/// <summary>A flight of the logbook before this one, with what names its aircraft type.</summary>
public sealed record EarlierFlight(string Id, string? Title, string? Type)
{
    /// <summary>As <see cref="Session.EndJudge.WasStopped"/> has it: listed, and not counted.</summary>
    public bool Stopped { get; init; }
}

/// <summary>How far from the centreline a completed flight landed, plus to the right, and on which runway, as it is kept.</summary>
/// <param name="Runway">Its code: see <see cref="Insights.RunwayMatch.Code"/>.</param>
/// <param name="Method">Of the runway and of the centreline.</param>
public sealed record LandingOff(string FlightId, double Runway, double CentrelineFt, (string Runway, string Centreline) Method);

/// <summary>A recorded position and when it was read.</summary>
public sealed record TrackPlace(double Lat, double Lon, DateTimeOffset At);
/// <summary>Null where no sample has a position.</summary>
public sealed record TrackEnds(TrackPlace? First, TrackPlace? Last);

/// <summary>A goal the pilot chose or a note the pilot muted. <paramref name="Kind"/> is goal or mute.</summary>
/// <param name="Until">When a mute ends; null is for good, and always null for a goal.</param>
/// <param name="BandFrom">This and the next: the touchdown rate band of a landing rate goal, ft/min.</param>
public sealed record CoachingRow(string Kind, string Topic, DateTimeOffset At, DateTimeOffset? Until, double? BandFrom, double? BandTo);

/// <summary>A session brought in from elsewhere: no flight of wayPoint's.</summary>
public sealed record ImportedSession(HistorySession Session, string Source, DateTimeOffset ImportedAt);

/// <summary>Something another service holds about the flight: a time, where it came from and when it was read.</summary>
/// <param name="Kind">The network's id, then Filing, Connected or Disconnected.</param>
public sealed record ExternalRecord(string Kind, DateTimeOffset At, string Source, DateTimeOffset FetchedAt, bool Imported, string Detail);

/// <summary>A check as it stood at off blocks. <paramref name="Compared"/> is JSON: the two values and their sources.</summary>
public sealed record CheckRow(string Id, string State, string Note, string? Compared, string? Answer, DateTimeOffset At);

public sealed record AskRow(string Id, string Kind, DateTimeOffset RaisedAt, DateTimeOffset? ClosedAt, string? ClosedHow, string? Fact);

public sealed record NetworkRows(IReadOnlyList<ExternalRecord> External, IReadOnlyList<CheckRow> Checks, IReadOnlyList<AskRow> Asks)
{
    public static NetworkRows None { get; } = new([], [], []);
}

/// <summary>What is remembered of a cancelled flight, so its plan is never taken for another one.</summary>
public sealed record CancelledFlight(DateTimeOffset At, string StaticId, bool Airline, IReadOnlyList<string> RequestIds)
{
    /// <summary>The number of its booking, where it was known: the booking stays at the airline.</summary>
    public string? Booking { get; init; }

    /// <summary>The press that filed it, where one was made: the filing stays on the network.</summary>
    public FilingRecord? Filing { get; init; }

    /// <summary>The number is in no log.</summary>
    public override string ToString() => nameof(CancelledFlight);
}

/// <summary>The plan picked up for a flight, with the planner's document as it was read.</summary>
public sealed record PlanRecord(string RequestId, string? StaticId, DateTimeOffset MadeAt, DateTimeOffset PickedAt, string RawJson);

public sealed record StoredFlight
{
    public required string Id { get; init; }
    public FlightStatus Status { get; set; }
    public required string Source { get; init; }
    public string? AircraftTitle { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset? LastSavedAt { get; set; }
    public bool Active { get; set; }
    public DateTimeOffset? InterruptedAt { get; set; }
    public InterruptionCause? InterruptionCause { get; set; }
    public DateTimeOffset? ResumeRequestedAt { get; set; }
    public SavedState State { get; set; } = new();
    public StartInfo? Start { get; set; }
    public PlanRecord? Plan { get; set; }
    /// <summary>Replaced whole on a change, as <see cref="Plan"/> is.</summary>
    public IReadOnlyList<ExternalRecord> External { get; set; } = [];
    public IReadOnlyList<CheckRow> Checks { get; set; } = [];
    public IReadOnlyList<AskRow> Asks { get; set; } = [];

    /// <summary>Filled when loaded and kept up to date by the session; rows are written through batches.</summary>
    public List<StageRow> Stages { get; init; } = [];
    /// <summary>The places that were read, each with its stage row, in the order they came.</summary>
    public IEnumerable<(StageRow Row, StagePlace Place)> PlacesKept() => (State.Places ?? []).Join(Stages, p => p.Seq, r => r.Seq, (place, row) => (row, place));
    /// <summary>Its times away from the network and without contact with the sim. Replaced whole on a change, as <see cref="External"/> is.</summary>
    public IReadOnlyList<GapRow> Gaps { get; set; } = [];
    /// <summary>When the services at the stand and the pushback ran, a row for each run. Replaced whole on a change, as <see cref="Gaps"/> is.</summary>
    public IReadOnlyList<ServiceRow> Services { get; set; } = [];
    /// <summary>
    /// The ATC online where the aircraft was. Empty is "can't tell", never none: offline, or before it was kept. Replaced whole on a
    /// change, as <see cref="Gaps"/> is.
    /// </summary>
    public IReadOnlyList<AtcSpanRow> Atc { get; set; } = [];
    public long NextSampleSeq { get; set; }
    public long NextStageSeq { get; set; }
    public long NextEventSeq { get; set; }
}

public sealed record TrackRow(long Seq, DateTimeOffset At, bool Paused, int Segment, SimSample Sample);
public sealed record StageRow(long Seq, FlightStage? Stage, DateTimeOffset? At, StageBasis Basis, DateTimeOffset NoticedAt, int Segment);
/// <param name="To">Null while it lasts. A flight that is over has none open: the file ends it at the last sample.</param>
/// <param name="Stage">The stage at its start; null when it can't be told.</param>
/// <param name="Segment">Of a loss of contact: the segment recorded after it, so it goes where those rows go.</param>
public sealed record GapRow(GapKind Kind, DateTimeOffset From, DateTimeOffset? To, FlightStage? Stage, int Segment);
/// <param name="Service">Null for a phase of the loading program, which names no service.</param>
/// <param name="From">When it was seen to begin; null when it was under way before that could be seen.</param>
/// <param name="To">When it was seen done; null when that was not seen, also once the flight is over.</param>
/// <param name="Phase">Of the loading program, in its own word: text from outside.</param>
public sealed record ServiceRow(ServiceSource Source, StandService? Service, DateTimeOffset? From, DateTimeOffset? To, string? Phase = null)
{
    /// <summary>Which run of its service, from 1. One over <see cref="Plans.ServiceWatch.MaxRuns"/> stands alone and empty: they were too many to be told.</summary>
    public int Run { get; init; } = 1;
    /// <summary>It is over, whatever is seen later: the next run began, or contact with what it was read from was lost by a restart or a sim that closed.</summary>
    public bool Final { get; init; }
    /// <summary>Null, "can't tell", unless both ends were seen.</summary>
    public TimeSpan? Length => From is { } from && To is { } to && to >= from ? to - from : null;
}
/// <summary>What was online where the aircraft was, for a time. Two positions may be online at once.</summary>
/// <param name="Callsign">Of the position, without the part a controller may choose; null without one.</param>
/// <param name="Name">The position's own, where the network's data has one that may be kept.</param>
/// <param name="AtAirport">Near the departure, the destination or the place of the landing, whose position it is; else the aircraft was likely in its outline, which has no heights.</param>
/// <param name="To">Null while it lasts.</param>
public sealed record AtcSpanRow(AtcKind Kind, string? Callsign, string? Name, bool AtAirport, DateTimeOffset From, DateTimeOffset? To);
public sealed record EventRow(long Seq, DateTimeOffset At, EventKind Kind, string? Detail, int Segment);

public sealed record FlightBatch(StoredFlight Flight, IReadOnlyList<TrackRow> Samples, IReadOnlyList<StageRow> Stages, IReadOnlyList<EventRow> Events)
{
    /// <summary>Set when the plan is to be written with the rest, in the same transaction.</summary>
    public PlanRecord? Plan { get; init; }
    /// <summary>The flight was held anew: its rows are deleted first, in the same transaction.</summary>
    public bool Replace { get; init; }
    /// <summary>Set when the flight's external records, checks or asks are to be written with the rest.</summary>
    public NetworkRows? Network { get; init; }
    /// <summary>Set when the flight's stretches are to be written with the rest: they replace those in the file.</summary>
    public IReadOnlyList<GapRow>? Gaps { get; init; }
    /// <summary>The same for the times of the services.</summary>
    public IReadOnlyList<ServiceRow>? Services { get; init; }
    /// <summary>The same for the ATC along the way.</summary>
    public IReadOnlyList<AtcSpanRow>? Atc { get; init; }
}

/// <summary>A segment of an interrupted flight that becomes a flight of its own.</summary>
public sealed record SplitFlight(StoredFlight Flight, int Segment);

/// <summary>What Resume writes, all or nothing.</summary>
public sealed record ResumeBatch(StoredFlight Flight, IReadOnlyList<EventRow> Events)
{
    /// <summary>Seq numbers of stage rows that turned out to be wrong.</summary>
    public IReadOnlyList<long> DroppedStages { get; init; } = [];

    /// <summary>The last segment that is this flight's, or null when every segment is.</summary>
    public int? LastSegment { get; init; }

    /// <summary>Flights of their own, from segments above <see cref="LastSegment"/> or among <see cref="Elsewhere"/>.</summary>
    public IReadOnlyList<SplitFlight> Later { get; init; } = [];

    /// <summary>Segments that are not this flight's: what no flight of <see cref="Later"/> takes is deleted.</summary>
    public IReadOnlyList<int> Elsewhere { get; init; } = [];
}

/// <summary>One flight's approach on fixed distances, kept so that the last ten can be drawn without reading every sample again.</summary>
/// <param name="Method">How it was worked out; one of another method is worked out again.</param>
/// <param name="Reason">Why there are no points (a reason of <see cref="Insights.Reasons"/>), or null.</param>
/// <param name="TouchdownSpeedKt">The indicated speed at the wheel contact.</param>
/// <param name="Points">From far to near. A point with no values marks a gap in the recording.</param>
public sealed record ApproachRecord(
    string Method, string? Reason, double? TouchdownSpeedKt, string? FlapsReason, string? GearReason,
    IReadOnlyList<Session.ApproachPoint> Points);

/// <summary>
/// What the briefing said of a flight, for its summary later on. Values, a waypoint's name from the pilot's own plan, and in
/// <see cref="AtLanding"/> two texts from outside, which no page and no route shows.
/// </summary>
public sealed record BriefingRecord
{
    /// <summary>Whose <see cref="Storms"/>, <see cref="Report"/> and <see cref="AtLanding"/> are: the airport the pilot said. Null: the booked one's.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Airport { get; init; }
    /// <summary>Thunderstorms forecast at the destination around the arrival.</summary>
    public StormSpell? Storms { get; init; }
    /// <summary>The stretch of the route a turbulence warning covered.</summary>
    public RoughStretch? Rough { get; init; }
    /// <summary>The last arrival report read before the landing.</summary>
    public LastReport? Report { get; init; }
    /// <summary>
    /// The plan on whose route a read had a turbulence warning without its level or place, or null. A later read without that
    /// warning doesn't take it back: the pilot was told.
    /// </summary>
    public string? RoughUnplacedOn { get; init; }
    /// <summary>The same for one with its level and place. Without a <see cref="Rough"/> the aircraft was never seen in it.</summary>
    public string? RoughToldOn { get; init; }
    /// <summary>Kept once, at the landing. Null for a flight from before it was kept, and when wayPoint was not there at the landing.</summary>
    public ToldAtLanding? AtLanding { get; init; }
}

/// <summary>What was told for the landing.</summary>
/// <param name="At">When the flight had landed.</param>
/// <param name="ForecastRead">The destination's forecast was read and reaches the landing: only then "no storms told" may be said.</param>
/// <param name="WarningsRead">
/// Every warning was read and the plan could place them, and in no read of the flight was one of turbulence on the route without
/// its level or place: only then "no rough air told" may be said.
/// </param>
public sealed record ToldAtLanding(DateTimeOffset At, bool ForecastRead, bool WarningsRead)
{
    /// <summary>The destination's forecast as received.</summary>
    public ToldText? Forecast { get; init; }
    /// <summary>The destination's last report as received; null where it came from an ATIS.</summary>
    public ToldText? Report { get; init; }
    /// <summary>What was read of the last ATIS. A person writes it, so none of its text is here.</summary>
    public ToldAtis? Atis { get; init; }
}

/// <param name="MadeAt">By its own words; null when it doesn't say.</param>
/// <param name="Text">As it came, no longer than <see cref="Longest"/>. From outside: never to be drawn as anything but text.</param>
public sealed record ToldText(DateTimeOffset? MadeAt, DateTimeOffset? ReadAt, string Text)
{
    public const int Longest = WeatherLimits.LongestText;

    public static string? Cut(string? text) => text is null or "" ? null : text.Length <= Longest ? text
        // Half a character is none.
        : text[..(char.IsHighSurrogate(text[Longest - 1]) ? Longest - 1 : Longest)];
}

/// <param name="WeatherTold">Rain, storms and the like were told, or that there are none.</param>
/// <param name="Weather">Values only.</param>
public sealed record ToldAtis(DateTimeOffset? MadeAt, DateTimeOffset? ReadAt, bool WeatherTold, WeatherReport Weather, IReadOnlyList<string> Landing, IReadOnlyList<string> Departure);

public sealed record StormSpell(DateTimeOffset From, DateTimeOffset To);
/// <param name="Near">The waypoint of the plan nearest to it.</param>
public sealed record RoughStretch(string Near, DateTimeOffset From, DateTimeOffset To)
{
    /// <summary>The plan it was told on, and from where to where along that plan's route it was told. Null where that was not kept, or the plan was another one later.</summary>
    public string? On { get; init; }
    public double? FromNm { get; init; }
    public double? ToNm { get; init; }
}
/// <param name="Source">atis, or the id of the plugin with the sim's weather.</param>
/// <param name="Rain">light, moderate, heavy, or null for none.</param>
public sealed record LastReport(string Source, DateTimeOffset At, string? Rain, bool Storms, double? GustKt);

/// <summary>One raw real-world row. Gone when the days its source allows (<see cref="RealAnswerRules"/>) are over.</summary>
public sealed record RealRow(string Provider, string Kind, string Body, string? Attribution, DateTimeOffset ReceivedAt);

/// <summary>
/// What the real-world lookup of a flight came to. Only derived values: number, type, day, route and the comparison
/// words. Times of day, registrations, runways, ids and positions stay in the raw rows and go with them. Where
/// number, type and day are the source's answer, they are cleared with them too (<see cref="RealAnswers"/>).
/// </summary>
/// <param name="LookedAt">When the answer was received; when it was asked for, if there was none.</param>
/// <param name="Source">The source's key.</param>
/// <param name="Outcome">found, route, none or cantTell.</param>
/// <param name="Why">ceiling, badKey, noCredits, rateLimited, dailyLimit, unreachable, badAnswer, noKey, noCallsign, settingsUnread,
/// storeUnavailable, or null.</param>
public sealed record TwinRecord(
    DateTimeOffset LookedAt, string Source, string Outcome, string? Why, string? Number, string? Type, DateOnly? Day,
    string? Route, bool RetryUsed, bool LiveLooked, bool FullFetched, int FullTries, RealComparisonRecord? Comparison, DateOnly? PlannedDay = null);
