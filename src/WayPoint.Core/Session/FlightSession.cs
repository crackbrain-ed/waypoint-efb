using System.Text.RegularExpressions;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.NetworkClient;

namespace WayPoint.Core.Session;

public enum CommandResult
{
    Ok, NotInterrupted, QuestionChanged, StoreUnavailable, BadCode, SameAirports, UnknownScenario, FlightOpen, EndAsked, NoFlight, NotCompleted,
    SetupNeeded, NoAsk, AskClosed, ReadRefused, NotPlanFlight, NoFilingLink, NotOnlineFlight,
    BadRegistration, BadType, BadCallsign, BadDeparture, NotCancellable, NotOpen, ClosingOver, TrackerOver, ClientOver, UnknownSite, SwitchOff, PluginOff, FilingOff,
    BadGoal, GoalsNotYet, CoachingChanged, BadTopic, NotOnline, NoticeOver, ReportOpen, ReportYours, ReportGoes, BookingBusy, FilingBusy, Jumpseating, ToolNotFound, ToolNotStarted, ToolHidden, NothingHeld, AwayOver,
    PlanUnread, OpenedJustNow, UnknownAnswer, AnswerNotYet, UnknownType, UnknownCount, UnknownSet, UnknownChoice, OtherHasHand, HandBusy, HandSilent, NoEmergency, HeldByEmergency, GoingOver, AnswerFirst,
}

/// <summary>Start as the page sends it. Codes are taken as they are: nothing is repaired.</summary>
public sealed record StartRequest(string? Scenario, string? From, string? To)
{
    public string? Registration { get; init; }
    public string? AircraftType { get; init; }
    public string? Callsign { get; init; }
    public string? DepartureTime { get; init; }
    /// <summary>The row of the airline's list.</summary>
    public StartRow? Row { get; init; }
    /// <summary>The departure as an instant; it wins over <see cref="DepartureTime"/>.</summary>
    public string? DepartureAt { get; init; }
    /// <summary>The airline's flight leaves as soon as possible: no time was chosen, and none of the page's counts.</summary>
    public bool Soon { get; init; }
    /// <summary>The id of one of the planner's profiles, public or the pilot's own.</summary>
    public string? Airframe { get; init; }
    /// <summary>The profiles were there to choose from: what was sent, the default too, is remembered for the aircraft.</summary>
    public bool KeepProfile { get; init; }
    /// <summary>The core's own name for the profile: never the page's.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ProfileName { get; init; }
    /// <summary>The request id of the plan already made that is to be used; only a flight without an airline takes it.</summary>
    public string? PlanId { get; init; }
    /// <summary>The page draws what a look found. For one that does not, a look that saw no booking raises no question.</summary>
    public bool Asks { get; init; }
}

public sealed record StartRow(string? Callsign, string? Departs);

public sealed record SessionRules
{
    public TimeSpan NoDataAfter { get; init; } = TimeSpan.FromSeconds(10);
    public double JumpBaseNm { get; init; } = 10;
    public double JumpSpeedKt { get; init; } = 1000;
    /// <summary>How far from its last place, above the approach, a flight loaded by hand may be.</summary>
    public double LoadedByHandNm { get; init; } = 50;
    /// <summary>Within this an aircraft has stayed where it stood: about 20 m, well under any pushback or taxi.</summary>
    public double StoodWithinNm { get; init; } = 0.01;
}

/// <summary>Decides when a flight begins, ends, is interrupted or discarded. Single-threaded, with no clock of its own.</summary>
public sealed partial class FlightSession
{
    private readonly FlightRecorder _recorder;
    private readonly StageRules _stageRules;
    private readonly SessionRules _rules;
    /// <summary>Null where no plugin is known: then nothing fills a role.</summary>
    private readonly Plugins.PluginRegistry? _plugins;
    private readonly Plans.PluginPlans _planners;
    private readonly Plans.KeptPlans _keptPlans;
    public Plans.KeptPlans KeptPlans => _keptPlans;
    private readonly ProgramList _programs;
    private readonly string _source;
    /// <summary>The presses that may have booked, beyond their flights. Before anything of an earlier run is taken up.</summary>
    private readonly Booking.BookingPressFile _presses;
    private readonly SimSourceKind _kind;
    private readonly FlightPresence _presence = new();
    private readonly List<(DateTimeOffset At, double Fpm)> _verticalSpeeds = [];

    private StoredFlight? _flight;
    private StageDetector? _detector;
    /// <summary>Set whenever a flight is held.</summary>
    private FlightFigures? _figures;

    private bool _connected;
    private string? _simName;
    private uint _pause;
    private DateTimeOffset? _since;
    private DateTimeOffset? _lastSampleAt;
    private SimSample? _sample;
    /// <summary>The sim's clock as last read in a loaded flight, how far it was ahead of the real one when it last went on, and when it was read. In memory only.</summary>
    private (DateTimeOffset Read, TimeSpan Ahead, DateTimeOffset At)? _simClock;
    /// <summary>The aircraft's strings from the last usable sample outside the main menu. In memory only.</summary>
    private AircraftText? _aircraft;
    /// <summary>The last altitude seen on the ground, for the height above the departure field. In memory only.</summary>
    private double? _departureAltitudeFt;
    private (double Lat, double Lon, DateTimeOffset At)? _position;
    private int _enginesRead;
    /// <summary>The autopilot master read 1 in this flight: only then does a 0 mean "off". In memory only.</summary>
    private bool _autopilotDriven;
    private readonly Plugins.AircraftReader _own;
    /// <summary>What wayPoint knows of the aircraft it has a profile of.</summary>
    public Plugins.AircraftProfiles AircraftProfiles { get => _own.Profiles; set => _own.Profiles = value; }
    /// <summary>The sim closed or loaded another flight since the flight held was interrupted or ended.</summary>
    private bool _loadedSinceEnd;
    private bool _holdAfterEnd;
    /// <summary>The same, since the program started with the flight file closed.</summary>
    private bool _replacedUnsaved;
    /// <summary>The aircraft was seen parked with engines off and has not left, started up or gone silent since.</summary>
    private bool _seenParked;
    /// <summary>Slew moves it off the stand it was seen on, so the next flight still begins at Prepare. No proof that it is parked now.</summary>
    private bool _slewedFromStand;
    /// <summary>A flight cancelled in Prepare: the next Start holds its flight at Prepare, as the aircraft has not left.</summary>
    private bool _preparedBefore;
    /// <summary>What was typed for the flight held, which "Use the plan's airport" does not change.</summary>
    private (string Id, string From, string? To)? _typed;
    /// <summary>What a cancel gives back to Start, and a skipped flight that a restart lets go. In memory only.</summary>
    private KeptStart? _kept;
    /// <summary>Where the aircraft stood at the last usable sample, when that one was on the ground. In memory only.</summary>
    private (double Lat, double Lon)? _standing;
    /// <summary>
    /// The airports near where the sim last placed the aircraft; From is filled from them when there is one. A silence or
    /// a closed sim keeps them; a flight load, a Start or a flight under way ends them. In memory only.
    /// </summary>
    private IReadOnlyList<string>? _nearSim;
    /// <summary>A waiting Resume met its flight but can't be written yet: recording goes on until it can.</summary>
    private bool _pickingUp;
    private DateTimeOffset? _pickUpFailedAt;
    private static readonly TimeSpan PickUpRetry = TimeSpan.FromSeconds(5);

    public FlightSession(FlightRecorder recorder, StageRules stageRules, SessionRules rules,
        SimSourceKind kind = SimSourceKind.Real, Func<SetupSettings>? setup = null, Action<string>? log = null, Tracking.IReportKeeper? reports = null, TimeProvider? clock = null,
        Plugins.PluginRegistry? plugins = null, Booking.BookingPressFile? presses = null)
    {
        _presses = presses ?? new(null, _ => { });
        _plugins = plugins;
        _programs = plugins?.Programs ?? ProgramList.SimOnly;
        (_recorder, _stageRules, _rules, _kind, _setup, _log, _reports) = (recorder, stageRules, rules, kind, setup, log, reports);
        _source = kind == SimSourceKind.Real ? "real" : "replay";
        _planners = Plans.PluginPlans.Of(plugins);
        _keptPlans = new(_planners, clock ?? TimeProvider.System);
        Types = _planners.Types;
        _own = new(log);
        Restart(_recorder.Store.LoadUnfinished(), heldActive: false);
        TakeUpReport((clock ?? TimeProvider.System).GetUtcNow());
        // The first sample is compared with where the flight was last seen, so another aircraft is not a landing.
        if (_flight?.State.Detector is { Latitude: { } lat, Longitude: { } lon, LastAt: { } at }) _position = (lat, lon, at);
    }

    private InstalledAircraft _installed = InstalledAircraft.Of(ScanState.Looking);
    private AircraftMemory _memory = AircraftMemory.Empty;
    private StartRemembered? _remembered;

    /// <summary>What the scan found, or why not. Posted by the worker once the scan ends.</summary>
    public void InstalledSeen(InstalledAircraft installed) => _installed = installed;

    /// <summary>What was read from, or kept for, aircraft.json.</summary>
    public void Remember(AircraftMemory memory) => _memory = memory;

    /// <summary>The types the planner can plan for.</summary>
    public AircraftTypes Types { get; set; }

    /// <summary>
    /// What the last accepted planned Start adds to the memory, given once; null after a free flight. Called on the session's
    /// channel only; the immutable result is what leaves it.
    /// </summary>
    public StartRemembered? TakeRemembered()
    {
        var taken = _remembered;
        _remembered = null;
        return taken;
    }

    /// <summary>Applies an addition to the session's own memory (the file could not take it).</summary>
    public void RememberAdded(StartRemembered added) => _memory = added.AddTo(_memory);

    private IReadOnlyList<Plans.RawAirframe> _airframes = [];

    /// <summary>What the planner's page listed as the pilot's saved airframes.</summary>
    public void AirframesSeen(IReadOnlyList<Plans.RawAirframe> airframes) => _airframes = airframes;

    /// <summary>The pilot's saved airframes, as far as they are known.</summary>
    public IReadOnlyList<Plans.Airframe> SavedAirframes => Plans.Airframes.From(_airframes, Types.Codes);

    public string? ProfileFor(string? registration, string type) => _memory.ProfileFor(registration, type);

    private StartOffer? OfferAt(DateTimeOffset now)
    {
        if (!CanStart) return null;
        // This reads what is due from the logbook, the last flown with it.
        var from = SuggestFrom(now);
        var airframes = SavedAirframes;
        return StartOffer.Build(_aircraft, _installed, _memory, Types, now, _lastFlown, FlownFor()) with
        {
            Kept = _kept, From = from, Near = _nearSim ?? [], Airframes = airframes.Count > 0 ? airframes : null,
            Flown = FlownOffer(from?.Icao), Plan = _latestPlan, PlanLook = _planLook,
        };
    }

    private const int RecentCount = 3;
    private IReadOnlyList<RecentFlightView>? _recent;
    /// <summary>A flight finished, or the file opened: the list is read at the next snapshot with nothing failing.</summary>
    private bool _recentDue = true;
    private string? _doneId;
    /// <summary>The callsign the client stays connected as, although "Fly on from here" said it disconnects. Gone once the client is off.</summary>
    private string? _stillConnected;
    /// <summary>The callsign of a flight ended while the client was connecting for it.</summary>
    private string? _connectsYet;
    private (string FlightId, string Callsign, Plugins.FlightRoles? Roles)? _flownOff;

    /// <summary>What the flight on screen has to tell the pilot. Gone with it.</summary>
    public FlightAlerts Alerts { get; } = new();

    // What the logbook tells Start. Read when a flight finished, never once per snapshot.
    private readonly KnownAirports _airports = new();

    /// <summary>Where the names the stored plans gave are kept for the page.</summary>
    public Airports.AirportDirectory? Directory { get; init; }
    /// <summary>The runways a landing is placed on. Without a list no runway is told.</summary>
    public Airports.RunwayDirectory Runways { get; init; } = Airports.RunwayDirectory.Empty;
    /// <summary>Null: no local time is told.</summary>
    public Airports.LocalTimes? LocalTimes { get; init; }
    private LastFlown? _lastFlown;
    private string? _arrival;
    private bool _arrivalUnread;
    /// <summary>Who reads the plan of the flight completed last.</summary>
    private string? _arrivalReader;
    private bool _lastFlownDue = true, _arrivalDue = true, _airportsDue = true;
    /// <summary>Until one full read worked; after that only the finished flights are added.</summary>
    private bool _airportsAll = true;
    private readonly List<string> _airportIds = [];

    /// <summary>Flights finished, or the file opened: what is read from the logbook is read again.</summary>
    private void LogbookChanged(params string[] finished)
    {
        (_recentDue, _lastFlownDue, _arrivalDue, _airportsDue, _bookListed) = (true, true, true, true, false);
        _readAtStart = null;
        _logbookVersion++;
        ForgetFlown();
        _airportIds.AddRange(finished);
    }

    private void ReadLogbook()
    {
        if (_recorder.Failed) return;
        // The airports first: the arrival is judged by them.
        if (_airportsDue)
        {
            _airportsDue = false;
            try
            {
                var seen = _recorder.Store.LoadAirports(_source, _airportsAll ? null : _airportIds);
                _airports.Add(seen);
                _airportsRead++;
                // Oldest first, so the name of the plan made last stays.
                foreach (var a in seen.OrderBy(a => a.PlanMadeAt)) Directory?.Learn(a.Icao, a.Name);
                _airportsAll = false;
                _airportIds.Clear();
            }
            catch (StoreException) { }
        }
        if (_lastFlownDue)
        {
            _lastFlownDue = false;
            try { _lastFlown = LastFlownInLogbook(); }
            catch (StoreException) { (_lastFlown, _ownFlights) = (null, (OwnFlightsAt, OwnUnread, null)); }
        }
        // Its plan could not be read, and the planner may be asked again.
        if (_arrivalUnread && !_keptPlans.RestingFor(_arrivalReader) && _keptPlans.Reading is null) _arrivalDue = true;
        if (_arrivalDue)
        {
            _arrivalDue = false;
            try { _arrival = ArrivalOfLastCompleted(); }
            catch (StoreException) { _arrival = null; }
        }
    }

    /// <summary>
    /// The aircraft of the newest finished flight that moved. An incomplete one counts by its own segment only: what was
    /// recorded under its question belongs to other flights. When its registration can't be told, there is none.
    /// </summary>
    private LastFlown? LastFlownInLogbook()
    {
        var flight = NewestFew().FirstOrDefault(f => f.Status == FlightStatus.Completed
            || f.Stages.Any(s => s.Segment == 0 && s.Stage is not (null or FlightStage.Prepare))
            || f.State.Flown.Any(m => m.Segment == 0));
        if (flight is null) return null;
        var (values, pick) = (flight.State.Values, flight.State.Pick);
        return FlightPick.ParseRegistration(values?.Registration.Value ?? pick?.Registration) is { } registration
            ? new(registration, FlightPick.ParseType(values?.AircraftType.Value ?? pick?.AircraftType))
            : null;
    }

    /// <summary>
    /// Where the pilot landed last: the airport the flight was judged to end at when that was another one, its destination when it stopped there, else the known airport it stopped
    /// at. The typed destination is taken on trust only when wayPoint has nothing to compare the place with.
    /// </summary>
    private string? ArrivalOfLastCompleted()
    {
        _arrivalUnread = false;
        // One that was stopped after its landing is completed for no query; the newest few hold it when it is the last.
        if ((_recorder.Store.LoadNewest(_source, 10).FirstOrDefault(EndJudge.Landed) ?? _recorder.Store.LoadNewest(_source, 1, completedOnly: true).FirstOrDefault()) is not { } flight) return null;
        if (EndJudge.Told(flight) is { Airport: { } landed } told && (told.AirportBy == SaidBy.Pilot || EndJudge.NotAsPlanned(told) is not null)) return landed;
        (double Lat, double Lon) stop;
        if (flight.State.Detector is { Latitude: { } lat, Longitude: { } lon }) stop = (lat, lon);
        // A flight split off at Resume has an empty detector.
        else if (_recorder.Store.LoadTrack(flight.Id).LastOrDefault(r => r.Segment == 0 && r.Sample is { Latitude: not null, Longitude: not null }) is { } last)
            stop = (last.Sample.Latitude!.Value, last.Sample.Longitude!.Value);
        else return null;

        var held = PlanOf(flight, _recorder.Store.LoadPlan(flight.Id));
        _arrivalUnread = held.Unread;
        _arrivalReader = ReaderOf(Scenarios.Of(flight.Start));
        if (held.Unread) return null;
        var destination = held.Plan?.Destination;
        if (destination is { Lat: { } dLat, Lon: { } dLon } && Geo.DistanceNm(stop.Lat, stop.Lon, dLat, dLon) <= ArrivedNm
            && KnownAirports.IsCode(destination.Icao)) return destination.Icao;
        if (_airports.At(stop.Lat, stop.Lon) is { } near) return near;
        var typed = flight.Start?.To;
        var placed = destination is { Lat: not null, Lon: not null }
            || (destination is not null && _airports.PositionOf(destination.Icao) is not null)
            || (typed is not null && _airports.PositionOf(typed) is not null);
        return !placed && KnownAirports.IsCode(typed) ? typed : null;
    }

    /// <summary>
    /// The airport the aircraft stands at, as last reported by the sim; else, while the sim tells nothing of a flight,
    /// where the last flight ended; else nothing. While the sim has a flight loaded the last landing is never offered.
    /// </summary>
    private SuggestedFrom? SuggestFrom(DateTimeOffset now)
    {
        ReadLogbook();
        var state = StateAt(now);
        if (state is SimState.Running or SimState.Paused)
            _nearSim = _standing is { } at ? NearSim(at) : null;
        if (_nearSim is [var one]) return new(one, "sim");
        // Two that near are not guessed between, and the last landing is not where the aircraft is.
        if (_nearSim is { Count: > 1 } || SimTells(state)) return null;
        return _arrival is { } arrival ? new(arrival, "lastFlight") : null;
    }

    /// <summary>The sim runs or is paused with a flight loaded, out of its menu: what it says of the aircraft counts.</summary>
    private bool SimTells(SimState state) =>
        state is SimState.Running or SimState.Paused && _connected && _sample is not null && _presence.IsUsable(_sample) && !_presence.MainMenu;

    /// <summary>The last scan's position, the directory and the plans' airports it was made with, and what it found.</summary>
    private ((double Lat, double Lon) At, Airports.AirportDirectory? Directory, int Airports, IReadOnlyList<string> Near)? _nearScan;
    /// <summary>Counts each time the plans' airports gained some, so a scan made before is made again.</summary>
    private int _airportsRead;

    /// <summary>
    /// The file's airports and the plans' near the position, by code, each once. Scanned again only when the position,
    /// the directory or the plans' airports changed: this runs on every snapshot.
    /// </summary>
    private IReadOnlyList<string> NearSim((double Lat, double Lon) at)
    {
        if (_nearScan is { } scan && scan.At == at && ReferenceEquals(scan.Directory, Directory) && scan.Airports == _airportsRead)
            return scan.Near;
        IReadOnlyList<string> near = [.. (Directory?.Near(at.Lat, at.Lon, Plans.PlanFlow.AtOriginNm) ?? [])
            .Concat(_airports.Near(at.Lat, at.Lon)).Distinct().Order(StringComparer.Ordinal)];
        _nearScan = (at, Directory, _airportsRead, near);
        return near;
    }

    private static readonly Regex Code = CodePattern();
    [GeneratedRegex(@"^[A-Z]{4}\z")]
    private static partial Regex CodePattern();

    /// <summary>Started by the pilot and not yet moved: it waits for the flight to be loaded.</summary>
    private static bool Unflown(StoredFlight? flight) => flight is { Status: FlightStatus.Open, Active: false, Start: not null };

    /// <summary>Start would not answer FlightOpen: the one predicate for it and for the offer.</summary>
    public bool CanStart => !(_flight is { Status: FlightStatus.Interrupted }
        || (_flight is { Status: FlightStatus.Open } open && (open.Start is not null || open.Active)));

    /// <summary>The end of wayPoint would cut something of a flight: one is not put away yet, or the client is still being disconnected for the last one.
    /// An old report on Start is none of these: it is kept over a restart.</summary>
    public bool FlightUnderWay => HoldsOpen || _flownOff is not null;

    private bool HoldsOpen => !CanStart || (_flight is { } flight && OnStand(flight) && !IsOver(flight));

    private bool _endAtWork;

    /// <summary>Whether the program still closes, sends or disconnects something.</summary>
    public void EndAtWork(bool works) => _endAtWork = works;

    public CommandResult Start(StartRequest request, DateTimeOffset now) => Start(request, now, null);

    /// <param name="booking">What is known of a booking before the flight is started. With one that was found the flight has no pick: the airports are its own.</param>
    /// <param name="only">Only says whether it would be refused.</param>
    private CommandResult Start(StartRequest request, DateTimeOffset now, BookingRecord? booking, bool only = false)
    {
        var found = booking is { Found: true };
        if (request.Scenario is not { } scenario || !Scenarios.Has(scenario)) return CommandResult.UnknownScenario;
        var on = Scenarios.Of(scenario);
        var (planned, airline) = (on.HasPlan, on.Booked);
        var to = string.IsNullOrEmpty(request.To) ? null : request.To;
        // The airline's flight is picked on its site after this press: the route and the aircraft come with its plan.
        var open = airline && to is null && string.IsNullOrEmpty(request.From);
        var from = request.From ?? "";
        if (!open && (!Code.IsMatch(from) || (to is not null && !Code.IsMatch(to)) || (planned && to is null)))
            return CommandResult.BadCode;
        if (planned && !airline && from == to) return CommandResult.SameAirports;
        // One that is not here can't be set up: the flight goes on, and asks the pilot for what it would have done. So with one switched off.
        bool SetupLacks(string? plugin) => Lacks(plugin) && !KeptOut(plugin);
        if (SetupLacks(on.Planner) || SetupLacks(on.Network) || SetupLacks(on.Airline)) return CommandResult.SetupNeeded;
        FlightPick? pick = null;
        if (planned && !open && !found)
        {
            if (FlightPick.ParseRegistration(request.Registration) is not { } registration) return CommandResult.BadRegistration;
            string? airframe = null;
            if (!string.IsNullOrEmpty(request.Airframe) && (airframe = FlightPick.ParseAirframe(request.Airframe)) is null)
                return CommandResult.BadType;
            var type = FlightPick.ParseType(request.AircraftType);
            // The airline's list names no type code, and an airframe may carry none: then it is what is remembered, or nothing.
            if (type is null)
            {
                if (!string.IsNullOrWhiteSpace(request.AircraftType) || (!airline && airframe is null)) return CommandResult.BadType;
                type = airframe is null ? _memory.TypeByRegistration.GetValueOrDefault(registration) : null;
            }
            // The airline gives the callsign: one typed here is ignored.
            if (!airline && FlightPick.ParseCallsign(request.Callsign) is null) return CommandResult.BadCallsign;
            var callsign = airline ? "" : FlightPick.ParseCallsign(request.Callsign)!;
            var soon = airline && request.Soon;
            var departure = soon ? FlightPick.Soonest(now) : request.DepartureAt is not null
                ? FlightPick.ParseInstant(request.DepartureAt, now) : FlightPick.ParseDeparture(request.DepartureTime, now);
            if (departure is not { } time) return CommandResult.BadDeparture;
            var row = airline && request.Row is { } chosen ? new Booking.Lists.RowKey(to!, chosen.Callsign, chosen.Departs) : null;
            string? planId = null;
            if (!airline && !string.IsNullOrEmpty(request.PlanId) && (planId = FlightPick.ParsePlan(request.PlanId)) is null)
                return CommandResult.BadCode;
            pick = new FlightPick(registration, type, callsign.Length == 0 ? null : callsign, time, row, airframe, planId, airframe is null ? null : request.ProfileName) { Soon = soon };
        }
        var livery = pick is null ? null : _installed.Liveries.FirstOrDefault(l => l.Registration == pick.Registration);
        if (!CanStart) return EndAsked() is null ? CommandResult.FlightOpen : CommandResult.EndAsked;
        if (only) return CommandResult.Ok;
        _presses.Again();
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now)))
            return CommandResult.StoreUnavailable;
        // Unknown is not "none": without the list a cancelled flight's plan could be taken again.
        IReadOnlyList<CancelledFlight> cancelled = [];
        if (planned)
        {
            try { cancelled = _recorder.Store.LoadCancelled(); }
            catch (StoreException) { return CommandResult.StoreUnavailable; }
        }

        var start = new StartInfo(scenario, from, to, DateTimeOffset.FromUnixTimeMilliseconds(now.ToUnixTimeMilliseconds())) { Plugins = Scenarios.Kept(scenario) };
        if (_flight is null || Finished)
        {
            LeaveReport(now);
            var prepared = _preparedBefore && StateAt(now) is SimState.Running or SimState.Paused;
            Hold(new StoredFlight { Id = Guid.NewGuid().ToString(), Status = FlightStatus.Open, Source = _source, StartedAt = now, Start = start,
                State = new SavedState { Pick = pick, Booking = booking } }, now, prepared ? FlightStage.Prepare : null);
            if (prepared) AddStage(new(FlightStage.Prepare, now, StageBasis.Observed), now, 0);
        }
        else
        {
            _flight.Start = start;
            (_flight.State.Pick, _flight.State.Plugins, _flight.State.Booking) = (pick, start.Plugins, booking);
            _recorder.Touch();
        }
        _generation++;
        (_booking, _overtaken, _overtakenId) = (null, null, null);
        _flight!.State.TrackedBefore = _beforeStart is { Tracker.Tracks: true };
        LeaveLook();
        // What Fly looked up was for this Start: the next one is asked for again.
        PlanLooked(null, null);
        DropFiling();
        ForgetTold();
        (_typed, _kept, _nearSim) = ((_flight!.Id, from, to), null, null);
        (_stillConnected, _connectsYet, _flownOff, _ended, _tonight, _left) = (null, null, null, null, null, null);
        (_plan, _network, _rowsUnread, _readBackTriedAt, _readBackLogged) = (null, null, false, null, false);
        if (on.Network is { } network)
        {
            _network = new NetworkFlow(_flight!.Id, FlightNetwork.Flown(_plugins, network), NameOf(on.Planner));
            _network.Bind(Member, false);
        }
        // Kept with the flight, so the jumpseat names the same place after a restart. Only when this Start asks for one:
        // a restart judges by the From of then, which "Use the plan's airport" may have changed.
        // A flight chosen from the airline's own list: the airline itself said where the pilot is.
        var unread = false;
        var arrived = airline && !open && !found && request.Row is null ? LastArrival(out unread) : null;
        _arrivalLateFor = unread ? _flight!.Id : null;
        _flight!.State.LastArrival = arrived == from ? null : arrived;
        _recorder.Touch();
        if (planned)
        {
            _plan = NewFlow(_flight!, start, pick, airline ? _flight.State.LastArrival : null, cancelled);
            // Only for the plan chosen on Fly: this press is the one that uses it. Any other plan is still to be made.
            _wanted = pick?.PlanId is not null ? ReadReason.Start : null;
        }
        _remembered = pick?.AircraftType is not { } picked ? null : new StartRemembered(new(pick.Registration, picked), pick.Callsign,
            livery is not null && !_installed.Liveries.Any(l => l.Registration == pick.Registration && Types.CodeFor(l.Model) is not null) ? StartRemembered.KeyOf(livery.Model) : null,
            airline)
            { Profile = airline || pick.PlanId is not null || !request.KeepProfile ? null : pick.Airframe ?? AircraftMemory.DefaultProfile };
        SyncValues();
        // So the typed values are in the file at once. A failure here shows as "can't save" and is tried again.
        _recorder.Flush(now);
        KeepReport();
        return CommandResult.Ok;
    }

    /// <summary>The set of a flight; one that has none stored reads as the typed airports alone.</summary>
    private FlightValues ValuesOf(StoredFlight flight) => flight.State.Values ?? FlightValues.Resolve(flight.Start, null, null, flight.State.Pick, Scenarios.Of(flight.Start), flight.State.Booking is { PressedAt: not null });

    /// <summary>
    /// The one rule for the set: an interrupted, completed or incomplete flight never changes; one that has not moved is
    /// worked out again; one that has moved keeps what it knows and fills what it can't tell. True when it changed.
    /// </summary>
    private bool SyncValues()
    {
        if (_flight is not { Status: FlightStatus.Open } flight) return false;
        var next = FlightValues.Resolve(flight.Start, _aircraft, Plan?.Picked, flight.State.Pick, On, flight.State.Booking is { PressedAt: not null });
        var current = ValuesOf(flight);
        var set = flight.Active ? current.Fill(next) : next;
        if (set == current) return false;
        flight.State.Values = set;
        _recorder.Touch();
        return true;
    }

    /// <summary>Takes a flight that has no stage yet.</summary>
    private void Hold(StoredFlight flight, DateTimeOffset at, FlightStage? stage = null, bool renew = false)
    {
        if (!renew) LeaveStand(at, another: true);
        _flight = flight;
        ForgetTold();
        (_rowsUnread, _readBackTriedAt, _readBackLogged) = (false, null, false);
        _detector = new StageDetector(_stageRules, stage);
        (_holdAfterEnd, _loadedSinceEnd, _departureAltitudeFt, _preparedBefore, _elsewhereNow, _critical, _goesDown) = (false, false, null, false, false, true, false);
        if (renew) _recorder.Renew(flight, at);
        else _recorder.Begin(flight, at);
        _figures = new FlightFigures();
    }

    /// <summary>The way back from a completed flight. Only that it is put away is stored, and nothing is sent.</summary>
    /// <param name="without">"Finish without it", also at Fly's reminder: there is no report for this flight, and nothing reminds of one.</param>
    public CommandResult Done(string id, DateTimeOffset now, bool without = false)
    {
        if (without && Reminder(id) is { } reminder) return MayGoOut(reminder, now) ? CommandResult.ReportGoes : AnswerReminder(reminder, ReportIs.None, now);
        if (_flight is not { } flight || !Finished || flight.Id != id) return CommandResult.NotCompleted;
        // A flight completed a moment ago may not have been judged yet.
        JudgeOnStand(now);
        if (!without && OpenReport() is not null) return CommandResult.ReportOpen;
        if (without && ReportGoesNow(id, now)) return CommandResult.ReportGoes;
        if (without) AnswerReport(id, ReportIs.None, now);
        PutDown(flight, now);
        return CommandResult.Ok;
    }

    /// <summary>A report still open stays the pilot's, as the reminder on Fly.</summary>
    private void PutDown(StoredFlight flight, DateTimeOffset now)
    {
        LeaveReport(now);
        LeaveStand(now);
        _recorder.Flush(now, stamp: false);
        ForgetFlown();
        _doneId = flight.Id;
        _bookListed = false;
        KeepReport();
        ForgetTold();
        _generation++;
    }

    /// <summary>
    /// A started flight that has not left the blocks, as far as wayPoint can tell. The one rule for the command and the
    /// view. The last sample is looked at only for an active flight: any usable sample that moves makes it active.
    /// </summary>
    private bool CanCancel(SimState state)
    {
        if (_flight is not { Status: FlightStatus.Open, Start: not null } flight) return false;
        if (flight.State.MovedUnseen || flight.Stages.Any(s => s.Stage is not (null or FlightStage.Prepare)) || flight.State.Flown.Count > 0
            || flight.State.Detector.AirborneSeen) return false;
        // A sample the detector has not seen since a silence has not been compared with where the aircraft stood.
        return !flight.Active || (_detector?.Stage == FlightStage.Prepare && state is SimState.Running or SimState.Paused
            && !(flight.State.Detector.LastAt is { } judged && _lastSampleAt - judged > _rules.NoDataAfter)
            && _sample is { GroundSpeedKt: not null, OnGround: not null } last && !FlightPresence.Moves(last));
    }

    /// <summary>The flight is deleted with everything recorded for it, and what was typed is kept for Start.</summary>
    public CommandResult Cancel(string id, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        return CanCancel(StateAt(now)) ? Discard(flight, now) : CommandResult.NotCancellable;
    }

    private CommandResult Discard(StoredFlight flight, DateTimeOffset now)
    {
        var id = flight.Id;
        // The booking may exist: the next flight must know of the press. Without a site there is nowhere to press.
        if (!KeepPress() && !GoesWithPress) return CommandResult.StoreUnavailable;
        var prepared = _detector?.Stage == FlightStage.Prepare;
        var typed = TypedFor(flight);
        var cancelled = On.HasPlan
            ? new CancelledFlight(now, PlanTag.Of(id), On.Booked, Plan?.PickedIds ?? []) 
            {
                Booking = On.Booked ? flight.State.Booking?.Number : null,
                // Whether the press filed may not be known yet.
                Filing = flight.State.Filing is { MayBeFiled: true } press ? press with { Of = press.Of ?? (Plan?.Picked is { } its ? FiledFlight.Of(its) : null) } : null,
            }
            : null;
        if (!_recorder.TryDiscard(cancelled)) return CommandResult.StoreUnavailable;

        _kept = typed;
        LetGo();
        _generation++;
        // The aircraft may still be running: it must not begin the next flight by itself and take the page from Start.
        (_holdAfterEnd, _loadedSinceEnd, _preparedBefore) = (true, false, prepared);
        _recorder.Flush(now);
        return CommandResult.Ok;
    }

    /// <summary>What Fly held at the flight's Dispatch, for a flight that is let go: it fills Fly again and starts nothing.</summary>
    private KeptStart TypedFor(StoredFlight flight)
    {
        var (start, pick, picked) = (flight.Start!, flight.State.Pick, Plan?.Picked);
        var (from, to) = _typed is { } typed && typed.Id == flight.Id ? (typed.From, typed.To) : (start.From, start.To);
        // A plan the flight was changed to fly is still the booking's airports.
        var stays = On.Booked && flight.State.Booking is { Known: true } && to is not null
            ? new Aircraft.StillBooked(picked?.Origin.Icao ?? from, picked?.Destination.Icao ?? to, picked is not null) : null;
        return new(start.Scenario, from, to, pick?.Registration, pick?.AircraftType, pick?.Callsign,
            pick?.DepartureTime.UtcDateTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))
            { Row = pick?.Row, PlanId = pick?.PlanId, Airframe = pick?.Airframe, Booked = stays };
    }

    /// <summary>
    /// An open flight ended by the pilot, wherever it is: kept as incomplete with what was recorded, or as it was judged where it
    /// is parked. Nothing is sent to the sim, the client or the tracker; a countdown or a program still to be started goes with the flight.
    /// </summary>
    public CommandResult End(string id, DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || flight.Id != id) return CommandResult.NotOpen;
        if (!KeepPress() && !GoesWithPress) return CommandResult.StoreUnavailable;
        var loaded = _elsewhereNow;
        if (flight is { Start: null, Active: false })
        {
            // It began by itself and nothing was flown: a load discards it the same way.
            if (!_recorder.TryDiscard(null)) return CommandResult.StoreUnavailable;
        }
        else
        {
            var parked = StaysOpen(flight) ? flight.State.End : null;
            var emergencies = flight.State.Emergencies;
            if (Plan is { } its) SeeReport(flight, its, now);
            if (parked is not null) Finish(flight, FlightStatus.Completed, ParkedAt(flight) ?? now, EndJudge.Confirmed(parked));
            else Finish(flight, FlightStatus.Incomplete, now, EndJudge.Stopped(EndFactsOf(flight, Plan?.Picked, LandedOn(flight))));
            _recorder.Touch();
            if (!_recorder.Flush(now))
            {
                (flight.Status, flight.EndedAt, flight.State.End, flight.State.Emergencies) = (FlightStatus.Open, null, parked, emergencies);
                _recorder.Touch();
                return CommandResult.StoreUnavailable;
            }
            StopStarts(now, "ended");
            if (parked is null && On.Tracker is not null) Say(flight, ReportIs.None, SaidBy.Pilot, now);
            _recorder.Flush(now);
            if (parked is not null)
            {
                FlightCompleted(flight);
                Measure(flight, now);
                LeaveHeldReport(flight);
            }
            LogbookChanged(flight.Id);
            _recorder.Release();
        }
        var (callsign, client, roles, since) = (Plan?.Picked?.Callsign?.ToUpperInvariant(), OnNetwork.Names.Client, OnNetwork.Roles, ParkedAt(flight) ?? now);
        _ended = Finished && On.Tracker is { } tracker ? (id, tracker, flight.State.Report) : null;
        LetGo();
        // wayPoint disconnects nothing here, so Fly says that the client is still connected, also when it connects only now.
        if (ClientHandling.Ours(_link, callsign)) LeaveConnected(id, callsign!, roles, client, since, stands: !loaded && flight.State.Detector.Grounded == true
            && flight.State is { Ended: null or { StayedAt: null, TimerAt: null }, Client: null or { DisconnectUsedAt: null } });
        else if (_client is { MayStillConnect: true } asked && asked.FlightId == id) _connectsYet = callsign;
        _generation++;
        (_holdAfterEnd, _loadedSinceEnd, _preparedBefore) = (true, loaded, false);
        return CommandResult.Ok;
    }

    /// <summary>Nothing of the flight stays held.</summary>
    private void LetGo()
    {
        (_flight, _detector, _figures, _plan, _network, _wanted) = (null, null, null, null, null, null);
        (_rowsUnread, _readBackTriedAt, _readBackLogged, _pickingUp, _pickUpFailedAt) = (false, null, false, false, null);
        (_starting, _booking, _restored, _mayBeOverdue, _elsewhereNow) = (null, null, null, null, false);
        DropFiling();
        ForgetTold();
    }

    private IReadOnlyList<RecentFlightView>? Recent()
    {
        if (!_recentDue || _recorder.Failed) return _recent;
        _recentDue = false;
        try
        {
            _recent = _recorder.Store.LoadRecent(RecentCount).Select(f => new RecentFlightView(
                // One that was stopped, and arrived as the pilot says, keeps its debrief.
                f.Id, f.End is { FinalBy: SaidBy.Pilot, Kind: EndKind.Arrived or EndKind.EndedAt } ? FlightStatus.Completed : f.Status, f.Start?.From, f.Start?.To, f.AircraftTitle, f.StartedAt, f.OnBlocksAt, f.EndedAt, f.LastStage)
                { Scenario = f.Start?.Scenario, Ended = EndedView.Of(f.End) }).ToList();
        }
        catch (StoreException)
        {
            _recent = null;
        }
        return _recent;
    }

    /// <summary>Picks up the unfinished flight that an earlier run left behind.</summary>
    /// <param name="heldActive">A flight under way is held already: an unused one from the file is then dropped.</param>
    private void Restart(StoredFlight? unfinished, bool heldActive)
    {
        if (unfinished is not { } flight) return;
        var saved = flight.LastSavedAt ?? flight.StartedAt;
        KeepSilentFrom(flight);
        _recorder.Begin(flight, saved, stored: true);
        (_flight, _takenUp, _leftBefore) = (flight, flight.Id, flight.Id);
        // The last sample, not the last save: that one can be of a time without the sim. Under a question nothing was looked at since.
        (_servicesAsOf, _servicesUnjudged) = (flight.State.Detector.LastAt, flight.Id);
        var services = ServiceWatch.Ended(flight.Services);
        KeepServices(flight, flight.Status == FlightStatus.Open ? services : ServiceWatch.Cut(services));
        // The time wayPoint was down is nobody's span: the first look fills it as not known.
        if (flight.Status == FlightStatus.Open) SetAtc(flight, AtcAlong.Cut(flight.Atc, flight.State.Detector.LastAt ?? saved));

        if (flight.Status == FlightStatus.Open && !flight.Active)
        {
            // What was pressed once is never pressed twice, so such a flight stays beside one under way too.
            var used = flight.State.Booking is not null || flight.State.Filing is { MayBeFiled: true } || flight.State.Client?.ConnectUsedAt is not null;
            if (flight.Start is null || (heldActive && !used))
            {
                DropRestored();
                return;
            }
            _detector = StageDetector.Restore(flight.State.Detector, _stageRules);
            RebuildFigures();
            RestorePlan(flight);
            KeepPress();
            RestoreStarts(flight, saved, carryOn: true);
            (_restored, _mayBeOverdue) = (used ? flight.Id : null, flight.Id);
            if (!_rowsUnread && DropSkipped(heldActive)) return;
            // Holding it anew deletes its rows: only once they have been read, and not when another flight's are
            // about to be put under its question. Unread rows are tried again on the tick.
            if (_rowsUnread || heldActive) _recorder.Flush(saved, stamp: false);
            else HoldAnew(flight, saved, sameSim: true);
            return;
        }
        var parked = StaysOpen(flight);
        // First: the last place takes its height from them.
        RebuildFigures();
        if (flight.Status == FlightStatus.Open && !parked) MarkInterrupted(flight, saved);
        else if (!flight.State.Stopped) ContactLost(flight, LastRead(flight, saved));
        (_fits, _unread, _cutByRestart) = (null, true, flight.Id);
        flight.ResumeRequestedAt = null;
        _detector = StageDetector.Restore(flight.State.Detector, _stageRules);
        _recorder.Touch();
        _recorder.Flush(saved, stamp: false);
        _beforeRestart = (flight.State.SimStartedAt, _figures?.LastFuelKg);
        RestorePlan(flight);
        var older = !parked && flight.State.OwnLast is null;
        if (older) JudgeOlder(flight);
        if (older && ResumeCompletes(flight)) flight.State.StoodInOlder = true;
        _recorder.Touch();
        if (flight.State.StoodInOlder && ResumeCompletes(flight)) _stoodBefore = flight.Id;
        KeepPress();
        // A run still held must not be let go after Resume: the flight was under way without it.
        RestoreStarts(flight, saved, carryOn: false);
        if (parked) LeaveParked(flight, saved);
        _recorder.Flush(saved, stamp: false);
    }

    /// <summary>What came between the last reading in the file and the last save was lost with the program.</summary>
    private static DateTimeOffset LastRead(StoredFlight flight, DateTimeOffset saved) => flight.State.Detector.LastAt is { } last && last < saved ? last : saved;

    /// <summary>The program stopped under an open flight.</summary>
    private void MarkInterrupted(StoredFlight flight, DateTimeOffset at)
    {
        _cutByRestart = flight.Id;
        flight.Status = FlightStatus.Interrupted;
        flight.InterruptedAt = at;
        flight.InterruptionCause = InterruptionCause.CoreRestart;
        KeepOwnLast(flight);
        (_fits, _unread) = (null, true);
        flight.State.Segment++;
        flight.State.SegmentCause = InterruptionCause.CoreRestart;
        _recorder.AddEvent(at, EventKind.Interrupted, 0, nameof(InterruptionCause.CoreRestart));
        ContactLost(flight, LastRead(flight, at));
        // Without its last place nothing tells whether it can have flown to where it is seen next.
        if (flight.State.Detector is { Grounded: false } seen) flight.State.OnlyRestartHid = !flight.State.SilentInAir && seen is { Latitude: not null, Longitude: not null, LastAt: not null };
    }

    /// <summary>Works the figures out again from the file and what is not saved yet.</summary>
    private void RebuildFigures()
    {
        if (_flight is not { } flight) return;
        try
        {
            _figures = FlightFigures.From([.. _recorder.Store.LoadTrack(flight.Id), .. _recorder.Unsaved], flight.Stages);
        }
        catch (StoreException)
        {
            // Never fatal: recording goes on, and the figures can't be told until the next rebuild or flight.
            _figures = FlightFigures.Unreadable;
        }
    }

    private bool Waiting => _flight is { Status: FlightStatus.Interrupted, ResumeRequestedAt: not null };

    public void Handle(SimSignal signal)
    {
        switch (signal)
        {
            case SimConnected c:
                _calledCrashed = false;
                _atClose = default;
                // Before the first connection there is nothing to clear but the position a restart left.
                if (_connected)
                {
                    Disconnected();
                    if (_flight is { } cut && !Finished)
                    {
                        KeepSilentFrom(cut);
                        cut.State.OnlyRestartHid = false;
                    }
                }
                (_connected, _simName, _since, _simStartedAt) = (true, c.SimName, c.At, c.StartedAt);
                break;
            case SimClosed c:
                _calledCrashed = false;
                if (!_connected) break;
                // Before anything is cleared or interrupted.
                if (!_seenParked) KeepUnderWay();
                EndAtClose(c.At);
                // Still rolling, no program is closed after it, unless the pilot is asked first.
                if (_seenParked || EndWaits) KeepUnderWay();
                var lost = LostSince(c.At);
                Disconnected();
                (_since, _simLeft) = (c.At, true);
                Replaced(InterruptionCause.SimClosed, c.At, lost);
                break;
            case SimPaused p:
                if ((_pause != 0) == (p.Flags != 0)) { _pause = p.Flags; break; }
                MarkFreeze(p.At);
                _pause = p.Flags;
                _since = p.At;
                // A started flight with nothing recorded yet has no time a pause could belong to.
                if (_flight is not null && !Finished && !_flight.State.Stopped && !(Unflown(_flight) && _flight.NextSampleSeq == 0))
                    _recorder.AddEvent(p.At, p.Flags != 0 ? EventKind.PauseOn : EventKind.PauseOff, _flight.State.Segment);
                break;
            case SimRunning r:
                _presence.SetRunning(r.Running);
                break;
            case SimFlightLoaded l:
                _presence.Loaded(l.IsMainMenu);
                _nearSim = null;
                if (l.Initial) break;
                ForgetPlace();
                _position = null;
                Replaced(InterruptionCause.FlightReplaced, l.At);
                break;
            case SimAirports a:
                _maps = a.Airports;
                break;
            case SimSampled s:
                AnswersAgain(s.At);
                // Judged before anything of this sample is recorded.
                LookAtOverdue(s.At, _presence.IsUsable(s.Sample) && (FlightPresence.Moves(s.Sample) || s.Sample.EnginesRunning.Contains(true)));
                Sampled(s.At, s.Sample);
                break;
        }
    }

    private void Disconnected()
    {
        _connected = false;
        _presence.Reset();
        (_pause, _lastSampleAt, _sample, _position, _aircraft, _preparedBefore) = (0, null, null, null, null, false);
        _standing = null;
        _autopilotDriven = false;
        ForgetAltimeter();
        ForgetPlace();
        _own.Forget();
        _verticalSpeeds.Clear();
    }

    /// <summary>The sim closed, or the flight in it is no longer the one being recorded.</summary>
    /// <param name="lost">Since when nothing was read, where a close has cleared what tells it.</param>
    /// <param name="apart">What comes now is another flight's, also while Resume waits.</param>
    private void Replaced(InterruptionCause cause, DateTimeOffset at, DateTimeOffset? lost = null, bool apart = false)
    {
        lost ??= LostSince(at);
        (_fits, _cameBack, _readSinceLoad) = (null, null, false);
        // A countdown cut by an interruption is over. MSFS loading its flight interrupts nothing.
        _handling?.StopCountdown(Unflown(_flight));
        _enginesRead = 0;
        _autopilotDriven = false;
        ForgetAltimeter();
        _own.Forget();
        (_seenParked, _slewedFromStand) = (false, false);
        _preparedBefore = false;
        _aircraft = null;
        _standing = null;
        _loadedSinceEnd = true;
        if (_left is { SentAt: null }) _left = null;
        if (_recorder.Store is ReopeningStore { IsOpen: false }) _replacedUnsaved = true;
        if (_flight is not { } flight || Finished) return;
        if (StaysOpen(flight))
        {
            if (!_elsewhereNow) LeaveParked(flight, lost.Value);
            return;
        }
        flight.State.OnlyRestartHid = false;
        if (!flight.State.Stopped && OffBlocks(flight)) Mark(flight, m => m with { Interrupted = true });
        if (Waiting && _pickingUp)
        {
            if (flight.State.Stopped) return;
            // The resume never reached the file and that flight is gone from the sim: ask again.
            (flight.ResumeRequestedAt, _pickingUp) = (null, false);
        }
        // A Resume that waits keeps its segment, unless something was read into it that is not the flight's.
        else if (Waiting && !apart && !IsElsewhere(flight, flight.State.Segment) && (flight.State.SegmentFirstAt is null || HasOwn(flight.State))) return;

        if (flight.Status == FlightStatus.Open)
        {
            if (!flight.Active)
            {
                HoldAnew(flight, at);
                return;
            }
            flight.Status = FlightStatus.Interrupted;
            flight.InterruptedAt = at;
            flight.InterruptionCause = cause;
            SetAtc(flight, AtcAlong.End(flight.Atc, lost.Value, AtcKeptAt(flight)));
            _recorder.AddEvent(at, EventKind.Interrupted, 0, cause.ToString());
            StopStarts(at);
            KeepOwnLast(flight);
            _replacedInAir = cause == InterruptionCause.FlightReplaced && flight.State.OwnLast?.Grounded == false;
        }
        else if (flight.State.Stopped)
        {
            if (!IsElsewhere(flight, flight.State.Segment)) return;
            flight.State.Stopped = false;
        }

        if (flight.State.Kept.LastOrDefault() is { ReplacedAt: null } kept && kept.Segment == flight.State.Segment)
            (kept.ReplacedAt, kept.ReplacedBy) = (at, cause);
        // Never told to be the flight's: read while the sim loaded.
        if (flight.State.SegmentFirstAt is not null && !HasOwn(flight.State) && !IsElsewhere(flight, flight.State.Segment)) SetApart(flight, at);
        (flight.State.SegmentFirstAt, flight.State.SegmentTitle) = (null, null);
        KeepFlown(flight);
        flight.State.Segment++;
        flight.State.SegmentCause = cause;
        ContactLost(flight, lost.Value);
        flight.Services = ServiceWatch.Cut(flight.Services);
        // Where it stood goes with the detector, so nothing after this can be compared with it.
        flight.State.MovedUnseen = true;
        _generation++;
        Plan?.Idle();
        Plan?.SimGone();
        _detector = new StageDetector(_stageRules);
        flight.State.Detector = _detector.Save();
        _recorder.Touch();
        _recorder.Flush(at);
    }

    /// <summary>
    /// The one way a flight that has not moved is held afresh: at a restart, at a close, load or jump, and once late
    /// rows are read. It keeps the id, the Start, the pick, the plan and asks, the press and booking, and the programs
    /// being started; what was read from the sim goes. A flight that began by itself is only discarded.
    /// </summary>
    /// <param name="sameSim">After a restart: the times of the services stay. A close, load or jump clears them.</param>
    private void HoldAnew(StoredFlight flight, DateTimeOffset at, bool sameSim = false)
    {
        _generation++;
        if (flight.Start is null)
        {
            _recorder.Discard();
            (_flight, _detector, _figures) = (null, null, null);
            return;
        }
        // A "Not this time" from before the restart shows only now; one given in this run keeps the flight.
        if (_rowsUnread && ReadBack(flight) && DropSkipped()) return;
        var next = new StoredFlight
        {
            Id = flight.Id, Status = FlightStatus.Open, Source = _source, StartedAt = flight.Start.At, Start = flight.Start,
            State = new SavedState
            {
                Pick = flight.State.Pick, LastArrival = flight.State.LastArrival, Booking = flight.State.Booking, Standing = flight.State.Standing, PlanStanding = flight.State.PlanStanding,
                Starts = flight.State.Starts, Filing = flight.State.Filing, Client = flight.State.Client, TakenOff = flight.State.TakenOff,
                TrackedBefore = flight.State.TrackedBefore,
            },
            Plan = flight.Plan, External = flight.External, Checks = flight.Checks, Asks = flight.Asks,
            // A list of its own is written, also an empty one: it clears the rows in the file where they are not deleted.
            Services = sameSim ? flight.Services : new List<ServiceRow>(),
        };
        if (_rowsUnread)
        {
            // What the file holds is not known: nothing is deleted, and the numbers go on.
            (next.NextSampleSeq, next.NextStageSeq, next.NextEventSeq) = (flight.NextSampleSeq, flight.NextStageSeq, flight.NextEventSeq);
            _recorder.Release();
            next.Gaps = flight.Gaps;
            Hold(next, at);
            _rowsUnread = true;
        }
        // Old rows are deleted and the new ones written in one go, so a press can't be lost in between.
        else Hold(next, at, renew: true);
        // The old aircraft's values go; what the pilot typed and the plan's stay.
        SyncValues();
        Network?.Parked(false, at);
        if (Plan is { } carried)
        {
            carried.Idle();
            carried.SimGone();
            foreach (var e in carried.Rewrite()) _recorder.AddEvent(e.At, e.Kind, 0, e.Detail);
        }
        _recorder.Flush(at);
    }

    private void Sampled(DateTimeOffset at, SimSample sample)
    {
        var previous = _lastSampleAt;
        _clockNow = at;
        MarkFreeze(at);
        // Before the first reading counted from the connection, or from the end of a pause since.
        _afterSilence = at - (previous ?? _since) > _rules.NoDataAfter;
        if (previous is null || at - previous > _rules.NoDataAfter) _since = _pause != 0 ? _since : at;

        if (sample is { Latitude: { } lat, Longitude: { } lon })
        {
            if (_position is { } p && Jumped(p, lat, lon, at, Math.Max(SimRateOf(_sample), SimRateOf(sample)))) Replaced(InterruptionCause.FlightReplaced, at);
            _position = (lat, lon, at);
        }
        JudgePlace(at, sample);

        if (previous is null || at - previous > _rules.NoDataAfter) (_seenParked, _slewedFromStand, _preparedBefore) = (false, false, false);
        if (FlightPresence.Moves(sample)) _preparedBefore = false;
        // Seen standing with engines off before: only then can the next flight start at Prepare.
        var wasParked = _seenParked || _slewedFromStand;
        _slewedFromStand = sample.Slew == true && wasParked;
        (_lastSampleAt, _sample, _readSinceLoad) = (at, sample, true);
        if (sample is { OnGround: true, AltitudeFt: { } fieldAltitude }) _departureAltitudeFt = fieldAltitude;
        for (var i = 0; i < sample.EnginesRunning.Length; i++)
            if (sample.EnginesRunning[i] is not null) _enginesRead |= 1 << i;
        if (FlightPresence.ParkedEnginesOff(sample, _enginesRead)) _seenParked = true;
        else if (FlightPresence.Moves(sample) || FlightPresence.EngineRuns(sample)) _seenParked = false;
        _verticalSpeeds.RemoveAll(v => at - v.At >= TimeSpan.FromSeconds(5) || v.At > at);
        if (sample.VerticalSpeedFpm is { } fpm) _verticalSpeeds.Add((at, fpm));
        else _verticalSpeeds.Clear();

        var usable = _presence.IsUsable(sample);
        SeePlace(at, sample, usable);
        if (_flight is { } stands && StaysOpen(stands))
        {
            if (!_elsewhereNow && (previous is not { } heard || at - heard > _rules.NoDataAfter)) LeaveParked(stands, previous ?? stands.State.Detector.LastAt ?? at);
            if (_elsewhereNow && usable && !_presence.MainMenu && sample.Slew != true) ReadAnew(at, sample, wasParked);
        }
        // Before a pick-up or the detector moves the saved position on.
        if (!_presence.MainMenu && !FlightPresence.AtNullIsland(sample) && !_elsewhereNow && (usable || !Unflown(_flight))) JudgeSilence(at, sample, previous);
        if (_flight is null)
        {
            if (usable && (!_holdAfterEnd || _loadedSinceEnd || FlightPresence.ParkedEnginesOff(sample, _enginesRead)))
                Begin(at, sample, null);
        }
        else if (Finished)
        {
            // How long it has stood parked, whether or not the sample would begin anything.
            if (OnStand(_flight) && !HeldForReport)
            {
                if (FlightPresence.ParkedEnginesOff(sample, _enginesRead)) Network?.Parked(true, at);
                else if (FlightPresence.EngineRuns(sample) || FlightPresence.Moves(sample)) Network?.Parked(false, at);
            }
            // On stand stays until an engine starts, the aircraft moves or another flight is loaded.
            if (!usable) return;
            if (!_presence.MainMenu) SeeStand(_flight, sample);
            if (_loadedSinceEnd) Begin(at, sample, null);
            else if (sample.Slew != true && (FlightPresence.EngineRuns(sample) || FlightPresence.Moves(sample)))
                Begin(at, sample, wasParked && sample.OnGround == true ? FlightStage.Prepare : null);
        }
        else if (Waiting)
        {
            // Only the first try is made here; the tick makes the later ones.
            if (usable && !_pickingUp && _fits == true) PickUp(at, sample);
        }

        _sample = sample = _own.Read(sample);
        if (usable)
        {
            _aircraft = new(AircraftProfiles.Model(sample.AtcModel), sample.AtcType, sample.AtcId, sample.AtcAirline, sample.AtcFlightNumber);
            // The same time again is a clock that stands: how far it is ahead stays, so the light goes on truly. Any other time is followed, also one the pilot set.
            // A sim connected anew may be back at the time it closed at.
            if (!_presence.MainMenu && sample.SimTimeUtc is { } read)
                _simClock = (read, previous is not null && _simClock is { } last && last.Read == read ? last.Ahead : read - at, at);
            // In the sim's menu a position means nothing.
            _standing = sample.OnGround == true && !_presence.MainMenu ? (sample.Latitude!.Value, sample.Longitude!.Value) : null;
        }
        if (ShownAutopilot(sample) == true) _autopilotDriven = true;
        SyncValues();
        if (_flight is { Status: FlightStatus.Open } flight && !_elsewhereNow && Plan is { } flow)
        {
            Apply(flow.Sample(sample, usable && !_presence.MainMenu, at), at);
            // Until the take-off: what is called at the stand after the landing is no service of this departure.
            if (usable && !_presence.MainMenu && !flight.State.Detector.AirborneSeen && !HasFlown(flight))
            {
                if (_servicesUnjudged == flight.Id)
                {
                    _servicesUnjudged = null;
                    if (!flight.Active) KeepServices(flight, ServiceWatch.SameVisit(flight.Services, _servicesAsOf, at));
                }
                KeepServices(flight, flow.Served(flight.Services, at, _servicesAsOf));
            }
        }
        if (_flight is null || Finished || _elsewhereNow || (Waiting && !_pickingUp && !IsElsewhere(_flight, _flight.State.Segment)) || _flight.State.Stopped) return;
        if (_presence.MainMenu || FlightPresence.AtNullIsland(sample)) return;
        // Loading screens are not the started flight.
        if (Unflown(_flight) && !usable) return;
        Record(at, sample, previous);
    }

    /// <summary>
    /// Marks a flight whose aircraft is not seen to have stayed put over a silence or a restart. Before Start, an aircraft
    /// that stands with its engines off may be moved freely. A started flight that is not active is judged on usable
    /// samples only, so an unreadable position does not mark it.
    /// </summary>
    private void JudgeSilence(DateTimeOffset at, SimSample sample, DateTimeOffset? previous)
    {
        if (_flight is not { Status: FlightStatus.Open or FlightStatus.Interrupted } flight || flight.State.MovedUnseen) return;
        if (flight is { Active: false, Start: null } && !FlightPresence.EngineRuns(sample) && !FlightPresence.Moves(sample)) return;
        var stood = flight.State.Detector;
        if (stood.LastAt is not { } last || (previous is not null && at - last <= _rules.NoDataAfter)) return;
        if (stood is { Latitude: { } lat0, Longitude: { } lon0 } && sample is { Latitude: { } lat, Longitude: { } lon }
            && Geo.DistanceNm(lat0, lon0, lat, lon) <= _rules.StoodWithinNm) return;
        flight.State.MovedUnseen = true;
        _recorder.Touch();
    }

    /// <summary>Up to 4, the most a flight is flown at.</summary>
    private static double SimRateOf(SimSample? sample) => Math.Clamp(sample?.SimRate ?? 1, 1, 4);

    private bool Jumped((double Lat, double Lon, DateTimeOffset At) from, double lat, double lon, DateTimeOffset at, double rate = 1)
    {
        var allowed = _rules.JumpBaseNm + _rules.JumpSpeedKt * rate * Math.Max(0, (at - from.At).TotalHours);
        return Geo.DistanceNm(from.Lat, from.Lon, lat, lon) > allowed;
    }

    private void Begin(DateTimeOffset at, SimSample sample, FlightStage? start)
    {
        LeaveReport(at);
        if (_flight is { } before) Overtake(before, at);
        // A 1 from the flight before says nothing about this one; this sample's own is counted after.
        _autopilotDriven = false;
        _own.Forget();
        Hold(new StoredFlight
        {
            Id = Guid.NewGuid().ToString(), Status = FlightStatus.Open, Source = _source,
            AircraftTitle = sample.AircraftTitle, StartedAt = at,
        }, at, start);
        if (start is { } stage) AddStage(new(stage, at, StageBasis.Observed), at, 0);
    }

    private void Record(DateTimeOffset at, SimSample sample, DateTimeOffset? previous)
    {
        var flight = _flight!;
        var segment = flight.State.Segment;
        var open = flight.Status == FlightStatus.Open;
        var elsewhere = !open && IsElsewhere(flight, segment);
        var active = FlightPresence.EngineRuns(sample) || FlightPresence.Moves(sample);
        var saveNow = false;

        if (previous is { } last && at - last > _rules.NoDataAfter)
        {
            _recorder.AddEvent(last, EventKind.SilentFrom, segment);
            _recorder.AddEvent(at, EventKind.SilentTo, segment);
        }
        ContactBack(flight, at, previous);
        // Start was pressed before there was a flight to read: its first sample says when and in what.
        if (Unflown(flight) && flight.NextSampleSeq == 0) (flight.StartedAt, flight.AircraftTitle) = (at, sample.AircraftTitle);
        if (open) flight.AircraftTitle ??= sample.AircraftTitle;
        if (open && active && !flight.Active)
        {
            flight.Active = saveNow = true;
            _ended = null;
            // Another flight is under way: what was typed for the cancelled one, and where the aircraft stood, are stale.
            (_kept, _nearSim) = (null, null);
        }
        if (!open)
        {
            if (!elsewhere) flight.State.RecordingSince ??= at;
            flight.State.SegmentFirstAt ??= at;
            flight.State.SegmentTitle ??= sample.AircraftTitle;
            var different = flight.State.SegmentCause is InterruptionCause.SimClosed or InterruptionCause.FlightReplaced;
            if (!different) flight.State.DroppedSince ??= at;
            else if (active && flight.State.Kept.All(k => k.Segment != segment))
            {
                flight.State.Kept.Add(new() { Segment = segment, FirstAt = flight.State.SegmentFirstAt.Value, Title = flight.State.SegmentTitle });
                saveNow = true;
            }
        }

        var before = flight.State.Detector;
        var touched = before.Grounded == false && before.Confirmations.ContainsKey("flip");
        var landed = flight.Stages.LastOrDefault(s => s.Stage is not null)?.Stage == FlightStage.TaxiIn;
        var was = _detector!.Stage;
        var changes = _detector.Process(at, sample, _pause != 0, open && (AwayFromDeparture(sample) || (_cameBack == flight.Id && _presence.IsUsable(sample))), open ? Plan?.Pushing : null,
            open && sample.OnGround == false && Plan?.Picked is { } route ? PlanRoute.Ahead(route, sample.Latitude, sample.Longitude) : null,
            open ? Plan?.Picked?.InitialAltitudeFt : null, _placeNow, AlongRunway(sample), HasFlown(flight),
            flight.Stages.LastOrDefault(s => s.Stage is not null)?.Stage == FlightStage.TaxiOut);
        var offBlocks = open && changes.Any(c => c.Stage == FlightStage.TaxiOut) && flight.Stages.All(s => s.Stage != FlightStage.TaxiOut);
        if (_recorder.AddSample(at, _pause != 0, segment, Kept(sample)) is { } row) _figures!.Add(row);
        if (!elsewhere) saveNow |= MarkMoves(flight, at, sample, changes);
        foreach (var change in changes)
        {
            AddStage(change, at, segment);
            KeepPlace(flight, was, change);
            (was, saveNow) = (change.Stage, true);
        }
        saveNow |= KeepLandingRunway(flight, at);
        if (StaysOpen(flight) && changes.Any(c => c.Stage is not (null or FlightStage.TaxiIn or FlightStage.OnStand))) GoesOn(flight);
        flight.State.Detector = _detector.Save();
        saveNow |= FollowRoll(flight, before.Ground, at, sample);
        FollowWay(flight, at, sample);
        if (flight.State is { FirstLanding: { FlownOn: false } first, Detector.Grounded: false }) flight.State.FirstLanding = first with { FlownOn = true };
        (flight.State.SilentInAir, flight.State.SimStartedAt) = (false, _simStartedAt);
        if (_afterSilence || AnotherSim(sample)) flight.State.OnlyRestartHid = false;
        if (flight.State.Detector.Grounded == false) flight.State.LandingUnknown = false;
        if (open && flight.State.Detector.Grounded == false) (flight.State.OnlyRestartHid, _cameBack) = (false, null);
        // An observed landing, or a wheel on the ground in the last reading before the gap, was seen.
        if (!elsewhere && !landed && !touched && changes.Any(c => c is { Stage: FlightStage.TaxiIn, Basis: StageBasis.Inferred }))
            flight.State.LandingUnknown = !flight.State.OnlyRestartHid;
        if (offBlocks) FreezeChecks(flight, at);
        FollowQuiet(at, sample, previous);
        FollowLanding(flight, at, sample);

        // One that stays open is judged once each time it parks: the landing's runway is read from the whole track.
        if (_detector is { Stage: FlightStage.OnStand, Held: false } && (changes.Count > 0 || !StaysOpen(flight)))
        {
            if (open) Park(flight, ParkedEnd(flight, LandedOn(flight)), at, changes.LastOrDefault()?.At ?? at);
            else
            {
                flight.State.Stopped = true;
                if (flight.State.Kept.FirstOrDefault(k => k.Segment == segment) is { } kept) kept.Completed = true;
                _loadedSinceEnd = false;
            }
            _recorder.Touch();
            saveNow = true;
        }
        if (saveNow)
        {
            var saved = _recorder.Flush(at);
            if (saved && open && flight.Status == FlightStatus.Completed) Measure(flight, at);
        }
        // A fast replay runs far ahead of the tick, so the 5 s are also counted on the samples. A failed save waits for the tick.
        else if (!_recorder.Failed) _recorder.SaveIfDue(at);
    }

    /// <summary>What was last read before the restart the flight was taken up in.</summary>
    private (DateTimeOffset? SimStartedAt, double? FuelKg) _beforeRestart;
    private DateTimeOffset? _simStartedAt;
    private bool _afterSilence;
    /// <summary>More than what a tank's reading swings by.</summary>
    private const double FuelAddedKg = 50;

    /// <summary>Not known to be the sim of before the restart, or it has more fuel: not the flight that was left there.</summary>
    private bool AnotherSim(SimSample sample) => _simStartedAt is null || _simStartedAt != _beforeRestart.SimStartedAt || sample.FuelKg > _beforeRestart.FuelKg + FuelAddedKg;

    /// <summary>In the file, so that a restart that follows is not taken for all that hid the flight.</summary>
    private void KeepSilence(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open or FlightStatus.Interrupted, State: { SilentInAir: false, Detector.Grounded: false } state }
            || StateAt(now) != SimState.NoData || !(now - (_lastSampleAt ?? _since) > _rules.NoDataAfter)) return;
        (state.SilentInAir, state.OnlyRestartHid) = (true, false);
        _recorder.Touch();
        // Not stamped: the time of the last save is that of the last reading.
        _recorder.Flush(now, stamp: false);
    }

    /// <summary>
    /// Away from the plan's departure and from where the recording began. False when neither is known: a flight set back
    /// to its departure has not landed there.
    /// </summary>
    private bool AwayFromDeparture(SimSample sample)
    {
        if (!_presence.IsUsable(sample) || sample is not { Latitude: { } lat, Longitude: { } lon }) return false;
        (double Lat, double Lon)? planned = Plan?.Picked?.Origin is { Lat: { } fromLat, Lon: { } fromLon } ? (fromLat, fromLon) : null;
        var began = _figures?.BeganOnGroundAt;
        return (planned ?? began) is not null && Away(planned) && Away(began);

        bool Away((double Lat, double Lon)? from) => from is not { } p || Geo.DistanceNm(lat, lon, p.Lat, p.Lon) > Plans.PlanFlow.AtOriginNm;
    }

    /// <summary>Since when nothing is read: the last sample where a silence came before; else now, also where the sim was paused.</summary>
    private DateTimeOffset LostSince(DateTimeOffset at) =>
        _pause == 0 && _flight?.State.Detector.LastAt is { } last && at - last > _rules.NoDataAfter ? last : at;

    /// <summary>Written with the flight, so a crash leaves it open in the file; the store ends it with the flight.</summary>
    private static void ContactLost(StoredFlight flight, DateTimeOffset since) =>
        flight.Gaps = Gaps.Lost(flight.Gaps, since, Gaps.StageAt(flight.Stages, since), flight.State.Segment);

    /// <summary>The flight whose open stretch without contact a restart of wayPoint began or went on in.</summary>
    private string? _cutByRestart;

    /// <summary>A sample is recorded: what was open ends here, and a silence before it is a stretch of its own.</summary>
    private void ContactBack(StoredFlight flight, DateTimeOffset at, DateTimeOffset? previous)
    {
        var restarted = _cutByRestart == flight.Id;
        _cutByRestart = null;
        if (Gaps.Open(flight.Gaps) is null)
        {
            // A flight with nothing recorded has lost nothing.
            if (flight.NextSampleSeq == 0 || previous is not { } last || at - last <= _rules.NoDataAfter) return;
            ContactLost(flight, last);
        }
        // A short silence is a sim that stutters. Over a restart it is readings that were lost.
        flight.Gaps = Gaps.Back(flight.Gaps, at, restarted ? TimeSpan.Zero : _rules.NoDataAfter);
    }

    /// <summary>When the sim was last read before the restart this flight was taken up in.</summary>
    private DateTimeOffset? _servicesAsOf;
    /// <summary>The flight taken up then, until its first sample says whether the sim can still be the same one.</summary>
    private string? _servicesUnjudged;

    private void KeepServices(StoredFlight flight, IReadOnlyList<ServiceRow> services)
    {
        if (ReferenceEquals(services, flight.Services)) return;
        flight.Services = services;
        _recorder.Touch();
    }

    private void AddStage(StageChange change, DateTimeOffset noticedAt, int segment)
    {
        _recorder.AddStage(change, noticedAt, segment);
        _figures!.Stage(_flight!.Stages[^1]);
    }

    public void Tick(DateTimeOffset now)
    {
        SettleBackup(now);
        _since ??= now;
        _clockNow = now;
        if (_recorder.Store is ReopeningStore store && store.TryOpen(now)) Adopt(now);
        _recorder.SaveIfDue(now);
        MarkFreeze(now);
        KeepSilence(now);
        LookAtSilence(now);
        RetryReadBack(now);
        LateArrival(now);
        LookAtOverdue(now, moves: false);
        FollowEmergency(now);
        JudgeDisconnect(now);
        KeepEnd(now);
        JudgeOnStand(now);
        LookAtAtc(now);
        LookAtAltimeter(now);
        LookAtDescent(now);
        LookAtTurn(now);
        LookAtArrival(now);
        LookAtStand(now);
        KeepBriefing(now);
        SeeOver(now);
        KeepReport();
        // A flight that has landed needs no sim to be finished.
        if (_pickingUp && (_sample is not null || _flight!.State.Stopped)
            && (_pickUpFailedAt is not { } failed || now < failed || now - failed >= PickUpRetry))
            PickUp(now, _sample);
    }

    /// <summary>
    /// The flight file opened while running. An unfinished flight in it is picked up as after a restart; what was
    /// recorded meanwhile and never saved becomes a different flight under its question, so neither is lost.
    /// </summary>
    private void Adopt(DateTimeOffset now)
    {
        SettleBackup(now);
        LogbookChanged();
        if (_recorder.Store.LoadUnfinished() is not { } unfinished)
        {
            _recorder.Flush(now);
            TakeUpReport(now);
            return;
        }
        var replaced = _replacedUnsaved || _flight is { Status: FlightStatus.Completed };
        LeaveReport(now);
        var detector = _detector;
        var figures = _figures;
        var held = _flight is { Status: FlightStatus.Open or FlightStatus.Interrupted } ? _recorder.Release() : null;
        (_flight, _detector, _figures, _holdAfterEnd, _pickingUp) = (null, null, null, false, false);
        Restart(unfinished, heldActive: held is { Flight.Active: true });
        // Another flight goes on: the one that only waited for its end has it.
        if (held is { Flight.Active: true } && _flight is { } waited && StaysOpen(waited)) PutAway(now);
        // A restored booked flight is open; to take another's rows under its question it has to be interrupted.
        if (held is { Flight.Active: true } && _flight is { Status: FlightStatus.Open } restored)
        {
            // It takes rows of a flight that moved: from here it must not be renewed as an unused one.
            restored.Active = true;
            MarkInterrupted(restored, restored.LastSavedAt ?? restored.StartedAt);
            StopStarts(now);
            _restored = null;
        }
        if (held is { Flight.Active: true } && _flight is null)
        {
            // The file held only an unused flight: carry on with ours.
            (_flight, _detector, _figures) = (held.Flight, detector, figures);
            _recorder.Begin(_flight, now);
            Append(held, 0);
        }
        else if (_flight is { } old)
        {
            var moved = old.State.Detector is { Latitude: { } lat0, Longitude: { } lon0, LastAt: { } seen }
                && _position is { } p && Jumped((lat0, lon0, seen), p.Lat, p.Lon, p.At);
            if (held is { Flight.Active: true })
            {
                AddUnderQuestion(old, held);
                _detector = detector ?? new StageDetector(_stageRules);
                old.State.Detector = _detector.Save();
            }
            else if (replaced || moved) Replaced(InterruptionCause.FlightReplaced, now);
            RebuildFigures();
        }
        _recorder.Flush(now);
        TakeUpReport(now);
    }

    /// <summary>
    /// Puts a flight that was never saved under the question of the one from the file. Every segment of it gets
    /// a new segment of its own, so each different flight in it stays a different flight.
    /// </summary>
    private void AddUnderQuestion(StoredFlight old, FlightBatch held)
    {
        var flight = held.Flight;
        var state = old.State;
        // The detector restored from the file is about to give way to the one of the flight held.
        KeepFlown(old);
        (state.MovedUnseen, state.OnlyRestartHid) = (true, false);
        state.ReportMarks = ReportMarks.Both(state.ReportMarks, flight.State.ReportMarks);
        if (!OffBlocks(old)) state.LeftFrom = flight.State.LeftFrom;
        // Held rows were never saved, so their stage seqs start at 0 and are renumbered from here.
        state.Flown.AddRange(flight.State.Flown.Select(m => new FlownMark(state.Segment + 1 + m.Segment, old.NextStageSeq + m.Seq)));
        if (flight.State.Places is { } places) state.Places = [.. state.Places ?? [], .. places.Select(p => p with { Seq = old.NextStageSeq + p.Seq })];
        if (state.Kept.LastOrDefault() is { ReplacedAt: null } last && last.Segment == state.Segment)
            (last.ReplacedAt, last.ReplacedBy) = (flight.StartedAt, InterruptionCause.FlightReplaced);
        var first = state.Segment + 1;
        state.Kept.Add(new()
        {
            Segment = first, FirstAt = flight.StartedAt, Title = flight.AircraftTitle,
            ReplacedAt = flight.InterruptedAt, ReplacedBy = flight.InterruptionCause,
        });
        state.Kept.AddRange(flight.State.Kept.Select(k => k with { Segment = first + k.Segment }));
        var unsplit = flight.State.Segment == 0;
        state.Segment = first + flight.State.Segment;
        state.SegmentCause = unsplit ? InterruptionCause.FlightReplaced : flight.State.SegmentCause;
        state.SegmentFirstAt = unsplit ? flight.StartedAt : flight.State.SegmentFirstAt;
        state.SegmentTitle = unsplit ? flight.AircraftTitle : flight.State.SegmentTitle;
        state.RecordingSince ??= flight.StartedAt;
        // What was lost of the old flight ends with the first sample of the one held.
        if (Gaps.Open(old.Gaps) is not null) old.Gaps = Gaps.Lost(old.Gaps, flight.StartedAt, null, first);
        old.Gaps = [.. Gaps.Back(old.Gaps, flight.StartedAt, TimeSpan.Zero), .. flight.Gaps.Select(g => g with { Segment = first + g.Segment })];
        // The first landing wins: a later flight that lands must not move it.
        if (state.Stopped && !IsElsewhere(old, first - 1)) state.LandedSegment ??= first - 1;
        state.Stopped = flight.State.Stopped;
        _recorder.Touch();
        Append(held, first);
    }

    /// <summary>Puts rows that were never saved onto the current flight, renumbered, their segments moved up by <paramref name="shift"/>.</summary>
    private void Append(FlightBatch rows, int shift)
    {
        if (ReferenceEquals(rows.Flight, _flight))
        {
            _flight.Stages.Clear();
            (_flight.NextSampleSeq, _flight.NextStageSeq, _flight.NextEventSeq) = (0, 0, 0);
        }
        foreach (var r in rows.Samples) _recorder.AddSample(r.At, r.Paused, r.Segment + shift, r.Sample);
        foreach (var r in rows.Stages) _recorder.AddStage(new(r.Stage, r.At, r.Basis), r.NoticedAt, r.Segment + shift);
        foreach (var r in rows.Events) _recorder.AddEvent(r.At, r.Kind, r.Segment + shift, r.Detail);
    }

    public void Shutdown(DateTimeOffset now)
    {
        StampStand(now);
        _recorder.Flush(now);
        KeepReport();
    }

    /// <summary>After <see cref="Shutdown"/>: the flight whose save failed. Its last rows are in memory only.</summary>
    public StoredFlight? NotSaved => _recorder.NotSaved;

    private static FlightStage? ConfirmedStage(StoredFlight flight) =>
        flight.Stages.LastOrDefault(s => s.Segment == 0 && s.Stage is not null)?.Stage;

    private static bool Flown(FlightStage? stage) =>
        stage is FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach or FlightStage.TaxiIn;

    private static bool HasFlown(StoredFlight flight) => flight.State.Flown.Count > 0 || flight.Stages.Any(s => Flown(s.Stage));

    /// <summary>Call before the detector of the current segment is replaced.</summary>
    private static void KeepFlown(StoredFlight flight)
    {
        if (flight.State.Detector.AirborneSeen) flight.State.Flown.Add(new(flight.State.Segment, flight.NextStageSeq));
    }

    /// <summary>From which stage seq on the flight is marked as flown, counting segments up to <paramref name="last"/>.</summary>
    private static long? FlownFrom(StoredFlight flight, int? last = null) =>
        flight.State.Flown.Where(m => last is null || m.Segment <= last).Min(m => (long?)m.Seq);

    /// <param name="shown">The question the pilot answered; null when the answer comes from the core itself.</param>
    public CommandResult Resume(string flightId, DateTimeOffset now, ShownQuestion? shown = null)
    {
        if (_flight is not { Status: FlightStatus.Interrupted, ResumeRequestedAt: null } flight || flight.Id != flightId)
            return CommandResult.NotInterrupted;
        if (shown is not null && shown != Question(flight)) return CommandResult.QuestionChanged;
        if (!_recorder.Flush(now)) return CommandResult.StoreUnavailable;
        _generation++;

        var done = ResumeCompletes(flight);
        if (!done && ResumeMustWait)
        {
            try { _recorder.Store.RequestResume(flight.Id, now); }
            catch (StoreException) { return CommandResult.StoreUnavailable; }
            flight.ResumeRequestedAt = now;
            return CommandResult.Ok;
        }
        return Confirm(flight, now, done, _detector, pickedUp: false) ? CommandResult.Ok : CommandResult.StoreUnavailable;
    }

    /// <summary>
    /// Confirms every segment, or, when the flight had landed before a later one was put under its question,
    /// those up to the landing; the later ones become flights of their own. The store writes the status, the saved
    /// state, the rows and the events in one transaction; memory changes only once that has worked.
    /// </summary>
    private bool Confirm(StoredFlight flight, DateTimeOffset now, bool done, StageDetector? detector, bool pickedUp)
    {
        var landed = flight.State.LandedSegment;
        var (ownFlight, away) = (Own(flight), (flight.State.Elsewhere ?? []).Select(e => e.Segment).ToList());
        var others = flight.State.Kept.Where(k => away.Contains(k.Segment) && !(k.Segment > landed)).ToList();
        var rows = landed is null && others.Count == 0 ? [] : TrackOf(flight);
        var apart = Split(flight, now, others, rows, goesOn: false);
        var later = landed is null ? [] : Split(flight, now, flight.State.Kept.Where(k => k.Segment > landed).ToList(), rows);
        // With later flights the detector is the newest one's, not this flight's: it is left alone.
        if (later.Count == 0) landed = null;
        var own = ownFlight.Stages.Where(s => landed is null || s.Segment <= landed).ToList();
        var flownFrom = FlownFrom(ownFlight, landed);
        var dropped = PrepareAfterFlying(own, flownFrom);

        var state = new DetectorState { Stage = FlightStage.OnStand };
        FlightStage? correction = null;
        var correct = false;
        if (landed is null)
        {
            state = detector?.Save() ?? flight.State.Detector.Copy();
            state.AirborneSeen |= HasFlown(ownFlight);
            var prepare = own.LastOrDefault(s => s.Stage == FlightStage.Prepare);
            if (state.Stage == FlightStage.Prepare && prepare is not null && dropped.Contains(prepare.Seq))
                (correct, correction) = (true, null);
            if (!done && (correct ? correction : state.Stage) is null && state.Grounded != false && TaxiingIn(own, flownFrom, _sample))
                (correct, correction) = (true, FlightStage.TaxiIn);
            if (correct) state.Correct(correction);
        }

        var seq = flight.NextEventSeq;
        List<EventRow> events = [];
        if (pickedUp) events.Add(new(seq++, now, EventKind.PickedUp, null, 0));
        events.Add(new(seq++, now, EventKind.Resumed, flight.InterruptedAt?.ToString("O"), 0));

        // The time on stand, when it was seen or at least noticed; the answer may come much later.
        var onStand = own.LastOrDefault(s => s.Stage == FlightStage.OnStand);
        var confirmed = flight with
        {
            Status = FlightStatus.Open, LastSavedAt = now, EndedAt = null,
            InterruptedAt = null, InterruptionCause = null, ResumeRequestedAt = null,
            Gaps = OwnGaps(flight, landed),
            State = new SavedState
            {
                Detector = state, Values = flight.State.Values, Pick = flight.State.Pick, LastArrival = flight.State.LastArrival,
                Booking = flight.State.Booking, Standing = flight.State.Standing, PlanStanding = flight.State.PlanStanding, MovedUnseen = flight.State.MovedUnseen, OnlyRestartHid = flight.State.OnlyRestartHid, LandingUnknown = flight.State.LandingUnknown,
                SilentInAir = flight.State.SilentInAir, SimStartedAt = flight.State.SimStartedAt, TrackedBefore = flight.State.TrackedBefore, Starts = flight.State.Starts,
                Filing = flight.State.Filing, Client = flight.State.Client, Away = flight.State.Away, Aways = flight.State.Aways, TakenOff = flight.State.TakenOff,
                ReportMarks = flight.State.ReportMarks, LeftFrom = flight.State.LeftFrom, FirstLanding = flight.State.FirstLanding, Emergencies = flight.State.Emergencies,
                Places = PlacesOf(flight, own), Way = flight.State.Way, Going = flight.State.Going,
            },
        };
        var stays = false;
        if (done)
        {
            // With later flights the last place is gone with the detector, and nothing waits for this one any more.
            var end = landed is null ? ParkedEnd(confirmed, LandedOn(flight)) : EndByRows(confirmed, FlightStatus.Completed, rows.Where(r => r.Segment <= landed && !away.Contains(r.Segment)));
            stays = landed is null && EndJudge.StaysOpen(end);
            if (stays) (confirmed.State.End, done) = (end, false);
            else Finish(confirmed, FlightStatus.Completed, onStand?.At ?? onStand?.NoticedAt ?? now, end);
        }
        var batch = new ResumeBatch(confirmed, events) { DroppedStages = dropped, LastSegment = landed, Later = [.. apart, .. later], Elsewhere = away };
        try { _recorder.Store.Resume(batch); }
        catch (StoreException) { return false; }
        if (done || batch.Later.Count > 0) LogbookChanged([flight.Id, .. batch.Later.Select(l => l.Flight.Id)]);
        if (done) FlightCompleted(flight);
        else if (batch.Later.Any(l => l.Flight.Status == FlightStatus.Completed)) FlightCompleted(null);

        if (landed is not null)
        {
            TakeOver(flight.State.Segment, later, now);
            return true;
        }

        // Done without having reached On stand: the aircraft in the sim is the one just completed.
        if (done && !flight.State.Stopped) _loadedSinceEnd = false;
        if (done) Network?.Parked(true, now);
        (flight.Status, flight.EndedAt, flight.LastSavedAt, flight.State) = (confirmed.Status, confirmed.EndedAt, now, confirmed.State);
        if (done) StopStarts(now);
        (flight.InterruptedAt, flight.InterruptionCause, flight.ResumeRequestedAt) = (null, null, null);
        flight.Gaps = confirmed.Gaps;
        flight.NextEventSeq = seq;
        flight.Stages.RemoveAll(s => dropped.Contains(s.Seq) || away.Contains(s.Segment));
        for (var i = 0; i < flight.Stages.Count; i++) flight.Stages[i] = flight.Stages[i] with { Segment = 0 };
        _detector = detector;
        if (away.Count == 0) _figures?.Confirmed();
        else RebuildFigures();
        // Not HasFlown: the marks went with the old saved state, and the detector's own state now carries the fact.
        if (state.AirborneSeen) _detector?.MarkAirborne();
        if (correct) _detector?.Correct(correction);
        _recorder.Stored(now);
        // Nobody followed the connection while the question was open.
        _takenUp = flight.Id;
        if (stays) LeaveParked(flight, state.LastAt ?? now);
        else if (!done) _stoodBefore = null;
        return true;
    }

    /// <summary>Lets go of the answered flight and carries on with the newest of those split off it.</summary>
    private void TakeOver(int currentSegment, IReadOnlyList<SplitFlight> flights, DateTimeOffset now)
    {
        _recorder.Release();
        var (next, segment) = (flights[^1].Flight, flights[^1].Segment);
        (_flight, _pickingUp, _fits, _unread) = (next, false, null, false);
        (_rowsUnread, _readBackTriedAt, _readBackLogged) = (false, null, false);
        _recorder.Begin(next, now, stored: true);
        if (segment != currentSegment)
            _detector = new StageDetector(_stageRules, next.Status == FlightStatus.Completed ? FlightStage.OnStand : null);
        RebuildFigures();
    }

    /// <summary>Inferred Prepare rows of a flight that had already flown when they were concluded.</summary>
    private static List<long> PrepareAfterFlying(IReadOnlyList<StageRow> rows, long? flownFrom)
    {
        List<long> wrong = [];
        var flown = false;
        foreach (var row in rows.OrderBy(r => r.Seq))
        {
            flown |= row.Seq >= flownFrom;
            if (flown && row is { Stage: FlightStage.Prepare, Basis: StageBasis.Inferred }) wrong.Add(row.Seq);
            flown |= Flown(row.Stage);
        }
        return wrong;
    }

    /// <summary>
    /// The last stage named in the rows being confirmed is Taxi in and the aircraft is on the ground. A landing
    /// recorded under the question is in a later segment than 0, so every segment is read.
    /// </summary>
    private static bool TaxiingIn(IReadOnlyList<StageRow> rows, long? flownFrom, SimSample? sample)
    {
        var dropped = PrepareAfterFlying(rows, flownFrom);
        return sample?.OnGround == true
            && rows.LastOrDefault(s => s.Stage is not null && !dropped.Contains(s.Seq))?.Stage == FlightStage.TaxiIn;
    }

    /// <summary>
    /// A waiting Resume meets its first usable flight. While that can't be written the flight stays waiting,
    /// its samples are recorded in the current segment, and the tick tries again every 5 s.
    /// </summary>
    private void PickUp(DateTimeOffset at, SimSample? sample)
    {
        var flight = _flight!;
        if (!_pickingUp)
        {
            // A detector restored after a core restart may be the only one that saw the aircraft airborne.
            KeepFlown(flight);
            var last = IsElsewhere(flight, flight.State.Segment) ? null : flight.State.Detector;
            LeaveElsewhere(flight, at);
            var own = Own(flight);
            var taxiingIn = TaxiingIn(own.Stages, FlownFrom(own), sample);
            _detector = new StageDetector(_stageRules, taxiingIn ? FlightStage.TaxiIn : null);
            if (last is not null) _detector.LastRead(last);
            if (HasFlown(own)) _detector.MarkAirborne();
            (_pickingUp, _pickUpFailedAt) = (true, null);
        }
        // While saving fails nothing can be confirmed, and trying would only wait for the file once more.
        if (_recorder.Failed) return;
        // Parked already in the first reading, it goes on for the few seconds a stand takes: an end needs a place that was read.
        var done = _detector!.Stage == FlightStage.OnStand || flight.State.Stopped;
        // Rows still buffered (a pause while waiting) must be in the file before its segments are confirmed.
        if (_recorder.Flush(at) && Confirm(flight, at, done, _detector, pickedUp: true)) _pickingUp = false;
        else _pickUpFailedAt = at;
    }

    public CommandResult EndAsIncomplete(string flightId, DateTimeOffset now, ShownQuestion? shown = null)
    {
        if (_flight is not { Status: FlightStatus.Interrupted } flight || flight.Id != flightId)
            return CommandResult.NotInterrupted;
        // Whether Resume would wait is nothing End does.
        if (shown is not null && shown with { ResumeWaits = false } != Question(flight) with { ResumeWaits = false })
            return CommandResult.QuestionChanged;
        if (!_recorder.Flush(now)) return CommandResult.StoreUnavailable;

        var rows = TrackOf(flight);
        var kept = Split(flight, now, flight.State.Kept, rows);
        // What was recorded under the question is not this flight's.
        var own = flight with { Stages = [.. flight.Stages.Where(s => s.Segment == 0)], State = flight.State with { Flown = [.. flight.State.Flown.Where(m => m.Segment == 0)] } };
        var places = flight.State.Places;
        (flight.State.End, flight.State.Places) = (EndByRows(own, FlightStatus.Incomplete, rows.Where(r => r.Segment == 0)), PlacesOf(flight, own.Stages));
        _recorder.Touch();
        var saved = _recorder.Flush(now);
        try { if (saved) _recorder.Store.EndAsIncomplete(flight.Id, kept); }
        catch (StoreException) { saved = false; }
        if (!saved)
        {
            (flight.State.End, flight.State.Places) = (null, places);
            _recorder.Touch();
            return CommandResult.StoreUnavailable;
        }
        LogbookChanged([flight.Id, .. kept.Select(k => k.Flight.Id)]);
        if (kept.Any(k => k.Flight.Status == FlightStatus.Completed)) FlightCompleted(null);
        _generation++;

        if (kept.Count == 0)
        {
            _recorder.Release();
            (_flight, _detector, _figures, _holdAfterEnd, _pickingUp) = (null, null, null, true, false);
        }
        else TakeOver(flight.State.Segment, kept, now);
        return CommandResult.Ok;
    }

    /// <summary>
    /// Every different flight recorded while the question was open becomes a flight of its own. Only the newest
    /// can stay unfinished; the older ones are completed or incomplete.
    /// </summary>
    /// <param name="goesOn">False: the interrupted flight itself goes on, so none of them does.</param>
    private List<SplitFlight> Split(StoredFlight flight, DateTimeOffset now, IReadOnlyList<KeptSegment> segments, IReadOnlyList<TrackRow> rows, bool goesOn = true) => segments.Select((kept, index) =>
    {
        var newest = goesOn && index == segments.Count - 1;
        var current = kept.Segment == flight.State.Segment;
        var status = kept.Completed ? FlightStatus.Completed
            : !newest ? FlightStatus.Incomplete
            : current ? FlightStatus.Open
            : FlightStatus.Interrupted; // A later load or close has replaced it: it is asked about next.
        var interrupted = status == FlightStatus.Interrupted;
        var cut = status is FlightStatus.Interrupted or FlightStatus.Incomplete;
        var stages = flight.Stages.Where(s => s.Segment == kept.Segment).Select(s => s with { Segment = 0 }).ToList();
        var next = new StoredFlight
        {
            Id = Guid.NewGuid().ToString(),
            Status = interrupted ? status : FlightStatus.Open,
            Source = flight.Source,
            AircraftTitle = kept.Title,
            StartedAt = kept.FirstAt,
            LastSavedAt = now,
            Active = true,
            InterruptedAt = cut ? kept.ReplacedAt : null,
            InterruptionCause = cut ? kept.ReplacedBy : null,
            Stages = stages,
            Gaps = Gaps.Split(flight.Gaps, kept.Segment, kept.FirstAt, interrupted),
            NextSampleSeq = flight.NextSampleSeq,
            NextStageSeq = flight.NextStageSeq,
            NextEventSeq = flight.NextEventSeq,
            State = new SavedState
            {
                Detector = current ? flight.State.Detector : new DetectorState(),
                Flown = flight.State.Flown.Where(m => m.Segment == kept.Segment).Select(m => m with { Segment = 0 }).ToList(),
                Segment = interrupted ? 1 : 0,
                SegmentCause = interrupted ? kept.ReplacedBy : null,
                Places = PlacesOf(flight, stages),
            },
        };
        if (status is FlightStatus.Completed or FlightStatus.Incomplete)
            Finish(next, status, status == FlightStatus.Incomplete ? kept.ReplacedAt : stages.LastOrDefault()?.At ?? stages.LastOrDefault()?.NoticedAt ?? kept.ReplacedAt ?? now,
                EndByRows(next, status, rows.Where(r => r.Segment == kept.Segment)));
        return new SplitFlight(next, kept.Segment);
    }).ToList();

    /// <summary>Unread, no end can be told by it.</summary>
    private IReadOnlyList<TrackRow> TrackOf(StoredFlight flight)
    {
        try { return _recorder.Store.LoadTrack(flight.Id); }
        catch (StoreException) { return []; }
    }

    private SimState StateAt(DateTimeOffset now) => !_connected ? SimState.Off
        : _pause != 0 ? SimState.Paused
        // Right after a restart in flight the first reading is on its way: nothing is known of the sim yet, as before it was connected.
        : _lastSampleAt is null && _unread && !(now - _since > _rules.NoDataAfter) ? SimState.Off
        : _lastSampleAt is not { } last || now - last > _rules.NoDataAfter ? SimState.NoData
        : SimState.Running;

    public Snapshot Snapshot(DateTimeOffset now)
    {
        _since ??= now;
        var state = StateAt(now);
        var since = state == SimState.NoData && _lastSampleAt is { } silent ? silent : _since.Value;
        var loaded = _connected && _sample is not null && _presence.IsUsable(_sample);
        var unsent = _unsent.FirstOrDefault();

        return new Snapshot(now, _kind,
            new SimView(state, state != SimState.Off ? _simName : null, since, _lastSampleAt, loaded, _connected && _presence.MainMenu, _simName)
                { Loading = state == SimState.Off && !_simLeft && Known(ProgramList.Sim) == true },
            StageOf(state, loaded),
            _flight is null ? null : View(_flight, now),
            Values(state, now),
            new RecorderView(Recording(state), _recorder.LastSavedAt, (_recorder.Store as ReopeningStore)?.Problem),
            Recent())
        {
            AircraftLoaded = LoadedSample(now) is not null,
            Setup = SetupBriefOf(), Tools = ToolStates(), Offer = OfferAt(now), Closing = _closing, Tracker = TrackerCountdown(), Sessions = _sessions, AppNotices = _appNotices, LeftOff = WayPoint.Core.Setup.LeftOff.Of(Settings, _programs, _found), Plugins = _programs.Uses(Settings), Needs = _programs.Needs(), Lists = WayPoint.Core.Booking.AirlinePages.Automatic(Its(AirlineId)) ? _lists : null, AirlineAirport = _airlineAirport,
            Jumpseat = WayPoint.Core.Booking.AirlinePages.Automatic(Its(AirlineId)) ? _jumpseat : null,
            Wallpaper = WallpaperNow(), Look = LookNow(), UnsentReport = unsent?.Callsign, UnsentReportFlight = unsent?.FlightId, UnsentReportTracker = UnsentTracker(unsent)?.Id, UnsentReportElsewhere = unsent?.Elsewhere == true,
            UnsentReportCount = _unsent.Count > 1 ? _unsent.Count : null, UnsentReportAt = _unsent.Count > 1 ? unsent?.At : null, UnsentReportStands = unsent is null ? null : MayGoOut(unsent, now) ? "goes" : unsent.SubmitAt is not null ? "maybe" : unsent.Stopped ? "notSent" : null, StillConnected = _stillConnected,
            ParkedDisconnect = ParkedDisconnectNow(), DisconnectComes = ParkedCounts, DisconnectGoes = ParkedGoes(now),
            Finishing = !HoldsOpen && (_endAtWork || _flownOff is not null || ParkedCounts || ParkedGoes(now)),
            Steps = StepsNow(state, now), Found = FoundNow(now), Suggestion = SuggestionNow(now), Hand = _hand,
        };
    }

    private LookView? LookNow()
    {
        var chosen = Wallpapers.Clean(Settings.Wallpaper);
        return chosen is { PanelOpacity: 100, ShowTips: true, ReduceMotion: false } ? null : new(chosen.PanelOpacity, chosen.ShowTips, chosen.ReduceMotion);
    }

    /// <summary>The one place that applies "plain background in flight"; every reader follows the snapshot.</summary>
    private WallpaperView? WallpaperNow()
    {
        var chosen = Wallpapers.Clean(Settings.Wallpaper);
        return chosen.Picture is not { } id || (chosen.PlainInFlight && BetweenBlocks(_flight))
            ? null : new(id, !Wallpapers.IsShipped(id), chosen.Strength, chosen.Tint, chosen.ShowAircraft);
    }

    /// <summary>
    /// From off blocks to on blocks. A "can't tell" row keeps the last known answer. Before any stage is known (a
    /// flight picked up in the air), being airborne is enough.
    /// </summary>
    private static bool BetweenBlocks(StoredFlight? flight) =>
        flight is { Status: FlightStatus.Open or FlightStatus.Interrupted }
        && (flight.Stages.LastOrDefault(s => s.Stage is not null)?.Stage is { } stage
            ? stage is not (FlightStage.Prepare or FlightStage.OnStand)
            : flight.State.Detector.Grounded == false);

    private IReadOnlyDictionary<string, string>? _sessions;

    public void SessionsSeen(IReadOnlyDictionary<string, string>? sessions) => _sessions = sessions;

    private RecorderState Recording(SimState state)
    {
        if (_pickingUp || _recorder.Failed || _recorder.Store is ReopeningStore { Problem: not null }) return RecorderState.Failed;
        if (_flight is null || Finished || _flight.State.Stopped) return RecorderState.Idle;
        // A started flight is not being recorded while the sim shows no flight.
        if (Unflown(_flight) && (_sample is null || !_presence.IsUsable(_sample))) return RecorderState.Waiting;
        return Waiting || state is SimState.Off or SimState.NoData ? RecorderState.Waiting : RecorderState.Recording;
    }

    private StageView StageOf(SimState state, bool loaded)
    {
        if (state == SimState.Off) return new(null, null, "simOff");
        if (_flight is null) return new(null, null, loaded ? "notRecording" : "noFlight");
        if (Waiting && !_pickingUp) return new(null, null, "noFlight");
        if (_detector?.Stage is not { } stage) return new(null, null, loaded ? "ambiguous" : "noFlight");
        return new(stage, Since(_flight, stage), null);
    }

    /// <summary>Since when it is in this stage now: for the first level flight and descent the top, for a climb that went on its first row,
    /// after a step climb or a go-around the row's own time.</summary>
    private DateTimeOffset? Since(StoredFlight flight, FlightStage stage)
    {
        var rows = flight.Stages;
        var index = rows.FindLastIndex(s => s.Stage == stage);
        if (index < 0) return null;
        if (stage == FlightStage.Climb)
        {
            var standing = rows.Standing().ToList();
            var last = standing.FindLastIndex(s => s.Stage == stage);
            return standing[standing.FindLastIndex(last, s => s.Stage != stage) + 1].At;
        }
        var earlier = stage switch { FlightStage.Cruise => FlightStage.Cruise, FlightStage.Descent => FlightStage.Approach, _ => (FlightStage?)null };
        if (earlier is null || rows.Take(index).Any(s => s.Stage == earlier)) return rows[index].At;
        return TopAt(flight, stage);
    }

    private DateTimeOffset? TopAt(StoredFlight flight, FlightStage stage)
    {
        var figures = _figures ?? FlightFigures.Unreadable;
        return stage == FlightStage.Cruise ? figures.TopOfClimbAt(flight.Stages) : figures.TopOfDescentAt(flight.Stages);
    }

    /// <summary>The type a flight with a title alone is counted under, looked up once at its landing.</summary>
    private (string Flight, string? Type)? _typeOfTitle;

    /// <summary>The figures with the word for the landing, by the type the logbook will have.</summary>
    private FiguresView Judged(FiguresView figures, StoredFlight flight)
    {
        if (figures.Touchdown is not { } touchdown) return figures;
        var type = AircraftOf.Type(flight, _plan is { } plan && plan.FlightId == flight.Id ? plan.Picked : null);
        if (type is null && flight.AircraftTitle is { } title)
        {
            if (_typeOfTitle?.Flight != flight.Id)
                try { _typeOfTitle = (flight.Id, AircraftOf.Codes(_recorder.Store.LoadCompleted(flight.Source)).GetValueOrDefault(title)); }
                catch (StoreException) { _typeOfTitle = (flight.Id, null); }
            type = _typeOfTitle?.Type;
        }
        var (g, why) = LandingG(flight, touchdown);
        return figures with { Touchdown = touchdown.Judged(g, type, why) };
    }

    private ((string Flight, DateTimeOffset At, double? PeakG, long? Rows) Of, double? G, string? Reason)? _landingG;

    /// <summary>
    /// The G by the rule of the debrief and the logbook: not told after a gap, a raised sim rate or slew on the approach. It reads the
    /// whole track, so it is worked out once per landing.
    /// </summary>
    private (double? G, string? Reason) LandingG(StoredFlight flight, TouchdownView touchdown)
    {
        // What spoils a landing can still come until a sample is later than the 2 s after the contact.
        var over = _figures?.Profile().Points is [.., var newest] && newest.At > touchdown.At.AddSeconds(2);
        var of = (flight.Id, touchdown.At, touchdown.PeakG, over ? (long?)null : flight.NextSampleSeq);
        if (_landingG is { } held && held.Of == of) return (held.G, held.Reason);
        try
        {
            var store = _recorder.Store;
            var g = FlightMetrics.From(flight, [.. store.LoadTrack(flight.Id), .. _recorder.Unsaved],
                [.. store.LoadEvents(flight.Id), .. _recorder.UnsavedEvents], null).First(m => m.Key == "landing.g");
            _landingG = (of, g.Value, g.Reason);
            return (g.Value, g.Reason);
        }
        catch (StoreException)
        {
            return (null, Reasons.Unreadable);
        }
    }

    private FlightView View(StoredFlight flight, DateTimeOffset now)
    {
        var entries = new List<StageEntry>();
        StageRow? before = null;
        foreach (var row in flight.Stages.Standing())
        {
            // With the descent between them gone, it is one cruise or one climb.
            var goesOn = row.Stage is FlightStage.Cruise or FlightStage.Climb && before?.Stage == row.Stage;
            before = row;
            if (goesOn) continue;
            if (row.Stage is not { } stage) continue;
            var repeat = entries.RemoveAll(e => e.Id == stage) > 0;
            entries.Add(new(stage, stage is FlightStage.Cruise or FlightStage.Descent ? TopAt(flight, stage) : row.At, repeat));
        }
        var figures = _figures ?? FlightFigures.Unreadable;
        var interruption = flight.Status == FlightStatus.Interrupted ? Interrupted(flight, now) : null;
        var emergency = EmergencyOf(flight, now);
        var quiet = emergency is not null || flight is { Status: FlightStatus.Open, Active: true } && RaisesNothing(now);
        var view = new FlightView(flight.Id, flight.Status, flight.StartedAt, flight.EndedAt, entries, interruption,
            Judged(figures.View(flight), flight), figures.Profile(), flight.Active, StartOf(flight.Start), flight.Id == _doneId && !IsOver(flight))
        {
            AllOver = IsOver(flight),
            Values = ValuesOf(flight),
            Flow = flight.Start is { } s ? Flow(s) : [],
            BookingStanding = StandingNow(flight, now), PlanGone = PlanGoneNow(flight), CanCancel = CanCancel(StateAt(now)), AtGate = AtGateNow(StateAt(now)),
            DisconnectsOnNext = ToDisconnect(_link) is not null,
            Report = ReportViewOf(now), ReportValue = flight.State.Report,
            Quiet = quiet, AfterRejected = quiet && AfterRejected(now), AfterEmergency = quiet && AfterEmergency(now), StaysOpen = StaysOpenLine(flight), EndQuestion = EndQuestionOf(flight), StartedAgainAt = StartedAgainAt(flight),
            Emergency = emergency,
            Alerts = Alerts.View(quiet, all: emergency is not null),
            Messages = _messages.View(),
            OffSince = _off.View(quiet),
            Altimeter = _altimeter,
            Ground = GroundOf(flight, now)?.Now is { } part ? part with { Way = part.Part == GroundPart.TaxiOut ? flight.State.Way?.Shown : null, Runway = _runwayAhead.Shown?.Name } : null, Rejected = GroundOf(flight, now)?.Rejected,
            Rejections = RejectionsOf(flight), GoArounds = GoArounds(flight),
            AirportPlace = PlaceView(flight, now), KeptPlaces = KeptPlaces(flight),
            Atc = AtcView(now),
            CanStepAway = MayLeave(now),
            Away = AwayViewOf(flight, quiet, now),
            SteppedAway = AwayOf(flight) is { Unasked: false, BackAt: null },
            Aways = flight.State.Aways is { Count: > 0 } aways ? aways : null,
            Twin = TwinOf(flight.Id),
            AircraftProfile = flight is { Status: FlightStatus.Open, State.Pick: { Airframe: { } id } pick } ? pick.ProfileName ?? id : null,
        };
        view = view with { Weather = WeatherOf(flight, now), GoingAsk = GoingAskNow(flight, quiet, now), HungAsk = HungAskNow(flight, now), TrackerGone = TrackerGoneNow(flight, quiet) };
        if (Plan is { } plan) view = WithPlan(view, plan, flight, now);
        view = view with { EndOpen = RecordingOver(flight) && (view.Report is not null || view.Asks.Any(a => a.Id == AskIds.Shown(AskId.TrackerComplete) && a.State is "current" or "waiting")) };
        view = view with { Weather = Fuller(view, flight, now) };
        var (brief, warning) = BriefView(view, flight, Plan, now);
        return WithStarts(view with { Brief = brief, Warning = warning, Sector = SectorOf(flight, now) }, flight);
    }

    /// <summary>Only while the sim is read: a silent one may have moved the aircraft on.</summary>
    private GroundState? GroundOf(StoredFlight flight, DateTimeOffset now) =>
        flight.Status == FlightStatus.Open && StateAt(now) is SimState.Running or SimState.Paused
            && flight.State.Detector.Ground is { } ground && ground.Stage == _detector?.Stage ? ground : null;

    internal static StartView? StartOf(StartInfo? s) => s is null ? null : new(s.Scenario, s.From, s.To, s.At);

    private InterruptionView Interrupted(StoredFlight flight, DateTimeOffset now)
    {
        var question = Question(flight);
        // Segment 0 is what was recorded before the interruption, or confirmed since.
        var before = flight.Stages.Where(s => s.Segment == 0).ToList();
        var (offBlocks, _, landed, _) = FlightFigures.Times(before);
        return new(flight.InterruptionCause ?? InterruptionCause.CoreRestart, question.At, question.RecordingSince,
            ConfirmedStage(flight), flight.ResumeRequestedAt is not null, question.OnEnd, question.KeptSince,
            question.KeptFlights, question.DroppedSince, _figures?.LastSeen, question.ResumeWaits, question.ResumeSplits,
            offBlocks, landed, before.FirstOrDefault(s => s.Stage is not null)?.Stage) { Elsewhere = ElsewhereNow(flight), HeldUntil = HeldUntil(flight, now) };
    }

    private ShownQuestion Question(StoredFlight flight)
    {
        var kept = flight.State.Kept;
        var effect = kept.Count > 0 ? EndEffect.NewFlight
            : flight.State.RecordingSince is not null ? EndEffect.Dropped : EndEffect.Nothing;
        return new(flight.InterruptedAt ?? flight.StartedAt, effect, flight.State.RecordingSince,
            kept.Count > 0 ? kept[0].FirstAt : null, kept.Count, flight.State.DroppedSince,
            !ResumeCompletes(flight) && ResumeMustWait,
            flight.State.LandedSegment is { } landed && kept.Any(k => k.Segment > landed));
    }

    /// <summary>Resume would complete the flight, with nothing more to wait for.</summary>
    private bool ResumeCompletes(StoredFlight flight) =>
        flight.State.LandedSegment is not null || (!IsElsewhere(flight, flight.State.Segment) && (_detector?.Stage == FlightStage.OnStand || flight.State.Stopped));

    /// <summary>Only a reading that fits lets it go on: after a load the last one is of the flight before.</summary>
    private bool ResumeMustWait => NoSimFlight || _fits != true;

    /// <summary>Without a flight in the sim there is nothing to carry on with yet.</summary>
    private bool NoSimFlight => !_connected || _sample is null || !_presence.IsUsable(_sample);

    /// <summary>For the page alone, so what the pilot's own file reads counts too.</summary>
    private static bool? ShownAutopilot(SimSample? s) => s?.PilotsFile.AutopilotMaster == true ? true : s?.AutopilotMaster ?? s?.PilotsFile.AutopilotMaster;

    /// <summary>The sim's time now, as far ahead as it was last read. Without the sim, without data and in its menu only for the flight it was read in: a later one knows nothing of it.</summary>
    private ValueView? SimTimeAt(SimState state, DateTimeOffset now)
    {
        if (_simClock is not { } clock) return null;
        var current = _connected && clock.At == _lastSampleAt;
        if (!current && !(_flight is { } flight && flight.Id != _doneId && clock.At >= flight.StartedAt)) return null;
        var ticks = now.UtcTicks + clock.Ahead.Ticks;
        if (ticks < DateTimeOffset.MinValue.Ticks || ticks > DateTimeOffset.MaxValue.Ticks) return null;
        // Read from a clock that stands, as in a pause, it is no longer the sim's own.
        var stood = clock.Ahead - (clock.Read - clock.At) > _rules.NoDataAfter;
        return new(new DateTimeOffset(ticks, TimeSpan.Zero), current && !stood && state == SimState.Running ? ValueState.Ok : ValueState.Stale, clock.At, null);
    }

    private IReadOnlyDictionary<string, ValueView> Values(SimState state, DateTimeOffset now)
    {
        ValueView View(object? value)
        {
            if (state == SimState.Off) return new(null, ValueState.Unavailable, null, "simOff");
            if (value is null) return new(null, ValueState.Unavailable, _lastSampleAt, "notReported");
            return new(value, state == SimState.Running ? ValueState.Ok : ValueState.Stale, _lastSampleAt, null);
        }
        ValueView Unread(string reason) => state == SimState.Off ? View(null) : new(null, ValueState.Unavailable, _lastSampleAt, reason);
        var s = _sample;
        // Out of range is not read: a replayed or odd value never reaches the page.
        var flaps = SimVariables.Within(SimField.FlapsIndex, s?.FlapsIndex) is { } f ? (int?)f : null;
        var names = _own.FlapNames(s);
        var flapName = names is not null && flaps < names.Count ? View(names[flaps.Value])
            : flaps is not null && names is null ? Unread("noNames") : View(null);
        var autopilot = ShownAutopilot(s) switch
        {
            true => View(true),
            false when _autopilotDriven => View(false),
            // A 0 from an aircraft that has not shown a 1 in this flight may just be a variable it never drives.
            false => Unread("notDriven"),
            null => View(null),
        };
        var values = new Dictionary<string, ValueView>
        {
            ["aircraft"] = View(s?.AircraftTitle),
            ["pressureAltitude"] = View(s?.PressureAltitudeFt),
            ["altitude"] = View(s?.AltitudeFt),
            ["heightAboveGround"] = View(s?.HeightAboveGroundFt),
            ["indicatedSpeed"] = View(s?.IndicatedSpeedKt),
            ["groundSpeed"] = View(s?.GroundSpeedKt),
            ["verticalSpeed"] = View(_verticalSpeeds.Count > 0 ? _verticalSpeeds.Average(v => v.Fpm) : null),
            ["heading"] = View(s?.HeadingMagneticDeg),
            ["windFrom"] = View(s?.WindFromDeg),
            ["windSpeed"] = View(s?.WindSpeedKt),
            ["temperature"] = View(s?.TemperatureC),
            ["fuel"] = View(s?.FuelKg),
            ["enginesRunning"] = View(s is null ? null : StageDetector.EnginesRunning(s, _enginesRead)),
            ["mach"] = View(SimVariables.Within(SimField.Mach, s?.Mach)),
            ["flaps"] = View(flaps),
            ["flapPositions"] = View(SimVariables.Within(SimField.FlapPositions, s?.FlapPositions) is { } p ? (int?)p : null),
            ["flapName"] = flapName,
            ["autopilot"] = autopilot,
            ["pitchDeg"] = View(s?.PitchDeg),
            ["simTime"] = SimTimeAt(state, now) ?? View(null),
        };
        // Told only while it is so: there is nothing to say of a sim that runs as it should.
        if (s?.Slew == true) values["slew"] = View(true);
        if (s?.SimRate is > 0 and not 1 and var rate) values["simRate"] = View(rate);
        return values;
    }
}
