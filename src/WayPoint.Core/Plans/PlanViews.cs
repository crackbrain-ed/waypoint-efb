using System.Text.Json.Serialization;

namespace WayPoint.Core.Plans;

public sealed record PlanFixView(string Ident, double Lat, double Lon, double? AltitudeFt, double? MinutesFromTakeOff);

public sealed record PlanView(
    string RequestId, DateTimeOffset MadeAt, DateTimeOffset PickedAt, string From, string To, bool OriginPlaced,
    string? Alternate, string? Callsign, string? AircraftIcao, string? Registration, double? InitialAltitudeFt,
    double? BlockFuelKg, double? TakeoffFuelKg, double? LandingFuelKg, int? PaxCount, bool Converted,
    PlannedTimes Times, IReadOnlyList<PlanFixView> Fixes)
{
    /// <summary>As the planner states it; null where it states none.</summary>
    public double? TripFuelKg { get; init; }
    /// <summary>Where the Charts button leads; null without both airports.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Charts { get; init; }
    /// <summary>The planner's PDF of this plan; null without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Ofp { get; init; }

    /// <summary>The plan's own runways, for a flight no ATIS is read for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginRunway { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DestinationRunway { get; init; }
}

public sealed record LatestPlanView(string RequestId, DateTimeOffset MadeAt, string From, string To, string Verdict);

/// <param name="State">current, otherFlight, <see cref="OtherInLoader"/> or cantTell.</param>
public sealed record PlanStatusView(string State, string Line)
{
    /// <summary>The program that loads the aircraft holds another plan. The page knows the state by this name.</summary>
    public const string OtherInLoader = OldNames.OtherInLoader;
}

/// <param name="State">idle, checking or failed.</param>
public sealed record PlanReadView(string State, string? Message, DateTimeOffset? At, LatestPlanView? Latest)
{
    /// <summary>What is known about the plan the aircraft gets; null while there is nothing to say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanStatusView? Status { get; init; }
}

/// <summary>On the booking ask, where a return to wayPoint looks for the booking.</summary>
/// <param name="Since">While it looks: since when.</param>
/// <param name="Why">What the latest look said: Ready, no booking for this flight; None, the site is at another airline; else why it was not read. Null: nothing yet.</param>
/// <param name="ByHand">The pilot books there, and the words say how.</param>
public sealed record BackView(bool Looks, DateTimeOffset? Since, Booking.Lists.ListsAt? Why, bool ByHand)
{
    /// <summary>A booking with this flight's airports is there, and it may be from before the flight. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unsure { get; init; }
}

/// <param name="Id">What <see cref="AskIds.Shown"/> gives for the ask.</param>
/// <param name="State">current, waiting, seen, done or skipped.</param>
/// <param name="Kind">seen: wayPoint closes it. done: the pilot does.</param>
public sealed record AskView(
    string Id, string State, string Kind, string Title, string Line, DateTimeOffset RaisedAt, DateTimeOffset? ClosedAt, string? Fact)
{
    /// <summary>The pilot may press Done: every ask of kind done, and every ask of the tracker.</summary>
    public bool CanDone { get; init; }
    /// <summary>Off blocks and the tracker still has to be started: the ask takes the bar with a warning.</summary>
    public bool Amber { get; init; }
    /// <summary>On the make-plan ask, while wayPoint's own browser has something to say: working, stopped or booked.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Window { get; init; }
    /// <summary>The ask's one filled button, named by what it does in wayPoint's window; null when the thing to do now is not there.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Open { get; init; }
    /// <summary>On the booking ask: a booking is there, or may be on its way, so nothing asks for a press.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MayBeBooked { get; init; }
    /// <summary>On the booking ask: a press may have booked and has no answer, so wayPoint only looks.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OpenPressView? OpenPress { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BackView? Back { get; init; }
    /// <summary>On the filing ask: the plan may be filed already, so nothing offers to file it again. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MayBeFiled { get; init; }
    /// <summary>The booking stopped and "Try again" may be offered; on the filing ask, wayPoint's window works again later. Left out when false.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanRetry { get; init; }
    /// <summary>Booked, and the plan did not come by itself: the press that reads it is the one to make now. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Reads { get; init; }
    /// <summary>One value is not the same on the page as in the flight: both sides, with the words around them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AskDifference? Differs { get; init; }
    /// <summary>On the filing ask: wayPoint's own limit, after which it files by itself. On the booking ask: the site has a fault, and wayPoint looks for the booking again then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Until { get; init; }
    /// <summary>The pilot's press was answered without the new plan: it may be pressed again. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Stalled { get; init; }
    /// <summary>On the booking ask: an older plan the pilot may take with "Use this plan". It never counts by itself.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfferedPlan? Offers { get; init; }
    /// <summary>wayPoint is about to connect or disconnect the client: the ask has one button, Stop.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AskCountdown? Countdown { get; init; }
    /// <summary>On the connect ask, only while another pilot is online with the callsign: whether "Connect anyway" may be pressed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Anyway { get; init; }
    /// <summary>The line is wayPoint's own about the client, shown in place of the page's. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Said { get; init; }
    /// <summary>"Start the rest" covers this start ask, which stands behind it. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool InRest { get; init; }
    /// <summary>Whose the open ask is now, as the one who made its line says it; null where its activity alone tells it.</summary>
    [JsonIgnore] public LeftTo? LeftTo { get; init; }
    /// <summary>The pilot stopped wayPoint at it, and knows that it is theirs now.</summary>
    [JsonIgnore] public bool StoppedByPilot { get; init; }
    /// <summary>While the ask is open and wayPoint does something for it: where that stands. Left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AskActivity? Activity { get; init; }
}

/// <summary>Pilot: the line names what to do or to press. WayPoint: it goes on by itself, now or after what it waits for.</summary>
public enum LeftTo { Pilot, WayPoint }

/// <param name="Of">flight: this flight's own. earlier: an earlier flight's at the same site. note: wayPoint can't read whether there is one.</param>
/// <param name="Button">What the airline calls the button that was pressed.</param>
/// <param name="At">Its time, which "No booking there" gives back: the word is about this press alone. Null where wayPoint can't tell it.</param>
/// <param name="MayEnd">"No booking there" may be said now.</param>
public sealed record OpenPressView(string Of, string Button, DateTimeOffset? At, bool MayEnd);

/// <summary>Where an action of wayPoint's stands. A name of the core's own, a time and a number: never what a page or a window showed.</summary>
/// <param name="At">The core's own state, by its name.</param>
/// <param name="Since">When that state began. The flow has no clock: the session sets it.</param>
/// <param name="SlowAfter">In seconds: the core's own limit for the state. Left out where it has none.</param>
public sealed record AskActivity(
    string At, DateTimeOffset? Since = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? SlowAfter = null)
{
    /// <summary>At noticesFirst: how many the airline wants the pilot to read; left out when that is not known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Notices { get; init; }

    public static AskActivity Of(Enum at, TimeSpan? longest) =>
        new(System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(at.ToString()), SlowAfter: (int?)longest?.TotalSeconds);
}

public sealed record OfferedPlan(string RequestId, string From, string To, DateTimeOffset MadeAt);

/// <param name="Said">What wayPoint did not do, and why.</param>
/// <param name="Then">What the pilot does about it, without naming a button.</param>
public sealed record AskDifference(string Said, string Then, AskDifferenceSide Here, AskDifferenceSide There);

/// <param name="Value">Null or empty: the field is empty there.</param>
public sealed record AskDifferenceSide(string Name, string? Value);

public sealed record AskCountdown(int Round, int SecondsLeft)
{
    /// <summary>For a notification's words; the page has them in the ask.</summary>
    [JsonIgnore] public NetworkClient.ClientNames Names { get; init; } = NetworkClient.ClientNames.Unknown;
}

/// <param name="State">waiting, matches, differs or cantTell.</param>
/// <param name="DistanceNm">From the plan's origin, when the aircraft is elsewhere.</param>
public sealed record CheckView(string Id, string State, string Note, double? DistanceNm = null);

/// <param name="State">absent, notYet, unavailable, called, running, done or cantTell.</param>
public sealed record LoadItemView(string State, string Words);

/// <summary>What the program that loads the aircraft says.</summary>
public sealed record LoaderView(bool Answering, string? Phase);

/// <param name="Boarded">Once boarding is done its last count, held; null when none above 0 was (can't tell).</param>
/// <param name="FuelNowKg">The sim's fuel, only once a refuel proved it rising; else null (can't tell).</param>
/// <param name="FuelPlanKg">The plan's block fuel: the target. More than planned is shown as it is.</param>
/// <param name="CargoPercent">The cargo, 1 to 100, while boarding runs; 100 once boarding is done; else null (can't tell).</param>
public sealed record LoadingView(
    LoadItemView Boarding, LoadItemView Refuel, int? Boarded, int? PaxPlanned, double? FuelPlanKg, [property: System.Text.Json.Serialization.JsonPropertyName(OldNames.Loader)] LoaderView? Loader,
    double? FuelNowKg = null, int? CargoPercent = null)
{
    /// <summary>What the ground handling says of its pushback: called or running, else null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Plugins.Contracts.HandlingState? Pushback { get; init; }

    /// <summary>The loading program gets the aircraft ready and has not begun to load it. Left out when false.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Preparing { get; init; }
}
