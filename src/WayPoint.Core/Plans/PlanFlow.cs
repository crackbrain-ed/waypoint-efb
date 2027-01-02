using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Plans;

/// <summary>Asks are stored by name, so the order here is free to change.</summary>
public enum AskId
{
    StartRest,
    [JsonStringEnumMemberName(OldNames.StartWeather)] StartWeather,
    StartMsfs,
    [JsonStringEnumMemberName(OldNames.StartClient)] StartClient,
    [JsonStringEnumMemberName(OldNames.StartTracker)] StartTracker,
    Jumpseat, MakePlan, SubmitFiling,
    [JsonStringEnumMemberName(OldNames.TrackerRefresh)] TrackerRefresh,
    LoadAtOrigin,
    [JsonStringEnumMemberName(OldNames.TrackerStart)] TrackerStart,
    Connect,
    [JsonStringEnumMemberName(OldNames.TrackerComplete)] TrackerComplete,
    Disconnect,
}

/// <summary>The asks that live on a completed flight until Done.</summary>
public static class AskIds
{
    public static bool OnStand(AskId id) => id is AskId.TrackerComplete or AskId.Disconnect;

    public static bool OnStand(string id) => id is OldNames.TrackerComplete or "disconnect";

    /// <summary>The ask to start one program of a flight.</summary>
    public static bool Starts(AskId id) => id is AskId.StartWeather or AskId.StartMsfs or AskId.StartClient or AskId.StartTracker;

    /// <summary>Which of them is this program's, by what it is on a flight. Null for one that is none of it: it is asked for with the rest alone.</summary>
    public static AskId? Start(KnownProgram? program) => program switch
    {
        { Id: ProgramList.Sim } => AskId.StartMsfs,
        { IsClient: true } => AskId.StartClient,
        { Tracks: true } => AskId.StartTracker,
        { GivesWeather: true } => AskId.StartWeather,
        _ => null,
    };

    /// <summary>The ask a step in the tracker's window answers; null for every other ask and every step on the way.</summary>
    public static TrackerStep? TrackerAsk(AskId id) => id switch
    {
        AskId.TrackerRefresh => TrackerStep.Refresh, AskId.TrackerStart => TrackerStep.Start, AskId.TrackerComplete => TrackerStep.Complete, _ => null,
    };

    /// <summary>The ask of one of those three steps.</summary>
    public static AskId Of(TrackerStep step) => Enum.GetValues<AskId>().First(id => TrackerAsk(id) == step);

    public static bool Tracker(AskId id) => TrackerAsk(id) is not null;

    /// <summary>
    /// The tool an ask is at, for its tile. An airline's flight is booked, planned and filed at the airline. A role the flight has not is
    /// the pilot's.
    /// </summary>
    /// <param name="filing">What a network's filing page goes by.</param>
    public static string? At(AskId id, Plugins.Contracts.FlightPlugins on, Plugins.Contracts.FlightPlugins pilots, Func<string?, string?> filing) => id switch
    {
        AskId.StartRest => Plugins.CataloguePage.Starting,
        AskId.StartMsfs or AskId.LoadAtOrigin => ProgramList.Sim,
        AskId.StartWeather => on.Weather ?? pilots.Weather,
        AskId.StartClient or AskId.Connect or AskId.Disconnect => on.Client ?? pilots.Client,
        AskId.StartTracker or AskId.TrackerRefresh or AskId.TrackerStart or AskId.TrackerComplete => on.Tracker ?? pilots.Tracker,
        AskId.Jumpseat => on.Airline ?? pilots.Airline,
        AskId.MakePlan => on.Airline ?? on.Planner ?? pilots.Planner,
        AskId.SubmitFiling => on.Airline ?? filing(on.Network ?? pilots.Network),
        _ => null,
    };

    /// <summary>The name an ask has on the page.</summary>
    public static string Shown(AskId id) => OldNames.Of(id);

    /// <summary>An ask wayPoint no longer raises. Its row in an older file is kept as it is.</summary>
    public const string Retired = "importPlan";
}

/// <summary>The airports and plan a "use the plan's airport" press was made on.</summary>
public sealed record ShownPlan(string? RequestId, string? From, string? To);

public sealed record PlanEvent(DateTimeOffset At, EventKind Kind, string Detail);

/// <summary>What an input changed that has to be written down.</summary>
public sealed record PlanEffects(IReadOnlyList<PlanEvent> Events)
{
    public static PlanEffects None { get; } = new([]);
}

/// <summary>The plan and the asks of one flight. Pure: no IO, no clock.</summary>
public sealed partial class PlanFlow
{
    internal const double AtOriginNm = 5;
    /// <summary>Spec 5.2; placeholder values.</summary>
    private static readonly TimeSpan ParkedBeforeDisconnect = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BriefingAfterConnect = TimeSpan.FromSeconds(60);

    private sealed class Ask
    {
        public bool Done;
        public string Close = "seen";
        public string Kind = "seen";
        public DateTimeOffset RaisedAt;
        public DateTimeOffset? ClosedAt;
        public string? Fact;
        /// <summary>Done was pressed while the tracker's log showed no tracking: only the next one closes it.</summary>
        public bool Doubted;
        public bool Open => !Done;
    }

    private readonly List<PlanEvent> _recorded = [];
    private readonly Dictionary<AskId, Ask> _asks = [];
    private readonly string _staticId;
    private readonly PluginPlans _planner;
    private readonly FlightPick? _pick;
    private readonly bool _airline;
    private readonly WayPoint.Core.Booking.FlightAirline _site;
    /// <summary>The flight's plan is found by its values: the planner keeps no tag, or the airline's plans carry none.</summary>
    private readonly bool _byValues;
    /// <summary>What the tag of this flight's plan begins with, where only one the airline made counts.</summary>
    private readonly string? _planTag;
    /// <summary>An airline flight, and nothing says how its plan is known: only the pilot can.</summary>
    private readonly bool _unsure;
    private string? _lastArrival;
    private readonly IReadOnlySet<string> _flown;
    private readonly IReadOnlyList<CancelledFlight> _cancelled;
    /// <summary>The request id of the picked plan, when it is an older one the pilot chose with "Use this plan".</summary>
    private string? _accepted;
    /// <summary>The older plan chosen while the flight waited for one, else the plan chosen on Fly.</summary>
    private string? Accepted => _accepted ?? (_airline ? null : _pick?.PlanId);
    /// <summary>Not stored: a restored flow counts as opened.</summary>
    private bool _pageOpened;
    private bool _readable;
    /// <summary>Signs of the tracker that came before their ask was raised.</summary>
    private bool _tracking, _sending, _onStand;
    private StartInfo _start;
    private readonly FlightPlugins? _keeps;
    private PlanSummary? _picked;
    private PlanSummary? _latest;
    /// <summary>The last answer of this run, with its text: "Use this plan" takes it without asking the planner again.</summary>
    private PlanAnswer.Got? _got;
    /// <summary>A press was answered, and the plan is still not there.</summary>
    private bool _asked;
    /// <summary>What the last answer of a planner without tags held for this flight; null with one that keeps them.</summary>
    private MatchedPlan? _matched;
    private string _read = "idle";
    private string? _message;
    private DateTimeOffset? _readAt;
    /// <summary>The last read of this run gave a plan. A plan taken up from the file is no reading.</summary>
    private bool _readWorked;
    /// <summary>The planner answered since the flight was booked.</summary>
    private bool _readSinceBooked;
    /// <summary>The program of this flow that loads by a plan of its own; null when it has none.</summary>
    private readonly Filled<ILoadingStatus>? _loader;
    private Answer<LoadingStatus>? _loaderSaid;
    private SimSample? _sample;
    private bool _flightLoaded;
    /// <summary>The ground handling of this flow; null when it has none.</summary>
    private readonly Filled<IGroundHandling>? _ground;
    /// <summary>What it said at the last sample; null when it did not, or is not in use now.</summary>
    private HandlingStatus? _handled;
    /// <summary>How often in a row it was asked and gave no answer. That many times nothing is made of it; then nothing is waited for.</summary>
    private int _unanswered;
    private const int WaitsFor = 2;
    private readonly ServiceWatch _services = new();
    private bool _boardingDone, _refuelDone;
    /// <summary>The refuel was called, ran or was done since the sim's flight was loaded.</summary>
    private bool _refuelCalled;
    /// <summary>The sim's fuel when the refuel was first seen called or running, and now.</summary>
    private double? _fuelAtRefuel, _fuelNow;
    /// <summary>A cargo percent was read while this boarding ran: the program gives one.</summary>
    private bool _cargoSeen;
    /// <summary>The last count above 0 of this boarding, null while none was read. The program's own goes back to 0 at pushback.</summary>
    private int? _boarded;
    private bool _boardingRuns;
    /// <summary>Loading ended (boarding done and the aircraft moved on); the fuel as it was at that moment.</summary>
    private bool _loadingEnded, _brakeSeenSet;
    private double? _fuelFrozen;

    private readonly bool _online;
    /// <summary>The newest filing seen, and the network as the last fresh feed had it.</summary>
    private Network.Filing? _filed;
    private bool _connected;
    private string? _callsign;
    /// <summary>When the connect ask fell due: it is raised then, or never.</summary>
    private DateTimeOffset? _connectDue;

    private readonly Filled<ICharts>? _charts;
    /// <summary>The link of the plan picked, made once: the view is made with every look at the flight.</summary>
    private (PlanSummary Plan, string? Link)? _chartsLink;

    private string? ChartsOf(PlanSummary plan)
    {
        // Switched off, there is no link anywhere, also not the one made before.
        if (_charts is { Plugin.Off: not null }) return null;
        if (_chartsLink is { } made && ReferenceEquals(made.Plan, plan)) return made.Link;
        var link = ChartsLink.Of(plan, _charts, out var settled);
        if (settled) _chartsLink = (plan, link);
        return link;
    }

    public PlanFlow(string flightId, StartInfo start, IReadOnlyList<string> tools, FlightPick? pick = null,
        string? lastArrival = null, IReadOnlySet<string>? flown = null, IReadOnlyList<CancelledFlight>? cancelled = null, PluginRegistry? plugins = null)
    {
        var on = plugins?.Scenarios.Of(start) ?? start.Plugins ?? FlightPlugins.None;
        // The flight's plan is judged by what kind of flight it is. What the flight itself keeps of that is not changed by it.
        _keeps = start.Plugins;
        start = start with { Plugins = on };
        string? InFlow(string? program) => program is not null && tools.Contains(program) ? program : null;
        _ground = plugins?.Filler<IGroundHandling>(InFlow(on.Handling));
        _loader = plugins?.Filler<ILoadingStatus>(InFlow(on.Loading));
        _planner = PluginPlans.Of(plugins, on.Planner);
        _charts = plugins?.Filler<ICharts>(on.Charts);
        WithTracker = InFlow(on.Tracker) is not null;
        // It keeps its name while it does not work.
        _tracker = InFlow(on.Tracker) is { } tracker ? plugins?.Find(tracker) : null;
        var network = NetworkClient.FlightNetwork.Of(plugins, on);
        (_names, _filesOn) = (network.Names, network.Filing);
        _cancelled = cancelled ?? [];
        (FlightId, _start, _pick) = (flightId, start, pick);
        _staticId = PlanTag.Of(flightId);
        _online = on.Online;
        _airline = on.Booked;
        _site = _airline ? WayPoint.Core.Booking.FlightAirline.Of(plugins, on.Airline) : WayPoint.Core.Booking.FlightAirline.None;
        _byValues = !_planner.Tags || _site.PlanByValues;
        _planTag = _byValues ? null : _site.PlanTag;
        _unsure = _airline && !_byValues && !_site.SaysOfPlans;
        _flown = flown ?? new HashSet<string>();
        ArrivedAt(lastArrival);
        _asks[AskId.MakePlan] = new() { RaisedAt = start.At };
        _asks[AskId.LoadAtOrigin] = new() { RaisedAt = start.At };
    }

    /// <summary>Where the flight before ended, once that is known.</summary>
    public void ArrivedAt(string? airport)
    {
        _lastArrival = airport;
        if (_airline && airport is not null && _start.From != "" && airport != _start.From) _asks.TryAdd(AskId.Jumpseat, new() { RaisedAt = _start.At, Kind = "done" });
    }

    /// <summary>Whether a program of the flow is in use now: its tick may go during the flight, and then nothing is asked of it.</summary>
    public Func<string, bool> InUse { get; init; } = _ => true;

    private bool WithTracker { get; }

    public string FlightId { get; }
    /// <summary>As it is saved with the flight: with its plugins only where the flight keeps them itself.</summary>
    public StartInfo Start => _start with { Plugins = _keeps };
    public PlanRecord? Record { get; private set; }
    public PlanSummary? Picked => _picked;
    public string StaticId => _staticId;

    /// <summary>The id a read asks the planner for, once a plan may have been made with it; null to ask for the latest, which
    /// is also how a plan chosen on Fly is found.</summary>
    public string? ReadId => _pageOpened && !_airline && _planner.Tags ? _staticId : null;

    /// <summary>Every plan this flight picked, the last one and those it replaced.</summary>
    public IReadOnlyList<string> PickedIds => _recorded.Where(e => e.Kind == EventKind.PlanPicked)
        .Select(e => RequestIdOf(e.Detail)).Append(Record?.RequestId).OfType<string>().Distinct().ToList();

    private static string? RequestIdOf(string detail)
    {
        try
        {
            using var doc = JsonDocument.Parse(detail);
            return doc.RootElement.TryGetProperty("requestId", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The planner's page was opened for this flight.</summary>
    public void PageOpened() => _pageOpened = true;

    /// <summary>The booking ask without a window of wayPoint's: the pilot books in their own browser.</summary>
    private bool BooksInBrowser => _airline && !BooksInWindow;

    /// <summary>The verdict on a plan. One that is the flight's already was judged in its time, or chosen.</summary>
    /// <param name="accepted">The plan the pilot chooses now.</param>
    private Verdict Judged(PlanSummary plan, string? accepted = null) => FoundBooking is { } booking
        // Its plan was judged when it was taken, and no other booking can become this flight's.
        ? plan.RequestId == _picked?.RequestId ? new Verdict.Tonights() : TonightsPlan.Judge(plan, booking, accepted ?? Accepted, _planTag, _flown)
        : TonightsPlan.Judge(plan, _start, _staticId, _cancelled, accepted ?? Accepted, _planTag,
        unsure: _unsure && plan.RequestId != _picked?.RequestId);

    /// <summary>
    /// The latest plan there was made before Dispatch, or nobody can tell whether it is the booking's. It never counts by itself; the
    /// pilot may take it by name.
    /// </summary>
    private PlanSummary? Offered => _picked is null && _got is { Plan: var plan } && (FoundBooking is not null || _unsure || plan.MadeAt <= _start.At)
        && MayTake(plan) ? plan : null;

    /// <summary>The pilot's own word is enough for it.</summary>
    private bool MayTake(PlanSummary plan) => FoundBooking is { } booking
        ? BookingProof.Of(plan, booking, _planTag, _flown) is PlanOfBooking.Linked or PlanOfBooking.Numbered or PlanOfBooking.NotProven
        : TonightsPlan.Acceptable(plan, _start, _flown, _planTag);

    public bool MakePlanSkipped => _asks[AskId.MakePlan] is { Done: true, Close: "skipped" };
    /// <summary>The pilot left the plan out, or said that it is made while its planner was off: wayPoint reads none for this flight.</summary>
    private bool NoPlanComes => _asks[AskId.MakePlan] is { Done: true, Close: "skipped" or "done" };
    private bool Newer => _picked is not null && _latest is not null && _latest.RequestId != _picked.RequestId;

    public ReadContext ReadContext => new(HasPlan: true, NoPlanComes);

    public Filled<ILoadingStatus>? Loader => _loader is { } loader && InUse(loader.Plugin.Id) ? loader : null;
    public bool LoaderUnread => _loaderSaid is null;

    /// <summary>What it said last; null while it is silent or not in use.</summary>
    private LoadingStatus? Loads => Loader is not null && _loaderSaid is { } said && said.Is(out var status) ? status : null;

    public void Checking() => (_read, _message) = ("checking", null);

    /// <summary>A read nobody waits for any more.</summary>
    public void Idle()
    {
        if (_read == "checking") _read = "idle";
    }

    /// <summary>The read under way was given up, as the aircraft changed. It is not made again by itself.</summary>
    public void Lost()
    {
        if (_read == "checking") (_read, _message, _asked) = ("failed", "The reading was cut off when your aircraft changed.", true);
    }

    /// <summary>"Use this plan" on the older plan the last press found. The planner is not asked again.</summary>
    public (CommandResult Result, PlanEffects Effects) UseOffered(string? shown, DateTimeOffset now)
    {
        if (Offered is not { } plan || plan.RequestId != shown || NoPlanComes) return (CommandResult.QuestionChanged, PlanEffects.None);
        return (CommandResult.Ok, Read(_got!, now, chosen: true));
    }

    /// <summary>The sim closed or the flight was replaced: nothing read from the old one says anything about the next.</summary>
    public void SimGone()
    {
        (_sample, _flightLoaded) = (null, false);
        _tracking = false;
        (_handled, _unanswered) = (null, 0);
        _services.Forget();
        (_boardingDone, _refuelDone, _refuelCalled) = (false, false, false);
        (_fuelAtRefuel, _fuelNow, _cargoSeen, _boarded, _boardingRuns) = (null, null, false, null, false);
        (_loadingEnded, _fuelFrozen, _brakeSeenSet) = (false, null, false);
    }

    /// <param name="chosen">The pilot took this older plan by name.</param>
    public PlanEffects Read(PlanAnswer read, DateTimeOffset now, bool chosen = false)
    {
        List<PlanEvent> events = [];
        _readAt = now;
        _asked = true;
        if (NoPlanComes)
        {
            _read = "idle";
            return PlanEffects.None;
        }
        _readWorked = _readSinceBooked = read is PlanAnswer.Got;
        if (read is not PlanAnswer.Got got)
        {
            (_read, _message) = ("failed", read.Problem(_planner.Planner));
            return PlanEffects.None;
        }
        if (_byValues)
        {
            _matched = PlanMatch.Of(got, _start, _pick, chosen ? got.Plan.RequestId : Accepted,
                p => !_flown.Contains(p.RequestId) && (FoundBooking is not null || !TonightsPlan.OfCancelled(p, _airline, _cancelled)));
            // None is taken for the flight's, not even as one that differs.
            if (_matched.Plan is not { } matched)
            {
                (_read, _message, _latest, _got) = ("idle", null, got.Plan, null);
                return PlanEffects.None;
            }
            got = matched;
        }
        (_read, _message, _latest, _got) = ("idle", null, got.Plan, got);
        var take = chosen && _picked is null && MayTake(got.Plan);
        var verdict = Judged(got.Plan, take ? got.Plan.RequestId : null);
        // A plan with other airports is not tonight's yet: the corrected one takes its place.
        var corrected = _picked is not null && verdict is Verdict.Tonights
            && Judged(_picked) is Verdict.Differs;
        // A plan taken by hand may be an earlier one: the plan the airline makes after Start is tonight's.
        var replaces = _airline && _picked is not null && _picked.RequestId == _accepted && got.Plan.RequestId != _picked.RequestId
            && got.Plan.MadeAt > _start.At && verdict is Verdict.Tonights;
        corrected |= replaces;
        if (corrected || (_picked is null && (verdict is Verdict.Tonights || verdict is Verdict.Differs)))
        {
            var older = take && (FoundBooking is not null || _unsure || got.Plan.MadeAt <= _start.At);
            _accepted = older ? got.Plan.RequestId : null;
            var reload = corrected && _picked!.Origin.Icao != got.Plan.Origin.Icao;
            if (corrected) Reopen(reload);
            // The booking is told again, with the new plan's time: Advance closes it at once.
            if (replaces && _asks[AskId.MakePlan] is { } booking) (booking.Done, booking.ClosedAt, booking.Fact) = (false, null, null);
            _picked = got.Plan;
            if (_airline && _start.From == "") _start = _start with { From = got.Plan.Origin.Icao, To = got.Plan.Destination.Icao };
            Record = new(got.Plan.RequestId, _airline ? null : got.Plan.StaticId, got.Plan.MadeAt, now, got.Raw);
            Add(events, now, EventKind.PlanPicked,
                new { requestId = got.Plan.RequestId, madeAt = got.Plan.MadeAt, at = now, corrected, reload, chosen = older });
        }
        Advance(now, events);
        return new(events);
    }

    public PlanEffects Sample(SimSample? sample, bool flightLoaded, DateTimeOffset now)
    {
        (_sample, _flightLoaded) = (sample, flightLoaded);
        if (sample is not null)
        {
            var said = _ground is { } ground && InUse(ground.Plugin.Id) ? ground.Ask(g => g.Read(new OwnValues(ground.Plugin.Id, sample))) : null;
            _handled = said is not null && said.Is(out var status) ? status : null;
            _unanswered = said is { Known: false } ? _unanswered + 1 : 0;
            // Done is latched: the program goes back to its start at pushback.
            _boardingDone |= _handled?.Boarding == HandlingState.Done;
            _refuelDone |= _handled?.Refuel == HandlingState.Done;
            _refuelCalled |= _handled?.Refuel is HandlingState.Called or HandlingState.Running or HandlingState.Done;
            // Fuel says what was loaded only measured against the fuel when the refuel began (or was first seen going).
            _fuelNow = sample.FuelKg;
            // A refuel called off and called again begins again: the old start point says nothing about it. No answer calls nothing off.
            var begun = _handled?.Refuel is HandlingState.Called or HandlingState.Running;
            if (!_refuelDone && !begun && _unanswered == 0) _fuelAtRefuel = null;
            if (!_refuelDone && begun) _fuelAtRefuel ??= sample.FuelKg;
            // Loading ends once boarding is done and the aircraft moves on: off the ground, an engine running or the
            // brake released after it was seen set. The fuel is then held as it was, never followed into the flight.
            _brakeSeenSet |= sample.ParkingBrakeSet == true;
            if (!_loadingEnded && _boardingDone
                && (sample.OnGround == false || sample.EnginesRunning.Any(e => e == true) || (_brakeSeenSet && sample.ParkingBrakeSet != true)))
                (_loadingEnded, _fuelFrozen) = (true, FuelNow(_refuelDone ? "done" : _handled?.Refuel == HandlingState.Running ? "running" : ""));
            _cargoSeen |= _handled?.CargoPercent is not null;
            HoldBoarded();
        }
        List<PlanEvent> events = [];
        Advance(now, events);
        return new(events);
    }

    /// <summary>Each boarding counts anew, and its first counts can still be an earlier one's: so the last holds while it runs, and once done no lower one.</summary>
    private void HoldBoarded()
    {
        if (_handled?.Boarding is not { } state) return;
        var count = _handled.Boarded is > 0 and var read ? read : (int?)null;
        if (state == HandlingState.Running) _boarded = count ?? (_boardingRuns ? _boarded : null);
        else if (state == HandlingState.Done) _boarded = count > (_boarded ?? 0) ? count : _boarded;
        else if (!_boardingDone) _boarded = null;
        _boardingRuns = state == HandlingState.Running;
    }

    /// <summary>Whether the ground handling said at the last sample that it pushes; null when it didn't tell.</summary>
    public bool? Pushing => _handled?.Pushback is { } said ? said == HandlingState.Running : null;

    /// <summary>The flight's service times with what the ground handling said at the last sample. The same list when nothing changed.</summary>
    public IReadOnlyList<ServiceRow> Served(IReadOnlyList<ServiceRow> rows, DateTimeOffset at, DateTimeOffset? asOf) => _services.Look(rows, _handled, at, asOf);

    /// <summary>The service times with what the loading program said last.</summary>
    public IReadOnlyList<ServiceRow> Loaded(IReadOnlyList<ServiceRow> rows, DateTimeOffset at, DateTimeOffset? asOf) => _services.Look(rows, Loads, at, asOf);

    /// <summary>What of the loading is done, from the flight's service times and the last sample. Null when it can't be told.</summary>
    public StandReady? Ready(IReadOnlyList<ServiceRow> rows, DateTimeOffset at) => StandWatch.Ready(rows, _handled, _refuelCalled, at);

    /// <summary>What the loading program said goes with its tick. With the tick back it is asked anew.</summary>
    public void TicksTaken(IEnumerable<string> tools)
    {
        if (_loader is { } loader && tools.Contains(loader.Plugin.Id)) _loaderSaid = null;
    }

    public PlanEffects LoaderSaid(Answer<LoadingStatus> said, DateTimeOffset now)
    {
        // One that came in after its tick was taken away says nothing.
        _loaderSaid = Loader is null ? null : said;
        List<PlanEvent> events = [];
        Advance(now, events);
        return new(events);
    }

    public (CommandResult Result, PlanEffects Effects) Skip(AskId id, DateTimeOffset now)
    {
        if (!_asks.TryGetValue(id, out var ask)) return (CommandResult.NoAsk, PlanEffects.None);
        if (ask.Done) return (CommandResult.AskClosed, PlanEffects.None);
        List<PlanEvent> events = [];
        Close(events, id, "skipped", null, now);
        Advance(now, events);
        return (CommandResult.Ok, new(events));
    }

    public (CommandResult Result, PlanEffects Effects) Done(AskId id, DateTimeOffset now)
    {
        if (!_asks.TryGetValue(id, out var ask)) return (CommandResult.NoAsk, PlanEffects.None);
        if (ask.Done || !(ask.Kind == "done" || AskIds.Tracker(id) || Unseen(id) || (id == AskId.MakePlan && PlannerOff))) return (CommandResult.AskClosed, PlanEffects.None);
        // Tracking begun before wayPoint watched the log is not seen, so a second Done still closes it.
        if (id == AskId.TrackerStart && _readable && !_tracking && !ask.Doubted)
        {
            ask.Doubted = true;
            return (CommandResult.Ok, PlanEffects.None);
        }
        List<PlanEvent> events = [];
        Close(events, id, "done", null, now);
        Advance(now, events);
        return (CommandResult.Ok, new(events));
    }

    /// <summary>
    /// What the tracker's log said since the last look. <paramref name="moved"/> is whether tonight's flight has moved: before that,
    /// lines from the flight before may still be arriving.
    /// </summary>
    public PlanEffects Tracker(TrackerRead read, bool moved, DateTimeOffset now)
    {
        if (!WithTracker) return PlanEffects.None;
        _readable = read.Readable;
        if (!read.Readable) _nothingHeld = null;
        foreach (var sign in read.Signs)
        {
            Count(sign, moved);
            switch (sign)
            {
                case TrackerSign.TrackingStarted or TrackerSign.OnGround:
                case TrackerSign.Flying when moved:
                    _tracking = true;
                    // Tracking again before the stand: a report seen earlier was the flight before's. On stand it stays,
                    // so a report and the next flight's line in one read still close the ask.
                    if (!_onStand) _sending = false;
                    break;
                case TrackerSign.ReportSending when moved:
                    _sending = true;
                    break;
                case TrackerSign.Completed or TrackerSign.ReportSending:
                    // Lines of the flight before, or the log's own end of a flight: no longer tracking.
                    _tracking = false;
                    break;
            }
        }
        _nothingHeld = read.NothingHeld ?? _nothingHeld;
        List<PlanEvent> events = [];
        Advance(now, events);
        return new(events);
    }

    /// <summary>Tonight's flight has reached its stand: the report is the one thing left to do in the tracker.</summary>
    public PlanEffects OnStand(DateTimeOffset now)
    {
        if (!WithTracker) return PlanEffects.None;
        _onStand = true;
        List<PlanEvent> events = [];
        Advance(now, events);
        return new(events);
    }

    /// <summary>
    /// A fresh answer from the network. <paramref name="connected"/> is null when the feed did not answer, which
    /// closes nothing.
    /// </summary>
    public PlanEffects Network(Network.Filing? filed, bool? connected, string? callsign, DateTimeOffset now)
    {
        _filed = filed ?? _filed;
        if (connected is { } there) (_connected, _callsign) = (there, there ? callsign : null);
        List<PlanEvent> events = [];
        // While wayPoint's own disconnect counts or waits, the plugin's word decides.
        if (connected == false && IsOpen(AskId.Disconnect) && Client?.HoldsDisconnect != true) Close(events, AskId.Disconnect, "seen", _names.OffFact, now);
        Advance(now, events);
        return new(events);
    }

    /// <summary>The pilot's id on the network changed: what the old one gave is forgotten, and asks it closed are open again when asked to.</summary>
    public PlanEffects ForgetNetwork(bool reopen, DateTimeOffset now)
    {
        List<PlanEvent> events = [];
        Forget(reopen);
        // Closures recorded before this are not replayed over what was forgotten.
        Add(events, now, EventKind.NetworkForgotten, new { reopen, at = now });
        return new(events);
    }

    private void Forget(bool reopen)
    {
        (_filed, _connected, _callsign) = (null, false, null);
        if (!reopen) return;
        _connectDue = null;
        if (_asks.TryGetValue(AskId.Connect, out var connect) && (!connect.Done || connect.Close == "seen")) _asks.Remove(AskId.Connect);
        _asks.Remove(AskId.Disconnect);
        if (_asks.TryGetValue(AskId.SubmitFiling, out var filing) && filing is { Done: true, Close: "seen" })
            (filing.Done, filing.Close, filing.ClosedAt, filing.Fact) = (false, "seen", null, null);
    }

    /// <summary>
    /// Ask 8: parked long enough and still on the network. It is judged apart from the Prepare asks, so it needs no
    /// plan.
    /// </summary>
    public PlanEffects Parked(DateTimeOffset? since, bool stillThere, DateTimeOffset now)
    {
        if (_online && stillThere && since is { } from && now - from >= ParkedBeforeDisconnect && !_asks.ContainsKey(AskId.Disconnect))
            _asks[AskId.Disconnect] = new() { RaisedAt = now };
        return PlanEffects.None;
    }

    /// <summary>Null when the ask was never raised, "open", or how it closed.</summary>
    public string? StateOf(AskId id) => _asks.TryGetValue(id, out var ask) ? ask.Done ? ask.Close : "open" : null;

    private bool IsOpen(AskId id) => _asks.TryGetValue(id, out var ask) && ask.Open;

    /// <summary>From when loading is done until a minute after the connect ask closed, or until the flight moves.</summary>
    public bool Briefing(bool moved, DateTimeOffset now)
    {
        if (!_online || moved || StateOf(AskId.SubmitFiling) != "seen" || _connectDue is not { } due) return false;
        if (IsOpen(AskId.Connect)) return true;
        // The ask can close before loading is done, when wayPoint connected early.
        var closed = _asks.TryGetValue(AskId.Connect, out var ask) ? ask.ClosedAt : null;
        return now - (closed > due ? closed.Value : due) < BriefingAfterConnect;
    }

    /// <summary>
    /// Loading is done as far as it can be followed: the aircraft is at the origin, or the load ask closed. When
    /// the loading program holds tonight's plan, the ground handling also has nothing left; with the plan not seen there is nothing to wait for.
    /// </summary>
    private bool Loaded()
    {
        if (!(StateOf(AskId.LoadAtOrigin) is not (null or "open") || (Standing && FromOriginNm <= AtOriginNm))) return false;
        var holds = _ground is not null && Loads?.PlanId is { } held && held == _picked?.RequestId;
        return !holds || _unanswered is not (> 0 and <= WaitsFor) && Loading() is { } loading
            && new[] { loading.Boarding.State, loading.Refuel.State }.All(x => x is not ("notYet" or "called" or "running"));
    }

    private void AdvanceNetwork(DateTimeOffset now, List<PlanEvent> events)
    {
        if (!_online || StateOf(AskId.MakePlan) != "seen") return;
        if (!_asks.ContainsKey(AskId.SubmitFiling)) _asks[AskId.SubmitFiling] = new() { RaisedAt = now };
        if (IsOpen(AskId.SubmitFiling) && _filed is { } filed && filed.CountsFor(_picked!, FiledSince is { } since && since < _picked!.MadeAt ? since : _picked!.MadeAt)
            && filed.CanBeOf(_picked, FilingPressed) && !(filed.FiledAt <= FilingGoneAt))
            Close(events, AskId.SubmitFiling, "seen",
                $"Filed on {_names.Network}{(filed.Callsign is { } c ? $" as {c}" : "")}, {filed.FiledAt!.Value.UtcDateTime:HH:mm}Z", now);
        if (!IsOpen(AskId.SubmitFiling) && _connectDue is null && Loaded())
        {
            _connectDue = now;
            if (!_connected && !_asks.ContainsKey(AskId.Connect)) _asks[AskId.Connect] = new() { RaisedAt = now };
        }
        if (IsOpen(AskId.Connect) && _connected)
            Close(events, AskId.Connect, "seen", $"Connected as {_callsign}", now);
    }

    /// <summary>The one fix wayPoint makes: the typed airports become the plan's.</summary>
    public (CommandResult Result, PlanEffects Effects) UseAirports(ShownPlan shown, DateTimeOffset now)
    {
        if (_picked is null || shown.RequestId != _picked.RequestId || shown.From != _start.From || shown.To != _start.To)
            return (CommandResult.QuestionChanged, PlanEffects.None);
        var (from, to) = (_picked.Origin.Icao, _picked.Destination.Icao);
        if (from == _start.From && to == _start.To) return (CommandResult.Ok, PlanEffects.None);
        List<PlanEvent> events = [];
        Add(events, now, EventKind.AirportsChanged, new { from = _start.From, to = _start.To, planFrom = from, planTo = to, at = now });
        _start = _start with { From = from, To = to };
        Advance(now, events);
        return (CommandResult.Ok, new(events));
    }

    /// <summary>Takes up what the file kept, after a restart.</summary>
    /// <param name="kept">What the record holds; null when it is no plan.</param>
    /// <param name="connectUnraised">The file shows the connect ask was never raised: the pilot was on the network, or the filing had closed and the ask had not come up. It stays unraised.</param>
    public void Restore(PlanRecord? record, PlanSummary? kept, IReadOnlyList<EventRow> events, bool connectUnraised = false)
    {
        // Whether the page was opened before the restart is not stored, so the plan is asked for by id.
        _pageOpened = true;
        if (record is not null && kept is not null) (Record, _picked, _latest) = (record, kept, kept);
        foreach (var row in events)
        {
            if (row.Kind is not (EventKind.AskSeen or EventKind.AskDone or EventKind.AskSkipped or EventKind.PlanPicked or EventKind.AirportsChanged or EventKind.NetworkForgotten or EventKind.PlanPressed or EventKind.BookingStep or EventKind.TrackerPressed))
                continue;
            var at = row.At;
            AskId? id = null;
            string? fact = null;
            bool corrected = false, reload = false, forgetReopen = false, chosen = false;
            string? requestId = null;
            try
            {
                using var doc = JsonDocument.Parse(row.Detail ?? "{}");
                var root = doc.RootElement;
                if (root.TryGetProperty("at", out var time) && time.TryGetDateTimeOffset(out var t)) at = t;
                if (root.TryGetProperty("ask", out var ask)) id = OldNames.Read<AskId>(ask.GetString());
                if (root.TryGetProperty("fact", out var f)) fact = f.GetString();
                corrected = root.TryGetProperty("corrected", out var c) && c.ValueKind == JsonValueKind.True;
                reload = root.TryGetProperty("reload", out var r) && r.ValueKind == JsonValueKind.True;
                forgetReopen = root.TryGetProperty("reopen", out var o) && o.ValueKind == JsonValueKind.True;
                chosen = root.TryGetProperty("chosen", out var ch) && ch.ValueKind == JsonValueKind.True;
                if (root.TryGetProperty("requestId", out var rid) && rid.ValueKind == JsonValueKind.String) requestId = rid.GetString();
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException) { }
            _recorded.Add(new(at, row.Kind, row.Detail ?? "{}"));
            Pressed |= row.Kind == EventKind.PlanPressed;
            if (row.Kind == EventKind.TrackerPressed) RestorePress(row.Detail, at);
            if (corrected) Reopen(reload);
            if (row.Kind == EventKind.PlanPicked) _accepted = chosen ? requestId : null;
            if (row.Kind == EventKind.NetworkForgotten)
            {
                Forget(forgetReopen);
                continue;
            }
            if (id is not { } askId) continue;
            if (!_asks.TryGetValue(askId, out var held)) _asks[askId] = held = new() { RaisedAt = at };
            (held.Done, held.ClosedAt, held.Fact) = (true, at, fact);
            StartLeftOut |= askId == AskId.TrackerStart && row.Kind == EventKind.AskSkipped;
            held.Close = row.Kind == EventKind.AskSkipped ? "skipped" : row.Kind == EventKind.AskDone ? "done" : "seen";
        }
        if (NoPlanComes) WithoutPlan();
        if (_asks.TryGetValue(AskId.Connect, out var connect)) _connectDue = connect.RaisedAt;
        else if (connectUnraised) _connectDue = _start.At;
        _looksAgain = _asks.TryGetValue(AskId.TrackerStart, out var started) ? !StartLeftOut : TrackerPressed(TrackerStep.Start);
        _pressedBefore = !StartLeftOut && TrackerHandling.Prepares.Any(TrackerPressed) && (started is null || started.Close == "seen") && (!_looksAgain || TrackerPressed(TrackerStep.Start));
        // An ask raised and still open left no event of its own.
        Advance(Record?.PickedAt ?? _start.At, []);
    }

    /// <summary>The events so far, to be written again on a flight that was discarded and held anew.</summary>
    public IReadOnlyList<PlanEvent> Rewrite() => _recorded.ToList();

    /// <summary>What was closed for the plan that was replaced is asked again.</summary>
    private void Reopen(bool load)
    {
        // A filing seen for the old plan is asked again; Advance closes it at once when the filing is newer than the new one.
        if (_asks.TryGetValue(AskId.SubmitFiling, out var filing) && filing is { Done: true, Close: "seen" })
            (filing.Done, filing.ClosedAt, filing.Fact) = (false, null, null);
        if (load) _asks[AskId.LoadAtOrigin] = new() { RaisedAt = _start.At };
    }

    private void Add(List<PlanEvent> events, DateTimeOffset at, EventKind kind, object detail)
    {
        var e = new PlanEvent(at, kind, JsonSerializer.Serialize(detail));
        events.Add(e);
        _recorded.Add(e);
    }

    private void Close(List<PlanEvent> events, AskId id, string how, string? fact, DateTimeOffset now)
    {
        var ask = _asks[id];
        (ask.Done, ask.Close, ask.ClosedAt, ask.Fact) = (true, how, now, fact);
        // The pilot's word ends the look at a start of before the restart.
        if (id == AskId.TrackerStart && how != "seen") _looksAgain = _otherTracked = false;
        // Only what the log says from here on is a tracking of this flight.
        if (id == AskId.TrackerStart && how == "skipped") (StartLeftOut, _tracking) = (true, false);
        var kind = how == "skipped" ? EventKind.AskSkipped : how == "done" ? EventKind.AskDone : EventKind.AskSeen;
        Add(events, now, kind, new { ask = AskIds.Shown(id), fact, at = now });
        // Without a plan to come there is nothing to load for.
        if (NoPlanComes) WithoutPlan();
    }

    /// <summary>The asks that need a plan go with it.</summary>
    private void WithoutPlan()
    {
        _asks.Remove(AskId.SubmitFiling);
        _asks.Remove(AskId.LoadAtOrigin);
        _asks.Remove(AskId.Connect);
        _asks.Remove(AskId.Jumpseat);
        _asks.Remove(AskId.TrackerRefresh);
        _asks.Remove(AskId.TrackerStart);
        _asks.Remove(AskId.TrackerComplete);
    }

    private double? FromOriginNm => _picked?.Origin is { Lat: { } lat, Lon: { } lon } && _sample is { Latitude: { } y, Longitude: { } x }
        ? Geo.DistanceNm(y, x, lat, lon) : null;

    private bool Standing => _flightLoaded && _sample?.OnGround == true;

    private void Advance(DateTimeOffset now, List<PlanEvent> events)
    {
        if (NoPlanComes || _picked is null) return;
        if (_asks[AskId.MakePlan].Open && !_booksAgain && Judged(_picked) is Verdict.Tonights)
            Close(events, AskId.MakePlan, "seen",
                $"Plan read, made {_picked.MadeAt.UtcDateTime:HH:mm}Z, {_picked.Origin.Icao} to {_picked.Destination.Icao}.", now);

        if (_asks.TryGetValue(AskId.LoadAtOrigin, out var load) && load.Open)
        {
            load.Kind = _picked.Origin is { Lat: not null, Lon: not null } ? "seen" : "done";
            if (load.Kind == "seen" && Standing && FromOriginNm <= AtOriginNm)
                Close(events, AskId.LoadAtOrigin, "seen", $"Your aircraft is at {_picked.Origin.Icao}.", now);
        }

        AdvanceNetwork(now, events);
        if (_airline) AdvanceAirline(now, events);
    }

    /// <summary>The jumpseat closes with the booking; the tracker's asks follow it.</summary>
    private void AdvanceAirline(DateTimeOffset now, List<PlanEvent> events)
    {
        var booked = StateOf(AskId.MakePlan) == "seen";
        if (booked && IsOpen(AskId.Jumpseat)) Close(events, AskId.Jumpseat, "seen", $"Your flight from {_start.From} is booked.", now);
        if (!WithTracker || !booked) return;
        if (!_asks.ContainsKey(AskId.TrackerRefresh)) _asks[AskId.TrackerRefresh] = new() { RaisedAt = now, Kind = "done" };
        // Tracking says the booking shows: closed here, whichever loop read the line.
        if ((_trackedLines > 0 || _seenRunning) && Handling is { On: true } && IsOpen(AskId.TrackerRefresh))
            Close(events, AskId.TrackerRefresh, "seen", $"Your booking shows in {TheTracker}", now);
        if (!_asks.ContainsKey(AskId.TrackerStart) && StateOf(AskId.LoadAtOrigin) is not (null or "open"))
            _asks[AskId.TrackerStart] = new() { RaisedAt = now };
        if (_asks.TryGetValue(AskId.TrackerStart, out var start) && start.Open)
        {
            start.Kind = _readable ? "seen" : "done";
            if (LogTracks || RestsInFlight || _seenRunning) Close(events, AskId.TrackerStart, "seen", $"Tracking started in {TheTracker}", now);
        }
        // Left out by the pilot and tracked all the same: its report is asked about at the end.
        if (StateOf(AskId.TrackerStart) == "skipped" && (_tracking || (_onStand && (_trackedLines > 0 || _completed || _sending))))
            Close(events, AskId.TrackerStart, "seen", $"Tracking started in {TheTracker}", now);
        if (_onStand && StateOf(AskId.TrackerStart) is not (null or "skipped") && !_asks.ContainsKey(AskId.TrackerComplete))
            _asks[AskId.TrackerComplete] = new() { RaisedAt = now };
        if (_asks.TryGetValue(AskId.TrackerComplete, out var complete) && complete.Open)
        {
            complete.Kind = _readable ? "seen" : "done";
            // wayPoint's own Submit waits for its proof, which the line alone is not.
            if (_sending && Handling is not { HoldsReport: true }) Close(events, AskId.TrackerComplete, "seen", StartedSending(TrackerName), now);
        }
    }

    public PlanView? Plan => _picked is null || Record is null ? null : new(
        _picked.RequestId, _picked.MadeAt, Record.PickedAt, _picked.Origin.Icao, _picked.Destination.Icao,
        _picked.Origin is { Lat: not null, Lon: not null }, _picked.Alternate is { Length: > 0 } alternate ? alternate : null, _picked.Callsign, _picked.AircraftIcao,
        _picked.Registration, _picked.InitialAltitudeFt, _picked.Fuel.RampKg, _picked.Fuel.TakeoffKg, _picked.Fuel.LandingKg,
        _picked.PaxCount, _picked.InPounds, PlanTimes.From(_picked),
        Fixes(_picked))
    {
        TripFuelKg = _picked.Fuel.TripKg, Charts = ChartsOf(_picked), Ofp = _picked.Ofp, OriginRunway = _picked.OriginRunway, DestinationRunway = _picked.DestinationRunway,
    };

    public static IReadOnlyList<PlanFixView> Fixes(PlanSummary p) =>
        p.Fixes.Select(f => new PlanFixView(f.Ident, f.Lat, f.Lon, f.AltitudeFt, f.SecondsFromTakeOff / 60)).ToList();

    public PlanReadView ReadView => new(_read, _message, _readAt, _latest is null ? null : new(
        _latest.RequestId, _latest.MadeAt, _latest.Origin.Icao, _latest.Destination.Icao,
        _matched is { Plan: null } ? new Verdict.NotTonights(default).Word : Judged(_latest).Word))
    {
        Status = Status,
    };

    /// <summary>What is known about the plan the aircraft gets. The first that applies: a problem wins.</summary>
    private PlanStatusView? Status
    {
        get
        {
            if (_picked is null || IsOpen(AskId.MakePlan) || NoPlanComes) return null;
            if (_matched is { Plan: null, Equal: false }) return new("otherFlight", $"No plan in {_planner.Planner} fits this flight now");
            if (_matched is null && Newer && Judged(_latest!) is not (Verdict.Tonights or Verdict.Unsure))
                return new("otherFlight", $"{_planner.Planner}'s latest plan is another flight");
            var held = Loads?.PlanId;
            if (held is not null && held != _picked.RequestId) return new(PlanStatusView.OtherInLoader, $"{_loader!.Plugin.Name} holds another plan");
            if (_matched is { Equal: true }) return new("cantTell", $"Two plans in {_planner.Planner} fit this flight");
            if (Newer) return new("cantTell", $"{_planner.Planner} has a newer plan{(_unsure ? "" : " for this flight")}");
            return held is not null || _readWorked ? new("current", !_byValues ? "Plan is current" : $"Plan is current, matched by {PlanMatch.By(_picked, _pick)}") : new("cantTell", "Plan not read again yet");
        }
    }

    /// <param name="offBlocks">Off blocks: an open ask to start the flight in the tracker takes the bar, in amber.</param>
    /// <summary>
    /// The current ask is the first open one on stand. Failing that, the amber one once off blocks. Failing that, the first
    /// open ask in order.
    /// </summary>
    public IReadOnlyList<AskView> Asks(bool offBlocks = false)
    {
        // A countdown is current before every other ask, so it is never counted unseen.
        AskId? current = (CountingAsk is { } counting && IsOpen(counting) ? counting : (AskId?)null)
            ?? Enum.GetValues<AskId>().Where(id => AskIds.OnStand(id) && IsOpen(id)).Select(id => (AskId?)id).FirstOrDefault()
            ?? (BookingSpeaks ? (AskId?)AskId.MakePlan : null)
            ?? (offBlocks && IsOpen(AskId.TrackerStart) ? (AskId?)AskId.TrackerStart : null)
            ?? Enum.GetValues<AskId>().Where(IsOpen).Select(id => (AskId?)id).FirstOrDefault();
        List<AskView> views = [];
        foreach (var id in Enum.GetValues<AskId>())
        {
            if (!_asks.TryGetValue(id, out var ask)) continue;
            var state = ask.Done ? ask.Close : id == current ? "current" : "waiting";
            var amber = id == AskId.TrackerStart && ask.Open && offBlocks;
            var (title, line) = Words(id, amber);
            var doubted = false;
            if (Handling is { On: true } handled && AskIds.Tracker(id)) (title, line) = Handled(handled, id, ask.Open, title, line);
            if (id == AskId.TrackerStart && ask is { Open: true, Doubted: true } && _readable
                && !(Handling is { On: true, Start: { } own } && (own.Works || own.LookFirst || own.NotRunning))) (line, doubted) = ($"{NotStarted} Start it there, or press Done again to close this.", true);
            if (id == AskId.MakePlan) (title, line) = _airline ? BookingWords(ask.Open, title, line) : MakingWords(ask.Open, title, line);
            if (id == AskId.SubmitFiling) line = ask.Open && FiledUnseen ? FiledUnseenWords : FilingLine(ask.Open, line);
            AskView view = new(AskIds.Shown(id), state, ask.Open && Unseen(id) ? "done" : ask.Kind, title, line, ask.RaisedAt, ask.ClosedAt, ask.Fact)
            {
                CanDone = ask.Kind == "done" || AskIds.Tracker(id) || (ask.Open && Unseen(id)), Amber = amber,
                Window = !ask.Open ? null : id == AskId.MakePlan ? _airline ? BookingWindowState : MakingWindowState
                    : id == AskId.SubmitFiling ? FilingWindowState : TrackerWorks(id) ? "working" : null,
                Open = !ask.Open ? null : id == AskId.MakePlan ? _airline ? BookingOpenWords : MakingOpenWords
                    : id == AskId.SubmitFiling ? FilingOpenWords
                    : Handling is { On: true } shown && AskIds.Tracker(id) && shown.Of(id) is { Hidden: true } ? $"Open {TheTracker}" : null,
                MayBeBooked = id == AskId.MakePlan && _airline && ask.Open && MayBeBooked,
                OpenPress = id == AskId.MakePlan && _airline && ask.Open ? OpenPressShown : null,
                Back = id == AskId.MakePlan && ask.Open && Back is { } back ? back with { ByHand = SaysHow } : null,
                CanRetry = ask.Open && (id == AskId.MakePlan && _airline && MayRetry || id == AskId.SubmitFiling && FilingLimited),
                MayBeFiled = id == AskId.SubmitFiling && ask.Open && MayBeFiled,
                Reads = id == AskId.MakePlan && _airline && ask.Open && BookedNoPlan,
                Differs = !ask.Open ? null : id == AskId.MakePlan ? _airline ? BookingFormDifference : MakingDifference
                    : id == AskId.SubmitFiling ? FilingDifference : null,
                Until = !ask.Open ? null : id == AskId.SubmitFiling ? FilingUntil : id == AskId.MakePlan && _airline ? LooksAgainAt : null,
                Stalled = id == AskId.MakePlan && ask.Open && NotThere, LeftTo = !ask.Open ? null : doubted ? LeftTo.Pilot : LeftToOf(id, amber, (title, line) == ReadsPlan),
                Offers = id == AskId.MakePlan && ask.Open && Offered is { } plan ? new(plan.RequestId, plan.Origin.Icao, plan.Destination.Icao, plan.MadeAt) : null,
            };
            views.Add(ClientAsk(id, view) with { Activity = ask.Open ? ActivityOf(id) : null });
        }
        return views;
    }

    /// <summary>The pilot pressed, the planner was read, and the new plan was not there.</summary>
    private bool NotThere => _asked && _picked is null && _read != "checking" && !PlannerOff;

    /// <summary>The flight's planner is switched off: wayPoint makes and reads no plan. Set on the way out, as <see cref="Making"/> is.</summary>
    public bool PlannerOff { get; set; }

    /// <summary>The flight's network is switched off: wayPoint sees neither the filing nor the connection.</summary>
    public bool NetworkOff { get; set; }

    /// <summary>wayPoint would see this ask's step on the network, and can't while that is off: the pilot says that it is done.</summary>
    private bool Unseen(AskId id) => NetworkOff && id is AskId.SubmitFiling or AskId.Connect or AskId.Disconnect;

    private (string, string) ReadsPlan => ("Reading your plan", $"Waiting for {_planner.Planner}.");
    private string NoPlanRead => $"{_planner.Planner} is switched off, so wayPoint reads no plan.";
    /// <summary>What follows once the pilot has booked.</summary>
    private string BackWords => PlannerOff ? $"Press I've booked it here after that. {NoPlanRead}" : "Press I've booked it here after that: wayPoint then reads the plan.";

    // The planner's page of a stopped Dispatch may stay open: a plan made there after the stop has none that came after it.
    private DateTimeOffset? StoppedAfter(PlanSummary plan) =>
        _cancelled.Where(c => c.At >= plan.MadeAt && TonightsPlan.OfCancelled(plan, _airline, [c])).Max(c => (DateTimeOffset?)c.At);

    /// <summary>What the last press found instead of the new plan, and what is the pilot's to do where the button beside it does not say it.</summary>
    private (string Title, string Line) NotThereWords()
    {
        const string notThere = "The new plan isn't there yet", isIt = "Is this your booking's plan?";
        var (planner, press) = (_planner.Planner, _airline ? "press I've booked it" : "press I've generated it");
        // Only of a press that was made, or may have been.
        const string again = "wayPoint does not generate it again.";
        var look = PressMade ? $" wayPoint does not generate another, so look in {planner} first." : "";
        // The airline may still be making the plan of a booking.
        var generate = PressMade ? $"{again} Generate it there only if it is missing, then {press}."
            : $"Generate it there{(_airline ? " if it is missing" : "")}, then {press}.";
        var onPage = FoundBooking is null ? $" {generate}" : $" {MakeOnPage}";
        if (_read == "failed") return ("The plan was not read", $"{_message} " + (FoundBooking is not null ? MakeOnPage
            : PressMade ? $"{again} Generate it only if it is missing, then {press}." : $"wayPoint reads it again when you {press}."));
        if (_matched is { Plan: null }) return _matched.Equal
            ? ("Two plans fit this flight", $"Keep only the one you fly in {planner}, then {press}.{look}")
            : (notThere, $"No plan in {planner} fits this flight's route, aircraft and time.{onPage}");
        if (_latest is null) return ("The plan is not read yet", FoundBooking is null ? $"{(PressMade ? again + " " : "")}Generate it in {planner} {(PressMade ? "only " : "")}if it is missing, then {press}." : MakeOnPage);
        var (route, made) = ($"{_latest.Origin.Icao} to {_latest.Destination.Icao}", $"made {_latest.MadeAt.UtcDateTime:HH:mm}Z");
        return Judged(_latest) switch
        {
            Verdict.NoAirlineTag => (notThere, $"{planner}'s latest is not from {_site.Name}.{onPage}"),
            Verdict.AnotherFlights => (notThere, $"{planner}'s latest is {route}, another flight's. {MakeOnPage}"),
            Verdict.Unsure when FoundBooking is not null => (isIt, $"{route}, {made}. If it is, press Use this plan."),
            Verdict.Unsure when Offered is not null => (isIt, $"{planner}'s latest is {route}. Press Use this plan if it is right.{look}"),
            Verdict.Unsure => (notThere, $"{route} is {planner}'s latest and does not fit this flight.{onPage}"),
            Verdict.Cancelled when Offered is not null => Older(StoppedAfter(_latest) is { } at ? $"stopped Dispatch at {at.UtcDateTime:HH:mm}Z" : "pressed Dispatch"),
            Verdict.Cancelled => (notThere, $"{planner}'s latest is of a flight you cancelled.{onPage}"),
            _ when _pick?.PlanId is not null && !_pageOpened => ("The plan you chose isn't the latest any more", PressMade ? $"{again} Generate it in {planner} only if it is missing, then {press}."
                : $"Open {planner} and generate a new one, then {press}."),
            _ when Offered is not null => Older("pressed Dispatch"),
            _ => (notThere, $"{planner} still has the one {made}.{onPage}"),
        };

        (string, string) Older(string then) => ($"{planner} has an older plan", $"{route}, {made}, before you {then}. If it is {(_airline ? "your booking's" : "this flight's")}, press Use this plan.{look}");
    }

    private const string BookingReady = "Your booking is ready.", NeverSends = " wayPoint never sends it for you.";

    private (string Title, string Line) Words(AskId id, bool amber)
    {
        var origin = _picked?.Origin.Icao ?? (_start.From == "" ? "your departure airport" : _start.From);
        return id switch
        {
            AskId.Jumpseat => ($"Jumpseat to {_start.From} first", (_lastArrival is null ? "" : $"wayPoint last saw you arrive at {_lastArrival}. ") + $"This flight starts at {_start.From}."),
            AskId.MakePlan when PlannerOff && !_airline => ("Generate the plan", $"{NoPlanRead} Generate your own, then press I've generated it."),
            AskId.MakePlan when _read == "checking" && !PlannerOff && (!BooksInWindow || BookedByPilot || FoundBooking is not null) && NoPlanWindow => ReadsPlan,
            AskId.MakePlan when NotThere && (!BooksInWindow || BookedByPilot || FoundBooking is not null) && NoPlanWindow => NotThereWords(),
            // It books on no page wayPoint knows: only that it is booked, and who makes the plan.
            AskId.MakePlan when _airline && _site.Books is null => ($"Book your flight with {_site.Name}",
                $"Book it on your airline's site{(_site.SaysOfPlans && _site.PlanOfBooking is null ? $" and generate its plan in {_planner.Planner}" : "")}. {BackWords}"),
            AskId.MakePlan when BooksInBrowser => ($"Book your flight in {_site.Name}",
                $"In your browser, choose your flight. Set network {NetworkWord}{(PlannerOff ? "" : $" and {_planner.Planner} on")}, then press {BookButton}. {BackWords}"),
            AskId.MakePlan when _airline => ($"Book {_start.From} to {_start.To} in {_site.Name}",
                $"Set network {NetworkWord} and the departure time{(PlannerOff ? "" : $". Switch {_planner.Planner} on")}, then press {BookButton}."),
            AskId.MakePlan when _planner.Making is null => ("Generate the plan", $"{_planner.Planner} takes no flight from wayPoint. Generate the plan there, then press I've generated it."),
            AskId.MakePlan => ("Generate the plan", $"{_planner.Planner} is open in your browser, filled in. Press {_planner.Making.Button} there, then press I've generated it."),
            AskId.SubmitFiling => ("File your flight plan", FileYourself),
            AskId.TrackerRefresh => ($"Refresh {TheTracker}", BookingReady),
            AskId.TrackerStart => ($"Start the flight in {TheTracker}", amber
                ? $"wayPoint needs you: start the flight in {TheTracker} now, or press Done if it is tracking."
                : "Press Next, then Start Flight there."),
            AskId.TrackerComplete when Handling is null && TrackerPressed(TrackerStep.Submit) => ("Report not confirmed",
                $"wayPoint pressed Submit in {TheTracker} for this flight. Look there before you press anything."),
            AskId.TrackerComplete => ($"Complete the flight in {TheTracker}", "Press Complete Flight, then Submit there." + NeverSends),
            AskId.Connect => ($"Connect to {_names.Network} in {_names.Client}", "Paste the callsign and the type, then press Connect."),
            AskId.Disconnect => ($"Disconnect from {_names.Network}", $"You are parked and still connected: disconnect in {_names.Client}."),
            AskId.LoadAtOrigin => ($"Load the {_picked?.AircraftIcao ?? "aircraft"} at {origin}",
                "In the World Map choose a stand there, then press Fly."),
            _ => throw new ArgumentOutOfRangeException(nameof(id)),
        };
    }

    /// <param name="moved">Once the flight has moved, where it started is a matter of record, not of where it is now.</param>
    public IReadOnlyList<CheckView> Checks(bool moved = false)
    {
        CheckView tonights = _picked is null
            ? _latest is null ? new("tonights", "waiting", "no plan yet") : new("tonights", "waiting", "not tonight's")
            : Judged(_picked) is Verdict.Differs d
                ? new("tonights", "differs", string.Join(", ", new[]
                {
                    d.From is null ? null : $"plan from {d.From}, you typed {_start.From}",
                    d.To is null ? null : $"plan to {d.To}, you typed {_start.To}",
                }.Where(x => x is not null)))
                : new("tonights", "matches", $"made {_picked.MadeAt.UtcDateTime:HH:mm}Z");
        var at = _picked?.Origin.Icao ?? _start.From;
        CheckView origin = moved && _asks.TryGetValue(AskId.LoadAtOrigin, out var load) && load is { Done: true, Close: "seen" }
            ? new("atOrigin", "matches", $"at {at}")
            : _picked is null ? new("atOrigin", "waiting", "no plan yet")
            : _picked.Origin.Lat is null || _picked.Origin.Lon is null
                ? new("atOrigin", "cantTell", $"Not known: the plan has no position for {at}")
            : Standing && FromOriginNm is { } nm
                ? nm <= AtOriginNm ? new("atOrigin", "matches", $"at {at}")
                    : new("atOrigin", "differs", $"{Math.Round(nm).ToString("N0", CultureInfo.InvariantCulture)} NM from {at}", nm)
                : new("atOrigin", "waiting", "no flight loaded yet");
        return _airline && _pick is not null ? [tonights, origin, AircraftCheck()] : [tonights, origin];
    }

    /// <summary>The plan's aircraft against the pick. A warning only: it never blocks anything.</summary>
    private CheckView AircraftCheck()
    {
        if (_picked is null || _pick is null) return new("aircraft", "waiting", "no plan yet");
        static string Key(string? reg) => (reg ?? "").Replace("-", "").Replace(" ", "").ToUpperInvariant();
        var (type, reg) = (_picked.AircraftIcao, _picked.Registration);
        var typeDiffers = !string.IsNullOrEmpty(type) && _pick.AircraftType is not null && !string.Equals(type, _pick.AircraftType, StringComparison.OrdinalIgnoreCase);
        var regDiffers = Key(reg).Length > 0 && Key(reg) != Key(_pick.Registration);
        if (typeDiffers || regDiffers)
        {
            var plan = string.IsNullOrEmpty(type) ? $"{reg} without a type"
                : string.IsNullOrEmpty(reg) ? $"{type} without a registration" : $"{type} {reg}";
            return new("aircraft", "differs", $"plan has {plan}, you picked {_pick.AircraftType} {_pick.Registration}");
        }
        if (string.IsNullOrEmpty(reg)) return new("aircraft", "cantTell", "Not known: the plan has no registration");
        if (string.IsNullOrEmpty(type)) return new("aircraft", "cantTell", "Not known: the plan has no type");
        return new("aircraft", "matches", $"{type} {reg}");
    }

    public LoadingView? Loading()
    {
        var ground = _ground?.Plugin.Name;
        if (ground is null && _loader is null) return null;
        LoadItemView Item(HandlingState? state, bool done, string running, string finished)
        {
            if (ground is null) return new("absent", "");
            if (done) return new("done", $"{finished} in {ground}");
            return state switch
            {
                HandlingState.NotCalled => new("notYet", "Not yet"),
                HandlingState.NotAvailable => new("unavailable", $"Not available in {ground}"),
                HandlingState.Bypassed => new("unavailable", $"Bypassed in {ground}"),
                HandlingState.Called => new("called", $"Called in {ground}"),
                HandlingState.Running => new("running", $"{running} in {ground}"),
                _ => new("cantTell", $"{ground} state not known"),
            };
        }
        var boarding = Item(_handled?.Boarding, _boardingDone, "Boarding", "Boarding done");
        var refuel = Item(_handled?.Refuel, _refuelDone, "Refuelling", "Refuelling done");
        return new(boarding, refuel,
            boarding.State == "done" ? _boarded : _handled is { Boarded: var boarded } && (boarded > 0 || boarding.State is "called" or "running") ? boarded : null,
            _picked?.PaxCount, _picked?.Fuel.RampKg,
            _loader is null ? null : Loads is { } loads ? new(true, loads.Phase) : new(false, null),
            ground is null ? null : _loadingEnded ? _fuelFrozen : FuelNow(refuel.State), Cargo(boarding.State))
        {
            Pushback = _handled?.Pushback is HandlingState.Called or HandlingState.Running ? _handled.Pushback : null,
            Preparing = _loader is not null && Loads is { Preparing: true },
        };
    }

    /// <summary>The fuel that rises by at least this much in a refuel is taken as the aircraft's own (a placeholder).</summary>
    public const double FuelRiseProvesKg = 50;

    /// <summary>
    /// The sim's fuel as loaded, only while the refuel runs or is done and the fuel rose by
    /// <see cref="FuelRiseProvesKg"/> since it began: at the stand the sim's figure alone is not proven the aircraft's own.
    /// </summary>
    private double? FuelNow(string refuel) =>
        refuel is "running" or "done" && _fuelNow is { } now && _fuelAtRefuel is { } began && now - began >= FuelRiseProvesKg
            ? now : null;

    /// <summary>The cargo percent while boarding runs; when boarding is done, all of it, if the percent was ever read.</summary>
    private int? Cargo(string boarding) => boarding switch
    {
        "running" => _handled?.CargoPercent,
        "done" => _cargoSeen ? 100 : null,
        _ => null,
    };
}
