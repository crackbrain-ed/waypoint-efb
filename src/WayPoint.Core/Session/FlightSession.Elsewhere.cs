using WayPoint.Core.Airports;
using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>Going back, or to another airport than booked: noticed in the air and asked. It changes what is shown and nothing else.</summary>
public sealed partial class FlightSession
{
    private readonly TurnWatch _turn = new();
    /// <summary>The airports beside the question change no faster than they can be read and pressed.</summary>
    internal static readonly TimeSpan OfferedFor = TimeSpan.FromSeconds(30);
    private DateTimeOffset _offeredAt;

    private double? DepartureFt => _departureAltitudeFt ?? Plan?.Picked?.Origin.ElevationFt;

    private void LookAtTurn(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || _elsewhereNow || LoadedSample(now) is not { } sample)
        {
            _turn.Forget();
            return;
        }
        var going = flight.State.Going;
        // The landing answers it.
        if (sample.OnGround == true && going?.Open is not null) KeepGoing(flight, going = going with { Open = null }, now);
        var longer = _turn.Look(_pause == 0 ? sample : null, now);
        if (Plan?.Picked is not { } plan || !longer && sample.OnGround != true) return;
        if (going?.To is { } to)
        {
            FollowGoing(flight, going, to, plan, sample, now);
            return;
        }
        if (going?.Open is { } open)
        {
            if (open.Kind == GoingKind.Back ? PlaceOf(plan, open.Airport) is { } asked && _turn.Leaves(asked) : _turn.GoesOn(plan, sample, open.OnTheWay))
                KeepGoing(flight, going with { Open = null }, now);
            else if (open.Kind == GoingKind.Elsewhere) OfferAnew(flight, going, open);
            return;
        }
        if (going is { Refused: { } refused, RefusedToo: null })
        {
            if (PlaceOf(plan, refused) is { } place && !_turn.Leaves(place)) return;
            KeepGoing(flight, going = going with { Refused = null }, now);
        }
        if (going is { Asked: > 1 } or { Asked: 1, Again: false } || RaisesNothing(now) || !TurnWatch.High(sample, DepartureFt)) return;
        if (_turn.Instead(plan, sample, _detector?.Stage, Around, AirportAt) is not var (back, icao)) return;
        var likeliest = back ? null : _turn.Ahead(plan, Around, AirportAt);
        // After a no: only off the way to the booked destination, and to one that did not stand there then.
        if (!back && going?.RefusedToo is { } offered && (_turn.OnTheWay(plan) != false || offered.Contains(likeliest is [var first, ..] ? first : icao))) return;
        var asks = back ? new GoingAsked(GoingKind.Back, icao, now)
            : new(GoingKind.Elsewhere, icao, now) { Ahead = likeliest, OnTheWay = _turn.OnTheWay(plan) == true };
        _offeredAt = now;
        KeepGoing(flight, new((going?.Asked ?? 0) + 1, asks), now);

        IEnumerable<Airport> Around(double nm) => Directory is { } list ? list.Near(sample.Latitude!.Value, sample.Longitude!.Value, nm).Select(list.Find).OfType<Airport>() : [];

        void OfferAnew(StoredFlight flight, GoingRecord going, GoingAsked open)
        {
            // Once it has turned away from the booked destination, turning there again is going on.
            // One kept without its airports does not say how it was asked: as on the way it stays.
            var next = open with { OnTheWay = (open.OnTheWay || open.Ahead is null) && _turn.OnTheWay(plan) != false };
            // The same airports keep their places.
            if (now - _offeredAt >= OfferedFor && _turn.Ahead(plan, Around, AirportAt) is { } ahead && !ahead.ToHashSet().SetEquals(open.Offered))
            {
                next = next with { Ahead = ahead, Before = [.. (open.Before ?? []).Union(open.Offered).Except(ahead)] };
                _offeredAt = now;
            }
            if (next != open) KeepGoing(flight, going with { Open = next }, now);
        }
    }

    /// <summary>The departure lies where the plan has it, which the list may not know.</summary>
    private (double Lat, double Lon)? PlaceOf(PlanSummary plan, string icao) =>
        icao == plan.Origin.Icao && plan.Origin is { Lat: { } lat, Lon: { } lon } ? (lat, lon) : AirportAt(icao);

    private (PlanSummary Plan, GoingTo To, double? Lat, double? Lon, PlanSummary Made)? _flownPlan;

    /// <summary>The plan with the airport the pilot said as its destination, straight from the aircraft, and no value planned for the booked one.</summary>
    /// <remarks>Only for what is shown and told: what is filed, booked, pressed or judged goes by the plan itself.</remarks>
    internal PlanSummary? PlanFlown
    {
        get
        {
            if (Plan?.Picked is not { } plan || _flight?.State.Going?.To is not { } to) return Plan?.Picked;
            var (lat, lon) = (_sample?.Latitude, _sample?.Longitude);
            if (_flownPlan is { } held && ReferenceEquals(held.Plan, plan) && held.To == to && (held.Lat, held.Lon) == (lat, lon)) return held.Made;
            var there = PlaceOf(plan, to.Airport);
            var made = plan with
            {
                RequestId = $"{plan.RequestId}:{to.Airport}",
                Destination = new(to.Airport, there?.Lat, there?.Lon) { Name = Directory?.Find(to.Airport)?.Name, ElevationFt = to.Kind == GoingKind.Back ? DepartureFt : null },
                DestinationRunway = null, DestinationZone = null, Alternate = null, Fuel = PlanFuel.None, Times = plan.Times with { EstOn = null, EstIn = null },
                Fixes = there is { } end ? [new(plan.Origin.Icao, lat ?? end.Lat, lon ?? end.Lon, null, null, null), new(to.Airport, end.Lat, end.Lon, null, null, null)] : [],
            };
            _flownPlan = (plan, to, lat, lon, made);
            return made;
        }
    }

    private bool GoesElsewhere => _flight?.State.Going?.To is not null;

    private GoingToView? GoingToNow(StoredFlight flight, PlanSummary? plan) =>
        flight.State.Going?.To is { } to && (plan?.Destination.Icao ?? flight.Start?.To) is { } booked
            ? new(to.Kind, to.Airport, Directory?.Find(to.Airport)?.Name ?? (to.Airport == plan?.Origin.Icao ? plan.Origin.Name : null), booked, to.SeenAt, to.SaidAt, to.Stage) : null;

    /// <summary>What the pilot says of the way. It changes what is shown, and nothing that is filed, booked, sent or pressed.</summary>
    /// <param name="at">Which question a yes or a no answers.</param>
    public CommandResult PressGoing(string id, GoingPress press, string? airport, DateTimeOffset? at, DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || flight.Id != id) return CommandResult.NoFlight;
        if (Plan?.Picked is not { } plan || LoadedSample(now) is not { OnGround: false }) return CommandResult.GoingOver;
        var going = flight.State.Going ?? new();
        // One that is no longer shown is over: an old screen answers nothing low or in the quiet.
        var asked = going.Open is { } open && open.At == at && airport is not null
            && (press == GoingPress.Yes && open.Kind == GoingKind.Elsewhere && open.Offered.Concat(open.Before ?? []).Contains(airport) || open.Airport == airport)
            && GoingAskNow(flight, flight.Active && RaisesNothing(now), now) is not null ? open : null;
        switch (press)
        {
            case GoingPress.Yes when asked is not null:
                return Said(asked.Kind, airport!, asked.At, asked.Kind == GoingKind.Back || PlaceOf(plan, airport!) is { } to && _turn.Nears(to));
            // The same press again, or from another device.
            case GoingPress.Yes when airport is not null && going.To?.Airport == airport && going.To.SeenAt == at:
            case GoingPress.No or GoingPress.Undo when airport is not null && going is { To: null, Open: null } && going.Refused == airport:
                return CommandResult.Ok;
            case GoingPress.No when asked is not null:
            case GoingPress.Undo when going.To is { } said && said.Airport == airport:
                return Keep(going with { Open = null, To = null, Refused = airport, RefusedToo = asked is { Kind: GoingKind.Elsewhere } ? asked.Offered : null, Again = going.Asked < 2 });
            case GoingPress.Other when airport == plan.Destination.Icao:
                return Keep(going with { Open = null, To = null, Refused = going.To?.Airport ?? going.Open?.Airport, RefusedToo = null, Again = false });
            case GoingPress.Other:
                if (!AirportDirectory.IsCode(airport) || PlaceOf(plan, airport!) is null) return CommandResult.BadCode;
                if (going.To?.Airport == airport) return CommandResult.Ok;
                return Said(airport == plan.Origin.Icao ? GoingKind.Back : GoingKind.Elsewhere, airport!, going.Open is { } seen && (seen.Airport == airport || seen.Offered.Contains(airport!)) ? seen.At : null, false);
            default: return CommandResult.GoingOver;
        }

        CommandResult Said(GoingKind kind, string to, DateTimeOffset? seen, bool neared) =>
            Keep(going with { Open = null, Refused = null, RefusedToo = null, To = new(kind, to, seen, now, neared) { Stage = LegNow(flight) } });

        CommandResult Keep(GoingRecord next)
        {
            var before = flight.State.Going;
            if (KeepGoing(flight, next, now)) return CommandResult.Ok;
            flight.State.Going = before;
            LookAtAtc(now);
            return CommandResult.StoreUnavailable;
        }
    }

    private FlightStage? LegNow(StoredFlight flight)
    {
        if (_detector?.Stage is not FlightStage.Climb and var stage) return stage;
        var told = flight.Stages.Standing().Where(r => r.Segment == 0).Select(r => r.Stage).ToHashSet();
        return told.Contains(FlightStage.Descent) || told.Contains(FlightStage.Approach) ? FlightStage.Descent : told.Contains(FlightStage.Cruise) ? FlightStage.Cruise : FlightStage.Climb;
    }

    /// <summary>Flown on to the booked destination after all, or landed at a third airport: what was said is over.</summary>
    private void FollowGoing(StoredFlight flight, GoingRecord going, GoingTo to, PlanSummary plan, SimSample sample, DateTimeOffset now)
    {
        if (PlaceOf(plan, to.Airport) is not { } there || sample is not { Latitude: { } lat, Longitude: { } lon }) return;
        var nm = Geo.DistanceNm(lat, lon, there.Lat, there.Lon);
        if (sample.OnGround == true ? nm > InsightsRules.ArrivedNm
            : to.Neared && nm > TurnWatch.KeptWithinNm && plan.Destination is { Lat: { } toLat, Lon: { } toLon } && _turn.Leaves(there) && _turn.Nears((toLat, toLon)))
            KeepGoing(flight, going with { To = null }, now);
        else if (!to.Neared && _turn.Nears(there)) KeepGoing(flight, going with { To = to with { Neared = true } }, now);
    }

    /// <summary>Also while it is not shown.</summary>
    internal GoingAsked? OpenGoing => _flight?.State.Going?.Open;

    /// <summary>Written at once, so that a restart asks nothing twice.</summary>
    private bool KeepGoing(StoredFlight flight, GoingRecord going, DateTimeOffset now)
    {
        flight.State.Going = going;
        _recorder.Touch();
        var kept = _recorder.Flush(now);
        LookAtAtc(now);
        return kept;
    }

    private GoingAskView? GoingAskNow(StoredFlight flight, bool quiet, DateTimeOffset now) =>
        flight is { Status: FlightStatus.Open, State.Going.Open: { } open } && !quiet && TurnWatch.High(LoadedSample(now), DepartureFt)
            ? new(open.Kind, open.Airport, Directory?.Find(open.Airport)?.Name, open.At,
                open.Kind == GoingKind.Back ? [GoingPress.Yes, GoingPress.No] : open.Offered.Count == 0 ? [GoingPress.Other, GoingPress.No] : [GoingPress.Yes, GoingPress.Other, GoingPress.No],
                open.Kind == GoingKind.Back ? null : [.. open.Offered.Select(a => new GoingAirport(a, Directory?.Find(a)?.Name))])
            { AllAhead = open.Kind == GoingKind.Elsewhere && open.Offered.Count > 0 && open.Offered.All(a => AirportAt(a) is { } place && _turn.LiesAhead(place) == true) } : null;
}
