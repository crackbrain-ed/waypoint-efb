using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Session;

/// <summary>A read of the real world's weather that is due, and for which flight and plan.</summary>
public sealed record RealWeatherTicket(string FlightId, string RequestId, bool AtDescent, IReadOnlyList<string> Airports);

/// <summary>The flight brief, the arrival brief, the warning ahead and the flight summary, and what is kept of them.</summary>
public sealed partial class FlightSession
{
    /// <summary>A read that failed is tried again after this, and so often.</summary>
    private static readonly TimeSpan ReadAgain = TimeSpan.FromMinutes(5);
    private const int MostTries = 3;
    /// <summary>One that was a change of level doesn't count, but there is an end to the reads of one plan.</summary>
    private const int MostDescents = 2, MostDescentsRead = 4;
    private static readonly TimeSpan KeepAgain = TimeSpan.FromMinutes(1);
    /// <summary>Without a height this long before the landing is the approach.</summary>
    private static readonly TimeSpan NearLanding = TimeSpan.FromMinutes(10);
    /// <summary>Below this height over the ground the arrival brief stands still.</summary>
    private const double StillBelowFt = 1000;
    /// <summary>A report older than this at the landing is of another hour.</summary>
    private static readonly TimeSpan OfTheLanding = TimeSpan.FromHours(2);

    private sealed class WeatherReads
    {
        public RealWeatherRead? Read;
        public (bool AtDescent, int Descents, int DescentsRead, int Tries, DateTimeOffset Last, bool Over) Reading;
    }

    /// <summary>All of it belongs to one flight; another starts with none.</summary>
    private sealed class BriefState(string flightId)
    {
        public string FlightId { get; } = flightId;
        public string? RequestId;
        /// <summary>The airport flown to instead of the booked one; null for that.</summary>
        public string? Toward;
        /// <summary>What was read for each airport of this plan, so that going to and fro between two asks nothing anew.</summary>
        public readonly Dictionary<string, WeatherReads> Reads = [];
        public string? ReadsOf;
        public WeatherReads Now = new();
        public ref RealWeatherRead? Read => ref Now.Read;
        public ref (bool AtDescent, int Descents, int DescentsRead, int Tries, DateTimeOffset Last, bool Over) Reading => ref Now.Reading;
        /// <summary><see cref="RouteOf"/>'s last answer.</summary>
        public (DateTimeOffset? TakeOff, IReadOnlyList<RouteWarning>? Warnings)? Route;
        /// <summary>The warnings read that lie on the route, those over with them; as stretches of it; and <see cref="PlannedOn"/>'s last answer.</summary>
        public IReadOnlyList<AreaWarning> Touching = [];
        public IReadOnlyList<LyingWarning> Lying = [];
        public (int Count, DateTimeOffset? TakeOff, IReadOnlyList<RouteWarning>? Planned)? Holding;
        /// <summary>The last arrival brief, and the report its wind came from.</summary>
        public BriefView? Arrival;
        public (AirportWeatherView Weather, BriefRunway? Runway)? Wind;
        /// <summary>The last report of the arrival read before the landing.</summary>
        public AirportWeatherView? LastReport;
        /// <summary>See <see cref="BriefingRecord.RoughUnplacedOn"/>; here until it is kept.</summary>
        public string? RoughUnplacedOn;
        /// <summary>See <see cref="BriefingRecord.RoughToldOn"/>; here until it is kept.</summary>
        public string? RoughToldOn;
        public BriefingRecord Kept = new();
        public bool KeptRead;
        /// <summary>When keeping it last failed.</summary>
        public DateTimeOffset? NotKept;
        public (BriefView? View, DateTimeOffset At, bool PlanUnread)? Summary;
        /// <summary>See <see cref="HeldLanding"/>.</summary>
        public (string RequestId, DateTimeOffset At)? Landing;
    }

    private BriefState? _brief;

    private BriefState BriefOf(StoredFlight flight)
    {
        if (_brief is not { } state || state.FlightId != flight.Id) _brief = state = new(flight.Id);
        // However it changed: by a press, by the way flown, or with another plan.
        if (PlanFlown is { } plan && plan.RequestId != state.RequestId) GoesTo(state, plan);
        return state;
    }

    /// <summary>Nothing told for the airport before is told for this one.</summary>
    private void GoesTo(BriefState state, PlanSummary plan)
    {
        if (state.ReadsOf != Plan!.Picked!.RequestId) state.Reads.Clear();
        if (!state.Reads.TryGetValue(plan.RequestId, out var reads)) state.Reads[plan.RequestId] = reads = new();
        (state.ReadsOf, state.RequestId, state.Toward, state.Now) = (Plan.Picked.RequestId, plan.RequestId, _flight?.State.Going?.To?.Airport, reads);
        (state.Arrival, state.Wind, state.Landing) = (null, null, null);
        if (state.LastReport?.Icao != plan.Destination.Icao) state.LastReport = null;
        LayWarnings(state, plan);
    }

    private static void LayWarnings(BriefState state, PlanSummary plan)
    {
        (state.Touching, state.Route, state.Holding) = (RouteWarnings.Touching(plan, state.Read?.Warnings ?? []), null, null);
        state.Lying = RouteWarnings.Lying(plan, state.Touching);
    }

    /// <summary>What is kept, without what was told for another airport than the one flown to.</summary>
    private static BriefingRecord KeptFor(BriefState state) => state.Kept.Airport == state.Toward ? state.Kept
        : state.Kept with { Airport = state.Toward, Storms = null, Report = null, AtLanding = null };

    private static bool Reached(StoredFlight flight, params FlightStage[] stages) => flight.Stages.Any(s => s.Stage is { } at && stages.Contains(at));

    /// <summary>Once when the plan is in, and at the top of descent, once more at another one after a change of level or a go-around; null in between. Only the destination's code is sent.</summary>
    public RealWeatherTicket? RealWeatherRequest(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || PlanFlown is not { } plan || HasLanded(flight) || KeptOut(ForecastId)) return null;
        var state = BriefOf(flight);
        var descent = flight.Stages.Descends();
        if (!descent)
        {
            if (state.Reading.AtDescent && flight.Stages.LevelChanged()) state.Reading.Descents--;
            state.Reading.AtDescent = false;
        }
        else if (state.Reading is { AtDescent: false, Descents: < MostDescents, DescentsRead: < MostDescentsRead })
            state.Reading = (true, state.Reading.Descents + 1, state.Reading.DescentsRead + 1, 0, default, false);
        if (state.Reading.Over || state.Reading.Tries >= MostTries || state.Reading.Tries > 0 && now - state.Reading.Last < ReadAgain) return null;
        // A code that can't be asked for leaves the warnings, which need none.
        return new(flight.Id, plan.RequestId, descent, RealWeatherRead.Code(plan.Destination.Icao) ? [plan.Destination.Icao] : []);
    }

    public void ApplyRealWeather(RealWeatherTicket ticket, RealWeatherRead read, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != ticket.FlightId || PlanFlown is not { } plan) return;
        var state = BriefOf(flight);
        // One for the airport gone to before counts there: gone to again it is not asked anew.
        if (!state.Reads.TryGetValue(ticket.RequestId, out var reads) || reads.Reading.AtDescent && !ticket.AtDescent) return;
        reads.Reading = reads.Reading with { Tries = reads.Reading.Tries + 1, Last = now, Over = read is { Forecasts: not null, AllWarnings: true } };
        // What could not be read this time stays as it was read before.
        reads.Read = reads.Read is not { } before ? read : new(
            read.Forecasts ?? before.Forecasts, read.AllWarnings || before.Warnings is null ? read.Warnings : before.Warnings,
            read.AllWarnings || before.AllWarnings, read.AllWarnings || before.Warnings is null ? read.At : before.At)
            { ForecastsAt = read.Forecasts is null ? before.ForecastsAt : read.ForecastsAt };
        if (ticket.RequestId != plan.RequestId) return;
        LayWarnings(state, plan);
        // Of this read itself: what it had is told also where the one before it stays. Kept at once, for a restart on the ground.
        if (read.Warnings is not { } told || !RoughTold(state, plan, RouteWarnings.On(plan, told, TakeOffOf(flight, plan, now)))) return;
        if (!_rowsUnread && KeptIsRead(flight, state)) Keep(flight, state, WithRough(state), now);
    }

    /// <summary>The take-off seen; before it the one to expect; not seen, by the off blocks that was; else the plan's. The gate, the cruise and what is kept all go by it.</summary>
    private static DateTimeOffset? TakeOffOf(StoredFlight flight, PlanSummary plan, DateTimeOffset now)
    {
        var seen = FlightFigures.Times(flight.Stages);
        return seen.TakeOff ?? PlanTimes.OnGround(plan, flight.Stages, now)?.TakeOff ?? seen.OffBlocks + (plan.Times.EstOff - plan.Times.EstOut) ?? plan.Times.EstOff;
    }

    /// <summary>All that were read, those over with them, at the time the aircraft is there; null when nothing can time them.</summary>
    private static IReadOnlyList<RouteWarning>? RouteOf(BriefState state, StoredFlight flight, PlanSummary plan, DateTimeOffset now)
    {
        if (state.Read?.Warnings is null) return null;
        var takeOff = TakeOffOf(flight, plan, now);
        if (state.Route is not { } made || made.TakeOff != takeOff) state.Route = made = (takeOff, RouteWarnings.On(plan, state.Touching, takeOff));
        return made.Warnings;
    }

    private static bool RoughTold(BriefState state, PlanSummary plan, IReadOnlyList<RouteWarning>? route)
    {
        var rough = (route ?? []).Where(w => w.Kind == "turbulence").ToLookup(w => w is { Near: not null, LevelTold: true });
        if (rough[false].Any()) state.RoughUnplacedOn = plan.RequestId;
        if (rough[true].Any()) state.RoughToldOn = plan.RequestId;
        return rough.Count > 0;
    }

    private static BriefingRecord WithRough(BriefState state) => KeptFor(state) with
    {
        RoughUnplacedOn = state.RoughUnplacedOn ?? state.Kept.RoughUnplacedOn, RoughToldOn = state.RoughToldOn ?? state.Kept.RoughToldOn,
    };

    private bool KeptIsRead(StoredFlight flight, BriefState state)
    {
        if (state.KeptRead) return true;
        try { state.Kept = _recorder.Store.LoadBriefing(flight.Id) ?? state.Kept; } catch (StoreException) { return false; }
        return state.KeptRead = true;
    }

    /// <summary>At the stand the brief goes with the clock: what it comes to tell is kept as well.</summary>
    private void KeepToldAtTheStand(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || _rowsUnread || PlanFlown is not { } plan || _detector?.Stage != FlightStage.Prepare && flight.Active) return;
        var state = BriefOf(flight);
        if (state.RequestId != plan.RequestId || state.Touching.Count == 0 || !RoughTold(state, plan, RouteOf(state, flight, plan, now)) || !KeptIsRead(flight, state)) return;
        Keep(flight, state, WithRough(state), now);
    }

    /// <summary>With every tick of a flight in the air: what the briefing said is kept with it, as values. Once at its landing: what was told for that.</summary>
    private void KeepBriefing(DateTimeOffset now)
    {
        KeepToldAtLanding(now);
        KeepToldAtTheStand(now);
        if (_flight is not { Status: FlightStatus.Open, Active: true } flight || _rowsUnread || PlanFlown is not { } plan
            || !Reached(flight, FlightStage.Climb, FlightStage.Cruise, FlightStage.Descent, FlightStage.Approach) || HasLanded(flight)) return;
        var state = BriefOf(flight);
        if (!KeptIsRead(flight, state)) return;
        var route = state.RequestId == plan.RequestId ? RouteOf(state, flight, plan, now) : null;
        RoughTold(state, plan, route);
        var kept = WithRough(state);
        if (state.Read?.Forecasts?.FirstOrDefault(f => f.Icao == plan.Destination.Icao) is { } forecast && ForecastDocument.At(forecast, HeldLanding(flight, plan, now) ?? now) is { } told)
            kept = kept with { Storms = told is { From: { } from, To: { } to } ? new(from, to) : null };
        // The time is the aircraft's own in the warned stretch, not the plan's.
        if (LoadedSample(now) is { } sample && PlanRoute.Along(plan, sample.Latitude, sample.Longitude) is { } nm
            && route?.FirstOrDefault(w => w is { Kind: "turbulence", Near: not null, LevelTold: true } && nm >= w.FromNm - RouteWarnings.EdgeNm && nm <= w.ToNm + RouteWarnings.EdgeNm) is { } rough)
        {
            var minute = new DateTimeOffset(now.UtcTicks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute, TimeSpan.Zero);
            // The first stretch is the one that is told of: a second does not take its place.
            if (kept.Rough is null) kept = kept with { Rough = new(rough.Near!, minute, minute.AddMinutes(1)) { On = plan.RequestId, FromNm = rough.FromNm, ToNm = rough.ToNm } };
            else if (kept.Rough.Near == rough.Near) kept = kept with { Rough = Longer(kept.Rough, rough, plan.RequestId) with { To = minute.AddMinutes(1) } };
        }
        // Told far out, at a change of level: no word on the landing.
        if (flight.Stages.LevelChanged()) (state.LastReport, kept) = (null, kept with { Report = null });
        if (flight.Stages.Descends() && WeatherOf(flight, now)?.Arrival is { Given: true, Report: { } report } weather)
        {
            state.LastReport = weather;
            if (report.WeatherTold)
                kept = kept with
                {
                    Report = new(weather.Source!, weather.At ?? weather.ReadAt ?? now, WeatherCodes.Rain(report.Weather),
                        report.Weather.Any(c => c.Contains("TS", StringComparison.Ordinal)), report.GustKt),
                };
        }
        Keep(flight, state, kept, now);
    }

    /// <summary>The whole of what was told, where a later read has it longer. The miles of two plans are not the same.</summary>
    private static RoughStretch Longer(RoughStretch kept, RouteWarning told, string plan) => kept.On == plan
        ? kept with { FromNm = Math.Min(kept.FromNm ?? told.FromNm, told.FromNm), ToNm = Math.Max(kept.ToNm ?? told.ToNm, told.ToNm) }
        : kept with { On = null, FromNm = null, ToNm = null };

    private void Keep(StoredFlight flight, BriefState state, BriefingRecord kept, DateTimeOffset now)
    {
        if (kept == state.Kept || _recorder.Failed || now - state.NotKept < KeepAgain) return;
        try { _recorder.Store.SaveBriefing(flight.Id, kept); (state.Kept, state.NotKept) = (kept, null); }
        catch (StoreException e) { state.NotKept = now; _log?.Invoke($"What the briefing said could not be kept: {e.Code}"); }
    }

    /// <summary>Only by a wayPoint that was there before the landing: one started after it has not seen what was told.</summary>
    private void KeepToldAtLanding(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open or FlightStatus.Completed } flight || _rowsUnread || PlanFlown is not { } plan
            || BriefOf(flight) is not { KeptRead: true } state || KeptFor(state) is not { AtLanding: null } kept
            || flight.Stages.FirstOrDefault(s => s.Stage == FlightStage.TaxiIn) is not { } landed) return;
        Keep(flight, state, kept with { AtLanding = ToldFor(state, plan, landed.At ?? now, RouteOf(state, flight, plan, now) is not null) }, now);
    }

    private static ToldAtLanding ToldFor(BriefState state, PlanSummary plan, DateTimeOffset landing, bool placed)
    {
        var read = state.RequestId == plan.RequestId ? state.Read : null;
        var forecast = read?.Forecasts?.FirstOrDefault(f => f.Icao == plan.Destination.Icao);
        // A plan corrected on the way may have another destination. A report whose own time can't be placed is of no known hour. An ATIS that names no time is of when it was read online.
        var report = state.LastReport is { } last && last.Icao == plan.Destination.Icao
            && (last.At ?? (last.Source == "atis" ? last.ReadAt : null)) is { } made && landing - made <= OfTheLanding ? last : null;
        var runways = report is { Source: "atis", Text: { } said } ? AtisRunway.Read(said) : null;
        return new(landing, forecast is not null && ForecastDocument.At(forecast, landing) is not null,
            read is { AllWarnings: true } && placed && state.RoughUnplacedOn != plan.RequestId && state.Kept.RoughUnplacedOn != plan.RequestId)
        {
            Forecast = forecast is { Text: { } text } ? new(forecast.IssuedAt, read!.ForecastsAt, text) : null,
            Report = report is { Source: not "atis" } && ToldText.Cut(report.Text) is { } words ? new(report.At, report.ReadAt, words) : null,
            Atis = report is { Report: { } values } && runways is not null ? new(report.At, report.ReadAt, values.WeatherTold, values.ValuesOnly(), runways.Landing, runways.Departure) : null,
        };
    }


    /// <summary>The landing time the forecast is asked for, in the brief and in the weather. See <see cref="LandingForecast.Asked"/>.</summary>
    private DateTimeOffset? HeldLanding(StoredFlight flight, PlanSummary plan, DateTimeOffset now)
    {
        if (LandingTime(flight, plan, now) is not { } time) return null;
        var state = BriefOf(flight);
        var asked = LandingForecast.Asked(state.Landing is { } held && held.RequestId == plan.RequestId ? held.At : null, time);
        state.Landing = (plan.RequestId, asked);
        return asked;
    }

    /// <summary>Null once it is in the air, also before its stage says so.</summary>
    private LeavingTimes? BeforeTakeOff(StoredFlight flight, PlanSummary plan, DateTimeOffset now) =>
        _sample is { } sample && FlightPresence.InAir(sample) ? null : PlanTimes.OnGround(plan, flight.Stages, now);

    /// <summary>The landing is the one the forecast is asked for: the brief and the weather name the same.</summary>
    private LeavingTimes? ForBrief(StoredFlight flight, PlanSummary plan, DateTimeOffset now) =>
        BeforeTakeOff(flight, plan, now) is not { } times ? null : times.About ? times with { Landing = HeldLanding(flight, plan, now) } : times;

    /// <summary>The estimate, else the plan's time moved with the flight; null without both, and while the aircraft can't be seen to fly there.</summary>
    private DateTimeOffset? LandingTime(StoredFlight flight, PlanSummary plan, DateTimeOffset now) =>
        BeforeTakeOff(flight, plan, now)?.Landing is { } expected ? expected
        : _heading.NotThere ? null : PlaceOf(plan, _sample, now) is RoutePlace { LandingAbout: { } about } ? about
        : PlanTimes.LandingAfter(plan, FlightFigures.Times(flight.Stages).TakeOff, TopSeen(flight, FlightStage.Cruise), TopSeen(flight, FlightStage.Descent));

    /// <summary>Before its stage a top is only how far the level has gone so far.</summary>
    private DateTimeOffset? TopSeen(StoredFlight flight, FlightStage stage) =>
        flight.Stages.Standing().Any(s => s.Stage == stage) ? TopAt(flight, stage) : null;

    /// <summary>The box for this stage, and in cruise the warned stretch; both null where there is none.</summary>
    private (BriefView? Brief, WarningAheadView? Warning) BriefView(FlightView view, StoredFlight flight, PlanFlow? flow, DateTimeOffset now)
    {
        if (flight.Status == FlightStatus.Completed) return (SummaryOf(flight, now), null);
        if (flight.Status != FlightStatus.Open || flow?.Picked is null || PlanFlown is not { } plan) return default;
        var state = BriefOf(flight);
        var read = state.RequestId == plan.RequestId ? state.Read : null;
        var pickedAt = flow.Record?.PickedAt;
        switch (_detector?.Stage)
        {
            case null or FlightStage.Prepare:
                return flight.Active && _detector?.Stage is null ? default : (FlightBrief.Flight(plan, pickedAt, view.Weather?.Departure, read, ForBrief(flight, plan, now)), null);
            case FlightStage.Cruise:
                (state.Arrival, state.Wind) = (null, null);
                return (null, read is not null && !GoesElsewhere && PlannedOn(state, flight, plan, now) is { } route && PlanRoute.Along(plan, _sample?.Latitude, _sample?.Longitude) is { } nm ? FlightBrief.Ahead(route, nm) : null);
            case FlightStage.Descent or FlightStage.Approach:
                // Close to the ground nothing changes under the pilot's eyes; a height that can't be read holds the whole approach.
                // A box made before the first answer was in is no box to hold.
                if (state.Arrival is { } held && (read is not null || state.Reading.Tries >= MostTries)
                    && (_sample?.HeightAboveGroundFt is { } height ? _detector.Stage == FlightStage.Approach && height < StillBelowFt
                        : _detector.Stage == FlightStage.Approach || !_heading.NotThere && (LandingTime(flight, plan, now) ?? now) - now < NearLanding)) return (held, null);
                var runway = RunwayOf(view.Network?.Arrival, plan.DestinationRunway, landing: true);
                // A report that fails leaves the last line standing, with its time in the foot.
                if (view.Weather?.Arrival is { Report: not null, Given: true } weather) state.Wind = (weather, runway);
                return (state.Arrival = FlightBrief.Arriving(plan, pickedAt, HeldLanding(flight, plan, now) ?? now, state.Wind?.Weather, state.Wind?.Runway ?? runway, read, ofPlan: !GoesElsewhere), null);
            case FlightStage.TaxiIn:
                // Until it is off the runway; after that it does not come back.
                if (!(_sample?.GroundSpeedKt >= _stageRules.RollOutKt)) state.Arrival = null;
                return (state.Arrival, null);
            default: return default;
        }
    }

    /// <summary>The runway the ATIS names, the plan's where it names several; else the plan's.</summary>
    private static BriefRunway? RunwayOf(AirportNetworkView? airport, string? ofPlan, bool landing)
    {
        IReadOnlyList<string> told = airport?.Atis is { State: "online" } atis ? landing ? atis.Landing : atis.Departure : [];
        return RunwayOf(told, airport?.PlannedRunway ?? ofPlan);
    }

    private static BriefRunway? RunwayOf(IReadOnlyList<string> told, string? planned) =>
        told.Count > 0 ? new(planned is not null && told.Contains(planned) ? planned : told[0], true) : planned is null ? null : new(planned, false);

    /// <summary>Made from the same debrief as the debrief page and Insights, once; a failed read, and one without the plan that is there, is tried again later.</summary>
    private BriefView? SummaryOf(StoredFlight flight, DateTimeOffset now)
    {
        var state = BriefOf(flight);
        if (state.Summary is { } made && (made is { View: not null, PlanUnread: false } || _rowsUnread == made.PlanUnread && now - made.At < TimeSpan.FromMinutes(1))) return made.View;
        var view = Debrief(flight.Id, now).Debrief?.Summary;
        state.Summary = (view, now, _rowsUnread);
        return view;
    }
}
