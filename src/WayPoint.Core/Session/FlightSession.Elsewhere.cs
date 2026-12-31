using WayPoint.Core.Airports;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>Going back, or to another airport than booked: noticed in the air and asked. It changes what is shown and nothing else.</summary>
public sealed partial class FlightSession
{
    private readonly TurnWatch _turn = new();

    /// <summary>Of the departure, for the height above it.</summary>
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
        if (!_turn.Look(_pause == 0 ? sample : null, now) || Plan?.Picked is not { } plan) return;
        if (going?.Open is { } open)
        {
            if (PlaceOf(plan, open.Airport) is { } asked && _turn.Leaves(asked)) KeepGoing(flight, going with { Open = null }, now);
            return;
        }
        if (going?.Refused is { } refused)
        {
            if (PlaceOf(plan, refused) is { } place && !_turn.Leaves(place)) return;
            KeepGoing(flight, going = going with { Refused = null }, now);
        }
        if (going is { Asked: > 1 } or { Asked: 1, Again: false } || RaisesNothing(now) || !TurnWatch.High(sample, DepartureFt)) return;
        if (_turn.Instead(plan, sample, _detector?.Stage, Around, AirportAt) is not var (back, icao)) return;
        KeepGoing(flight, new((going?.Asked ?? 0) + 1, new(back ? GoingKind.Back : GoingKind.Elsewhere, icao, now)), now);

        IEnumerable<Airport> Around(double nm) => (Directory?.Near(sample.Latitude!.Value, sample.Longitude!.Value, nm) ?? []).Select(Directory!.Find).OfType<Airport>();
    }

    /// <summary>The departure lies where the plan has it, which the list may not know.</summary>
    private (double Lat, double Lon)? PlaceOf(PlanSummary plan, string icao) =>
        icao == plan.Origin.Icao && plan.Origin is { Lat: { } lat, Lon: { } lon } ? (lat, lon) : AirportAt(icao);

    /// <summary>Also while it is not shown.</summary>
    internal GoingAsked? OpenGoing => _flight?.State.Going?.Open;

    /// <summary>Written at once, so that a restart asks nothing twice.</summary>
    private bool KeepGoing(StoredFlight flight, GoingRecord going, DateTimeOffset now)
    {
        flight.State.Going = going;
        _recorder.Touch();
        return _recorder.Flush(now);
    }

    private GoingAskView? GoingAskNow(StoredFlight flight, bool quiet, DateTimeOffset now) =>
        flight is { Status: FlightStatus.Open, State.Going.Open: { } open } && !quiet && TurnWatch.High(LoadedSample(now), DepartureFt)
            ? new(open.Kind, open.Airport, Directory?.Find(open.Airport)?.Name, open.At,
                open.Kind == GoingKind.Back ? [GoingPress.Yes, GoingPress.No] : [GoingPress.Yes, GoingPress.Other, GoingPress.No]) : null;
}
