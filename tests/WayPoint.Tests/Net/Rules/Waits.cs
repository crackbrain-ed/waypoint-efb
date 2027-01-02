using WayPoint.Core.Booking;
using WayPoint.Core.Closing;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;

namespace WayPoint.Tests.Net;

/// <param name="First">The state names it as the one to answer now.</param>
/// <param name="Says">It has words of its own.</param>
/// <param name="Beside">There is a way on beside its main step.</param>
/// <param name="Begins">wayPoint does it by itself in a moment, so it is counted nowhere yet.</param>
internal sealed record Asked(string At, bool First, bool Says, bool Beside, bool Begins = false);

/// <param name="On">What it waits on, as the state says it; null where the state says nothing.</param>
/// <param name="Until">The state says until when.</param>
/// <param name="Limits">The waits of the table it may take, one after another; empty for one the table does not know.</param>
internal sealed record Waiting(string At, string? On, bool Until, params string[] Limits)
{
    /// <summary>The pilot is waited for, and wayPoint goes on by itself after it.</summary>
    public bool Pilot { get; init; }
    /// <summary>The state names it as the one to answer now.</summary>
    public bool First { get; init; }
    /// <summary>Something is done by itself when it runs out: which one of its place it is.</summary>
    public int? Counts { get; init; }
    /// <summary>The pilot can end it meanwhile, where that is to be so.</summary>
    public bool Beside { get; init; } = true;
    /// <summary>The time the state gives for its end.</summary>
    public DateTimeOffset? End { get; init; }
}

/// <summary>What one state says of what asks the pilot and of what waits. All that the rules know of the fields that tell it is here.</summary>
internal static class Waits
{
    /// <summary>A word that says that the pilot is asked, and nothing waits.</summary>
    public const string Asks = "";

    // By the program's own words. One that stands in none of these lists is a wait nobody knows, never "fine".
    private const string Page = "booking, a page to open", Trouble = "booking, a page in trouble", Books = "booking, the pilot", Makes = "plan, the pilot", Files = "filing, the pilot", ClientFeed = "client, the feed";
    private const string BookingAsks = "yours bookingOpen alreadyBooked elsewhere noFlight severalFlights listUnread noAircraft severalAircraft noTimeZone dayUnclear differs missing notReady refused noButton "
        + "pageChanged noAnswer notRecorded notPressed otherAirline moved cantTell closed noRuntime noPlanYet";
    private const string MakingAsks = "differs missing noButton pageChanged noRuntime noAnswer closed notRecorded notFound changed inBrowser";
    private const string FilingAsks = "otherFiling checksDiffer noText textDiffers differs missing pageError noButton buttonOff pageChanged noAnswer noLongerFits moved notRecorded closed noRuntime cantTell";

    public static IReadOnlyDictionary<string, string> Booking { get; } = Known(BookingAsks, new()
    {
        ["opening"] = Page, ["finding"] = Page, ["formOpening"] = Page, ["aircraft"] = Trouble, ["setting"] = Trouble, ["checking"] = Trouble, ["pressed"] = "booking, after the press",
        ["booked"] = "booking, made and its plan to come", ["signedOut"] = Books, ["chooseAirline"] = Books, ["robotCheck"] = Books, ["noticesFirst"] = Books, ["limited"] = "booking, wayPoint's own limit",
    });
    public static IReadOnlyDictionary<string, string> Making { get; } = Known(MakingAsks, new()
    {
        ["working"] = "plan, a page to open", ["pressed"] = "plan, being made", ["reading"] = "plan, being read", ["yours"] = Makes, ["signedOut"] = Makes, ["robotCheck"] = Makes, ["limited"] = "plan, wayPoint's own limit",
    });
    public static IReadOnlyDictionary<string, string> Filing { get; } = Known(FilingAsks, new()
    {
        ["checking"] = "filing, the feed", ["unread"] = "filing, the feed", ["working"] = "filing, a page to open", ["pressed"] = "filing, the proof", ["signedOut"] = Files, ["robotCheck"] = Files,
        ["stillConnected"] = "filing, the flight before to go off", ["limited"] = "filing, wayPoint's own limit",
    });
    public static IReadOnlyDictionary<string, string> Client { get; } = Known("stopped alreadyConnected failed noAnswer noEvent noFeed notRecorded", new()
    {
        ["counting"] = "client, the countdown", ["sent"] = "client, the event", ["connected"] = ClientFeed, ["disconnected"] = ClientFeed, ["simNotReady"] = "client, the next try",
    });
    /// <summary>"pressed" is told by the ask.</summary>
    public static IReadOnlyDictionary<string, string> Tracker { get; } = Known("held done stopped", new() { ["waiting"] = "tracker, before a press", ["counting"] = "tracker, the countdown", ["pressed"] = "tracker, its recording" });

    /// <summary>By the step of a time away; "still" for one that neither asks nor waits.</summary>
    public static IReadOnlyDictionary<string, string[]> Away { get; } = new Dictionary<string, string[]>
    {
        ["away"] = ["still"], ["back"] = ["still"], ["leaving"] = ["client, the event"], ["connecting"] = ["client, the event"], ["checking"] = ["away, the checks"],
        ["lookingForPlan"] = ["away, the checks", "away, the network to let go"], ["filing"] = ["filing, the feed", "filing, a page to open", "filing, the proof"],
        ["filingFirst"] = ["filing, the feed", "filing, a page to open", "filing, the proof"], ["planNotFiled"] = [],
        ["askLeave"] = [], ["leaveByHand"] = [], ["taken"] = [], ["connectedAs"] = [], ["coordinate"] = [], ["observer"] = [], ["cantTellAtc"] = [], ["connectByHand"] = [],
        ["planUnread"] = [], ["planWaits"] = [], ["planChanged"] = [], ["planGone"] = [], ["planByHand"] = [], ["filingUnknown"] = [],
    };

    private static Dictionary<string, string> Known(string asks, Dictionary<string, string> waits)
    {
        foreach (var word in asks.Split(' ')) waits.Add(word, Asks);
        return waits;
    }

    /// <summary>The look before a flight. What the airline's list shows without a press of the pilot asks nothing.</summary>
    public static FoundView? Looks(Snapshot s) => s.Found is { Places.Count: > 0 } look ? look : null;

    /// <summary>All that asks the pilot for something.</summary>
    public static IReadOnlyList<Asked> Questions(Snapshot s)
    {
        List<Asked> all = [];
        // Before a flight: what the look found, once the pilot asked for one.
        // The flight that is not over is one question with its own ask: the press leads there.
        if (Looks(s) is { Rows: [var row, ..] } && !(row.Case == FoundCase.EndNotOver && s.Flight is { } ending && Open(ending).Any(a => a.Id == AskIds.Shown(AskId.TrackerComplete)))) all.Add(new("found", true, true, row.Links.Count > 0));
        if (s.Closing is { State: "asks" }) all.Add(new("closing", true, true, true));
        if (s.Flight is not { } flight) return all;
        // Going on with it and ending it are one beside the other.
        if (flight is { Status: FlightStatus.Interrupted, Interruption: null or { ResumeWaiting: false, HeldUntil: null } }) all.Add(new("interruption", true, true, true));
        foreach (var ask in Open(flight).Where(a => Of(s, flight, a) is null && a.LeftTo != LeftTo.WayPoint))
            all.Add(new($"ask {ask.Id}", ask.State == "current", !string.IsNullOrWhiteSpace(ask.Title), Skips.Contains(ask.Id), Begins(s, ask)));
        // The page asks for the sim itself, by these same fields.
        if (AsksForSim(s, flight)) all.Add(new("ask sim", false, true, true));
        if (flight.Away is { } away && Away.TryGetValue(Word(away.Step), out var waits) && waits.Length == 0) all.Add(new("away", false, true, true));
        if (flight.StaysOpen is not null) all.Add(new("stays open", false, true, true));
        return all;
    }

    /// <summary>The asks with "Not this time" beside them, on the page and in the core. A new one is on it once it has that.</summary>
    private static readonly HashSet<string> Skips =
    [
        .. new[] { AskId.StartRest, AskId.StartWeather, AskId.StartMsfs, AskId.StartClient, AskId.StartTracker, AskId.Jumpseat, AskId.MakePlan, AskId.SubmitFiling, AskId.LoadAtOrigin, AskId.Connect,
            AskId.TrackerRefresh, AskId.TrackerStart, AskId.TrackerComplete, AskId.Disconnect }.Select(AskIds.Shown),
    ];

    /// <summary>The asks a flight has open now. What was left open before it was over is asked no more.</summary>
    public static IEnumerable<AskView> Open(FlightView flight) => flight.Asks.Where(a => a is { State: "current" or "waiting", InRest: false }
        && (flight.Status == FlightStatus.Open || (flight is { OnStand: true } && AskIds.OnStand(a.Id))));

    private static bool AsksForSim(Snapshot s, FlightView flight) =>
        flight is { Status: FlightStatus.Open, Start: not null, Active: false } && s.Sim.State == SimState.Off && flight.Starting?.CoversSim != true;

    /// <summary>All that waits, for the world or for the pilot.</summary>
    public static IReadOnlyList<Waiting> All(Snapshot s)
    {
        List<Waiting> all = [];
        if (s.Closing is { } closing) all.AddRange(Of(closing));
        if (Looks(s) is { Since: not null } look)
            all.Add(look.Until is null ? new("found", "the pilot at the airline's page", false, Books) { Pilot = true, First = true } : new("found", "what is there already", true, "found, the look") { End = look.Until });
        if (s.Flight is not { } flight) return all;
        all.AddRange(Open(flight).Select(a => Of(s, flight, a)).OfType<Waiting>());
        if (flight.Status == FlightStatus.Open)
        {
            if (flight.PlanRead?.State == "checking") all.Add(new("plan", "the planner's answer", false, "plan, being read"));
            if (flight.Starting is { Live: true } starting) all.AddRange(Of(starting));
            // An aircraft was there, and nothing more is heard of it.
            if (s.Sim is { State: SimState.NoData, FlightLoaded: true }) all.Add(new("sim", "the sim", false, "the sim, hung"));
            if (flight.Away is { } away && !(Away.TryGetValue(Word(away.Step), out var waits) && waits is [] or ["still"])) all.Add(new("away", away.Step, false, waits ?? []));
            foreach (var (site, _) in s.Sessions?.Where(x => x.Value == "checking") ?? []) all.Add(new($"session {site}", site, false, "signed in or not"));
        }
        if (flight is { Status: FlightStatus.Interrupted, Interruption.HeldUntil: { } held }) all.Add(new("interruption", "a calmer moment of the pilot", true, "interrupted, the pilot busy")
            { End = held, Beside = s.Steps?.Any(x => x.Step == StepId.Recording && x.Outs.Contains(StepOut.EndFlight)) != false });
        if (flight is { Status: FlightStatus.Interrupted, Interruption.ResumeWaiting: true }) all.Add(new("interruption", "the same flight in the sim", false, "interrupted, the sim to come back"));
        if (s.Jumpseat?.At is JumpseatAt.Working or JumpseatAt.Reading) all.Add(new("jumpseat", "the airline's page", false, "jumpseat, the airline's page"));
        if (s.Jumpseat?.At is JumpseatAt.SignedOut or JumpseatAt.ChooseAirline or JumpseatAt.RobotCheck or JumpseatAt.NoticesFirst) all.Add(new("jumpseat", "the pilot at the airline's page", false, Books) { Pilot = true });
        return all;
    }

    /// <summary>What an open ask waits on; null for one that asks the pilot.</summary>
    private static Waiting? Of(Snapshot s, FlightView flight, AskView ask)
    {
        var (at, word) = ($"ask {ask.Id}", ask.Activity?.At);
        if (ask.Countdown is { } count) return new(at, "the countdown", true, "client, the countdown") { Counts = count.Round };
        if (ask is { Id: "connect", Anyway: false }) return new(at, "the callsign to be free", false, "client, the callsign to be free");
        if (ask.LeftTo == LeftTo.Pilot) return null;
        // What the client waits on stands in the line alone, as with the tracker.
        const string waits = "Waiting for ";
        if (word is null) return ask.Window is null or "stopped" ? null : new(at, ask.Id == "connect" && ask.Line.StartsWith(waits, StringComparison.Ordinal) && ask.Line.Skip(waits.Length).Take(1).Any(char.IsLetter) ? ask.Line : null, false);
        var known = Words(flight, ask);
        var limit = known?.GetValueOrDefault(word);
        // The word alone does not tell a try that comes again from the last one.
        if (ask.LeftTo is null && (limit == Asks || Step(s, ask)?.State == StepAt.NeedsYou)) return null;
        // With no end it is the pilot who goes on.
        if (word == "limited" && ask.Until is null) return null;
        if (limit == Asks) limit = known == Tracker ? Tracker["waiting"] : null;
        if (known == Tracker && word == "pressed") limit = ask.Id == AskIds.Shown(AskId.TrackerRefresh) ? "tracker, its flight" : ask.Id == AskIds.Shown(AskId.TrackerComplete) ? "tracker, the sent report" : limit;
        var counts = known == Tracker && word == "counting" && s.Tracker is { } t && t.FlightId == flight.Id ? s.Tracker : null;
        // What the tracker waits on stands in its line alone.
        var on = known == Tracker && word == "waiting" ? string.IsNullOrWhiteSpace(ask.Line) ? ask.Title is "" ? null : ask.Title : ask.Line : word;
        return new(at, on, counts is not null || ask.Until is not null || ask.Activity is { Since: not null, SlowAfter: > 0 }, limit is null ? [] : [limit])
        {
            Pilot = limit is Books or Makes or Files || word == "stillConnected", First = ask.State == "current", Counts = counts?.Round, End = ask.Until,
        };
    }

    // By the names the state gives them, and by its own times: the program's count has a list of its own.
    private static readonly Dictionary<string, StepId[]> Steps = new()
    {
        [AskIds.Shown(AskId.MakePlan)] = [StepId.Book, StepId.Plan], [AskIds.Shown(AskId.SubmitFiling)] = [StepId.File], [AskIds.Shown(AskId.Connect)] = [StepId.Connect], [AskIds.Shown(AskId.Disconnect)] = [StepId.Disconnect],
        [AskIds.Shown(AskId.TrackerRefresh)] = [StepId.TrackerRefresh], [AskIds.Shown(AskId.TrackerStart)] = [StepId.TrackerStart], [AskIds.Shown(AskId.TrackerComplete)] = [StepId.TrackerComplete, StepId.Report],
    };

    private static StepState? Step(Snapshot s, AskView ask) => Steps.TryGetValue(ask.Id, out var its)
        ? s.Steps?.FirstOrDefault(x => its.Contains(x.Step) && x.State is not (StepAt.Done or StepAt.DoneByHand or StepAt.Skipped)) : null;

    /// <summary>Its step stands as not begun for less than a minute, and the pilot's switch for it is on.</summary>
    private static bool Begins(Snapshot s, AskView ask) => Step(s, ask) is { State: StepAt.NeedsYou, Why: StepWhy.NotBegun } step && s.Now - step.Since < TimeSpan.FromSeconds(60)
        && ask is { Activity: null, Window: null, Stalled: false, Anyway: null } && s.Flight!.PlanRead?.State != "failed"
        && (step.Step is StepId.Book ? s.Setup.BookForMe : step.Step is StepId.Plan ? s.Setup.MakePlan : step.Step is StepId.File ? s.Setup.FileForMe
            : step.Step is StepId.Connect or StepId.Disconnect ? s.Setup.ConnectForMe : s.Setup.HandleTracker);

    private static IReadOnlyDictionary<string, string>? Words(FlightView flight, AskView ask) =>
        ask.Id == AskIds.Shown(AskId.MakePlan) ? Registries.Ways.Of(flight.Start?.Scenario ?? "").Airline is null ? Making : Booking
        : ask.Id == AskIds.Shown(AskId.SubmitFiling) ? Filing
        : ask.Id is "connect" or "disconnect" ? Client
        : new[] { AskId.TrackerRefresh, AskId.TrackerStart, AskId.TrackerComplete }.Any(id => ask.Id == AskIds.Shown(id)) ? Tracker : null;

    private static IEnumerable<Waiting> Of(ClosingView closing)
    {
        if (closing.State is "left" or "flightCantTell" && closing.Tools.All(t => t.State != "waiting")) yield break;
        if (closing.State == "asks") yield break;
        var until = closing.SecondsLeft is not null;
        if (closing.State == "countdown") yield return new("closing", "the countdown", until, "closing, the countdown") { Counts = closing.Round };
        // Whether the sim is gone can't be told: its seconds stand still.
        else if (closing.State == "held") yield return new("closing", null, false, "closing, held");
        else if (closing.Tools.Count == 0) yield return new("closing", null, until);
        foreach (var t in closing.Tools)
            if (t.State == "closing") yield return new($"closing {t.Id}", t.Id, until, "closing, a program to go");
            else if (t.State == "waiting") yield return new($"closing {t.Id}", string.IsNullOrWhiteSpace(t.Why) ? null : t.Why, until, "closing, held for a report");
    }

    private static IEnumerable<Waiting> Of(StartingView starting)
    {
        var named = false;
        if (starting is { Held: true, Skipped: false } && (named = true)) yield return new("starting", starting.HeldFor, false, "starting, held");
        if (starting is { Held: false, Sim: "waiting" } && (named = true)) yield return new("starting", "the sim", false, "starting, the sim");
        foreach (var t in starting.Tools.Where(t => t.State == "starting"))
        {
            named = true;
            yield return new($"starting {t.Id}", t.Id, false, t.Id == ProgramList.Sim ? "starting, MSFS to be seen" : "starting, another program to be seen");
        }
        if (!named && starting is { Skipped: false, Sim: null }) yield return new("starting", null, false);
    }

    private static string Word(string name) => name.Length == 0 ? "" : char.ToLowerInvariant(name[0]) + name[1..];
}
