using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.NetworkClient;

/// <summary>By when a pilot who is away is needed again: at the top of descent or at the first ATC ahead, whichever comes first. An estimate.</summary>
/// <param name="About">By the plan's times from where the aircraft is, else at the speed of now. The present moment when the pilot is needed already.</param>
/// <param name="By"><see cref="TopOfDescent"/> or <see cref="Atc"/>.</param>
/// <param name="Nm">Along the plan route, from the aircraft.</param>
/// <param name="MayBeEarlier">What comes before it is not all known: a stretch whose ATC can't be told, or a plan without a top of descent.</param>
public sealed record AwayBackBy(DateTimeOffset About, string By, double Nm, bool MayBeEarlier)
{
    public const string TopOfDescent = "topOfDescent", Atc = "atc";

    /// <summary>Where two readings differ the earlier one counts: a pilot who comes back early loses nothing.</summary>
    /// <param name="cruised">The flight has been in cruise. Before that the speed still grows, and a time by it would be too late.</param>
    /// <param name="atcAt">When <paramref name="atc"/> was worked out: its distances are from where the aircraft was then.</param>
    /// <returns>Null when neither the one nor the other is known.</returns>
    public static AwayBackBy? Of(PlanSummary? plan, SimSample? sample, FlightStage? stage, bool cruised, AtcAheadView? atc, DateTimeOffset? atcAt, DateTimeOffset now)
    {
        if (sample is null) return null;
        // The sim's time may run faster than the pilot's.
        var rate = Math.Max(1, sample.SimRate ?? 1);
        var place = plan is null ? null : PlanRoute.Place(plan, sample.Latitude, sample.Longitude, sample.GroundSpeedKt, now, rate) as RoutePlace;
        var past = place is { TodNm: null } && plan!.Fixes.Any(f => f.Ident == "TOD");
        if (stage is FlightStage.Descent or FlightStage.Approach || past) return new(now, TopOfDescent, 0, false);
        if (atc is { HereKnown: true, Here.Count: > 0 }) return new(now, Atc, 0, false);
        if (!cruised || !(sample.GroundSpeedKt >= PlanRoute.SlowKt)) return null;

        var flown = atcAt is { } at ? Math.Max(0, (now - at).TotalMinutes) * sample.GroundSpeedKt.Value / 60 * rate : 0;
        // Where it enters is known to 5 miles by the one and to the mile before the border by the other.
        double? first = atc is null ? null : atc.Next.Select(n => n.DistanceNm)
            .Concat(atc.Spans.Where(s => s.Kind == AtcSpan.Station).Select(s => (double?)s.FromNm)).Min();
        double? station = first is { } nm ? Math.Max(0, nm - flown) : null;
        var (by, ahead) = station is { } s1 && !(place?.TodNm <= s1) ? (Atc, station) : (TopOfDescent, place?.TodNm);
        if (ahead is not { } to) return null;
        var unknown = place?.TodNm is null || atc is null || atc.Spans.Count == 0
            || atc.Spans.Any(s => s.Kind == AtcSpan.Unknown && s.FromNm - flown < to);
        var minutes = plan is null ? PlanRoute.Minutes(to, sample.GroundSpeedKt, rate) : PlanRoute.MinutesAhead(plan, sample.Latitude, sample.Longitude, to, sample.GroundSpeedKt, rate);
        return new(now.AddMinutes(minutes!.Value), by, to, to > 0 && unknown);
    }
}
