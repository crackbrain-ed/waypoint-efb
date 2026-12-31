using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>Kept in the file by its number: a new one goes to the end. The last two are only read, for older flights.</summary>
public enum EndKind
{
    Open, Interrupted, Arrived, Returned, Diverted, AwayFromAirport, EndedAt, NotKnown,
    NotFlown, StoppedInFlight, StoppedAfterLanding, EndedElsewhere, EndedIncomplete,
}

public enum SaidBy { WayPoint, Pilot, TrackerLog }

/// <summary>How a flight ended and where. Only <see cref="EndJudge"/> makes one.</summary>
/// <param name="Final">Nothing is left to ask about it.</param>
/// <param name="Airport">Null: away from any airport, or not known.</param>
/// <param name="FinalBy">Null while it is not final.</param>
/// <param name="LandedOn">The airport of the runway landed on. Null: not seen, or it fits no single one.</param>
public sealed record FlightEnd(EndKind Kind, bool Final, string? Airport, SaidBy KindBy, SaidBy? FinalBy, SaidBy? AirportBy, string? LandedOn);

/// <param name="Place">Null: nobody can place it.</param>
public sealed record EndAirport(string Code, (double Lat, double Lon)? Place);

/// <param name="Grounded">In the last reading.</param>
/// <param name="Near">The airports within <see cref="InsightsRules.ArrivedNm"/>, the flight's own two among them. Null: where the aircraft stands is not known.</param>
/// <param name="Listed">There is a list of airports: only then can one be away from all of them.</param>
/// <param name="LandedOn">As in <see cref="FlightEnd"/>, and within that distance too.</param>
/// <param name="To">Null for a flight without a destination.</param>
/// <param name="HasReport">It has an airline or a tracker.</param>
/// <param name="Doubted">Something leaves the report to the pilot, wherever the flight ended.</param>
/// <param name="Watched">wayPoint followed it from its Dispatch on.</param>
public sealed record EndFacts(bool TakeOffSeen, bool? Grounded, IReadOnlyList<(string Code, double Nm)>? Near, bool Listed, string? LandedOn,
    EndAirport? From, EndAirport? To, bool HasReport, bool Doubted, bool Watched);

/// <summary>The one place that says how a flight ended. Pure.</summary>
public static class EndJudge
{
    /// <summary>A stand nearer to a neighbour by less than this is still the destination's.</summary>
    private const double SameDistanceNm = 0.5;
    private const double ClearlyNearerNm = 1;

    /// <summary>The end of a flight that is parked. Null: it was never seen to fly, or it still does, and that is no end.</summary>
    public static FlightEnd? Parked(EndFacts f)
    {
        if (!f.TakeOffSeen || f.Grounded == false) return null;
        var airport = Airport(f);
        var kind = airport is null ? IsAway(f) ? EndKind.AwayFromAirport : EndKind.NotKnown
            : f.To is not { } to ? EndKind.EndedAt
            : airport == to.Code ? EndKind.Arrived
            : airport == f.From?.Code ? EndKind.Returned : EndKind.Diverted;
        var final = f.HasReport ? kind == EndKind.Arrived && AsPlanned(f) : !IsElsewhere(kind, f);
        return new(kind, final, airport, SaidBy.WayPoint, final ? SaidBy.WayPoint : null, airport is null ? null : SaidBy.WayPoint, f.LandedOn);
    }

    /// <summary>The end the pilot's "End this flight" gives. Null: nobody can say that it was not flown.</summary>
    public static FlightEnd? Stopped(EndFacts f)
    {
        if (!f.TakeOffSeen) return f.Watched ? By(EndKind.NotFlown, null) : null;
        return f.Grounded switch
        {
            true => By(EndKind.StoppedAfterLanding, Airport(f)),
            false => By(EndKind.StoppedInFlight, null),
            null => By(EndKind.NotKnown, null),
        };

        FlightEnd By(EndKind kind, string? airport) => new(kind, true, airport, SaidBy.Pilot, SaidBy.Pilot, airport is null ? null : SaidBy.WayPoint, f.LandedOn);
    }

    /// <summary>The pilot's "End this flight" on one that is parked elsewhere: it ended as it was judged.</summary>
    public static FlightEnd Confirmed(FlightEnd end) => end with { Final = true, FinalBy = SaidBy.Pilot };

    /// <summary>Parked elsewhere, it goes on until the pilot ends it: the aircraft may move again. Where that is not known, it may well have arrived.</summary>
    public static bool StaysOpen(FlightEnd? end) => end is { Final: false, Kind: EndKind.Returned or EndKind.Diverted or EndKind.AwayFromAirport };

    /// <summary>The parked place alone says that it ended at its destination: what the automatic end asks for.</summary>
    public static bool AsPlanned(EndFacts f) =>
        f is { TakeOffSeen: true, Grounded: true, Doubted: false } && AtDestination(f);

    /// <summary>The end for words and counts: as the pilot corrected it, else as it was judged. What acts goes by <see cref="SavedState.End"/>.</summary>
    public static FlightEnd? Told(StoredFlight flight) => flight.State is { Corrected: { Kind: { } kind, Airport: var airport } } state
        ? new(kind, true, airport, SaidBy.Pilot, SaidBy.Pilot, airport is null ? null : SaidBy.Pilot, state.End?.LandedOn) : flight.State.End;

    /// <summary>The end where it is not the planned one, or was stopped before it. Null: it ended as planned, nobody can say, or an older version ended it.</summary>
    public static FlightEnd? NotAsPlanned(FlightEnd? end) =>
        end is { Kind: EndKind.Returned or EndKind.Diverted or EndKind.AwayFromAirport } || WasStopped(end) ? end : null;

    /// <summary>It flew, and was stopped before it was parked.</summary>
    public static bool WasStopped(FlightEnd? end) => end is { Kind: EndKind.StoppedInFlight or EndKind.StoppedAfterLanding };

    /// <summary>The pilot landed with it, as far as wayPoint knows.</summary>
    public static bool Landed(StoredFlight flight) => InLogbook(flight) && Told(flight)?.Kind != EndKind.StoppedInFlight;

    /// <summary>It has a debrief and a place in the logbook. The flight file asks the same of its rows: see <see cref="FlightStore.LoadCompleted"/>.</summary>
    public static bool InLogbook(StoredFlight flight) => flight.Status == FlightStatus.Completed || (flight.Status == FlightStatus.Incomplete && WasStopped(flight.State.End));

    /// <summary>What a stored flight says of its end. One an older version ended keeps its meaning.</summary>
    /// <param name="elsewhere">What the logbook's rule says of a flight without a judged end: see <see cref="LogbookFlight.Arrival"/>.</param>
    public static EndKind Of(StoredFlight flight, bool elsewhere) => (flight.Status, flight.State.End) switch
    {
        (FlightStatus.Open, _) => EndKind.Open,
        (FlightStatus.Interrupted, _) => EndKind.Interrupted,
        (_, { } end) => Enum.IsDefined(end.Kind) ? end.Kind : EndKind.NotKnown,
        (FlightStatus.Completed, _) => elsewhere ? EndKind.EndedElsewhere : EndKind.Arrived,
        _ => EndKind.EndedIncomplete,
    };

    /// <summary>A stand that fits the destination comes first: fields can share a runway under two codes. Else the runway landed on, then the nearest.</summary>
    private static string? Airport(EndFacts f)
    {
        if (f.Near is not { } near) return null;
        if (AtDestination(f)) return f.To!.Code;
        if (f.LandedOn is not null || !Placed(f)) return f.LandedOn;
        var nearest = near.OrderBy(a => a.Nm).Take(2).ToList();
        if (nearest.Count == 0 || (nearest.Count == 2 && nearest[1].Nm - nearest[0].Nm < ClearlyNearerNm)) return null;
        // A small field beside a far stand of the destination is no proof of a landing there.
        return nearest[0].Code != f.From?.Code && near.Any(a => a.Code == f.To?.Code && a.Nm <= PlanFlow.AtOriginNm) ? null : nearest[0].Code;
    }

    /// <summary>A destination that nobody can place may be that same airport under another code.</summary>
    private static bool IsElsewhere(EndKind kind, EndFacts f) =>
        kind is EndKind.Returned or EndKind.Diverted or EndKind.AwayFromAirport && f.To is { Place: not null };

    private static bool IsAway(EndFacts f) => f is { Near.Count: 0, Listed: true } && Placed(f);

    /// <summary>One of the flight's own two that nobody can place may be the nearest.</summary>
    private static bool Placed(EndFacts f) => f.From is not { Place: null } && f.To is not { Place: null };

    /// <summary>A stand far out at the destination and a landing at its neighbour look the same from here; the departure has to be clearly farther.</summary>
    private static bool AtDestination(EndFacts f)
    {
        if (f.To is not { } to || f.Near is not { } near || !Placed(f)) return false;
        foreach (var (code, off) in near)
            if (code == to.Code)
                return off <= PlanFlow.AtOriginNm && near.All(a => a.Code == code || a.Nm > off + (a.Code == f.From?.Code ? SameDistanceNm : -SameDistanceNm));
        return false;
    }
}
