using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Plans;

public sealed record NextFix(string Ident, double DistanceNm, double? Minutes);
public sealed record AheadFix(string Ident, double DistanceNm, double? Minutes, double? AltitudeFt);

/// <summary>Where the aircraft is on the plan route. Every figure here is worked out from the plan's fixes.</summary>
/// <param name="Next">Null where the aircraft flies towards none of the next two.</param>
public sealed record RoutePlace(
    NextFix? Next, string? LastIdent, double ToGoNm, double? ToGoMinutes, DateTimeOffset? LandingAbout,
    double? TodNm, double? TodMinutes, DateTimeOffset? TodAbout, double? TocNm, double? TocMinutes, DateTimeOffset? TocAbout,
    double? PlannedLevelFt, double? PlanFuelHereKg, IReadOnlyList<AheadFix> Upcoming);

public sealed record CantTellPlace(string CantTell);

/// <summary>The wind the plan expects at a fix, from true north.</summary>
/// <param name="Ident">TOC and TOD for the two tops.</param>
/// <param name="FromDeg">Null with <paramref name="Kt"/> where the plan gives no wind: only ever at the gate.</param>
public sealed record PlanWind(string Ident, double? FromDeg, double? Kt);

/// <summary>The part of the route being flown: from the aircraft to the next gate, in the miles of <see cref="PlanRoute.Planned"/>.</summary>
/// <param name="Gate">topOfClimb, topOfDescent or landing.</param>
/// <param name="Winds">At the next few waypoints the plan gives a wind for, then at the gate.</param>
/// <param name="More">How many waypoints before the gate are not among them.</param>
public sealed record RouteStretch(string Gate, double FromNm, double ToNm, IReadOnlyList<PlanWind> Winds, int More);

/// <param name="Nm">How far ahead of the aircraft along the route.</param>
public sealed record RoutePoint(double Lat, double Lon, double Nm);

public static class PlanRoute
{
    private const double OffRouteNm = 50;
    private const double AtAirportNm = 1;
    public const double SlowKt = 50;
    private const double StepNm = 5;
    private const int UpcomingFixes = 3;
    private const double LevelNm = 5;

    public const string NoRoute = "The plan has no route to place the aircraft on.";
    public const string NoPosition = "The aircraft doesn't report its position.";
    public const string OffRoute = "The aircraft is more than 50 NM from the planned route.";

    /// <summary>So many miles in the pilot's minutes: the ground speed is in the sim's own time, which may run faster or slower. Null when too slow to tell.</summary>
    /// <param name="simRate">One that is not read, or none a sim runs at, counts as 1.</param>
    public static double? Minutes(double nm, double? groundSpeedKt, double? simRate) =>
        groundSpeedKt is { } gs && gs >= SlowKt ? nm / gs * 60 / Faster(simRate) : null;

    private static double Faster(double? simRate) => simRate is > 0 and var rate ? rate : 1;

    /// <summary>The pilot's minutes to so many miles ahead on the route: the plan's from here to there, so what was gained or lost is in them. Null when too slow to tell.</summary>
    /// <param name="takeOffKt">The ground speed this flight took off at, near the one it lands at. Null when not known: past the top of descent the speed of now counts.</param>
    public static double? MinutesAhead(PlanSummary plan, double? lat, double? lon, double nm, double? groundSpeedKt, double? simRate, double? takeOffKt = null) =>
        Locate(plan, lat, lon) is Located at ? Timed(plan, at, groundSpeedKt, simRate, takeOffKt)(at.Here + nm) : Minutes(nm, groundSpeedKt, simRate);

    /// <summary>A plan that has no time for a place, or 0 for all of them, has the speed of now.</summary>
    private static Func<double, double?> Timed(PlanSummary plan, Located at, double? groundSpeedKt, double? simRate, double? takeOffKt)
    {
        var bySpeed = !plan.Fixes.Any(f => f.SecondsFromTakeOff > 0);
        var seconds = at.Fixes.Select(f => f.SecondsFromTakeOff).ToArray();
        // The navlog ends short of the runway; the plan's landing does not.
        if ((plan.Times.EstOn - plan.Times.EstOff)?.TotalSeconds is { } air && !(air < seconds.Max())) seconds[^1] = air;
        double? At(double along)
        {
            var i = Array.FindIndex(at.Along, 1, a => a >= along) is >= 0 and var end ? end : at.Along.Length - 1;
            var (from, length) = (at.Along[i - 1], at.Along[i] - at.Along[i - 1]);
            return length <= 0 ? seconds[i] : seconds[i - 1] + Math.Clamp((along - from) / length, 0, 1) * (seconds[i] - seconds[i - 1]);
        }
        double? ByPlan(double along) => Minutes(along - at.Here, groundSpeedKt, simRate) is not { } now ? null
            : !bySpeed && At(along) - At(at.Here) is >= 0 and var left ? left / 60 / Faster(simRate) : now;
        if (bySpeed || Top("TOD") is not { } top) return ByPlan;
        var past = at.Here >= top;
        if (takeOffKt is not { } slow) return past ? along => Minutes(along - at.Here, groundSpeedKt, simRate) : ByPlan;

        // Before the top its speed is the plan's, so a hold or a turn moves no time. A tiny leg to it says nothing of the speed.
        var start = at.Along.LastOrDefault(a => a <= top - LevelNm);
        var fast = past ? groundSpeedKt : (top - start) / (At(top) - At(start)) * 3600;
        if (fast is not (> SlowKt and < double.PositiveInfinity and var kt) || !past && top < LevelNm) return ByPlan;
        var (from, end, land) = (Math.Max(top, at.Here), at.Along[^1], Math.Min(slow, kt));
        // From there it slows down evenly in time: over the miles the square of the speed falls evenly.
        double Down(double nm) => nm * 120 / (kt + Math.Sqrt(kt * kt - (kt * kt - land * land) * nm / (end - from))) / Faster(simRate);
        return along => along <= from ? ByPlan(along) : ByPlan(from) + (end > from ? Down(Math.Min(along, end) - from) : 0);

        double? Top(string ident) => at.Fixes.FindIndex(f => f.Ident == ident) is >= 0 and var i ? at.Along[i] : null;
    }

    private static double Wrap(double degrees) => degrees - 360 * Math.Round(degrees / 360);

    /// <param name="Share">How much of the leg is flown.</param>
    private sealed record Located(List<PlanFix> Fixes, double[] Along, int Leg, double Share)
    {
        public double Here => Along[Leg] + Share * (Along[Leg + 1] - Along[Leg]);
    }

    /// <returns>A point every 5 nm, or every <paramref name="stepNm"/>, of the route still ahead, as a list of <see cref="RoutePoint"/>, or a <see cref="CantTellPlace"/>.</returns>
    public static object Remaining(PlanSummary plan, double lat, double lon, double stepNm = StepNm)
    {
        var located = Locate(plan, lat, lon);
        if (located is not Located at) return located;
        var (fixes, along) = (at.Fixes, at.Along);
        List<RoutePoint> points = [];
        for (var leg = at.Leg; leg + 1 < fixes.Count; leg++)
        {
            var (a, b, length) = (fixes[leg], fixes[leg + 1], along[leg + 1] - along[leg]);
            for (var nm = leg == at.Leg ? at.Share * length : 0; nm < length; nm += stepNm)
                points.Add(new(a.Lat + nm / length * (b.Lat - a.Lat), Wrap(a.Lon + nm / length * Wrap(b.Lon - a.Lon)), along[leg] + nm - at.Here));
        }
        points.Add(new(fixes[^1].Lat, fixes[^1].Lon, along[^1] - at.Here));
        return points;
    }

    /// <summary>The whole route, a point every 5 nm, with the plan's level and time there. Empty without one.</summary>
    /// <param name="NearIdent">The waypoint nearest to it; never an airport or the two tops, which name no place on a map.</param>
    public sealed record PlannedPoint(double Lat, double Lon, double Nm, double? AltitudeFt, double? SecondsFromTakeOff, string? NearIdent);

    public static IReadOnlyList<PlannedPoint> Planned(PlanSummary plan)
    {
        if (plan.Fixes.Count < 2) return [];
        var fixes = WithAirports(plan);
        var along = Geo.Along([.. fixes.Select(f => (f.Lat, f.Lon))]);
        var named = Enumerable.Range(0, fixes.Count).Where(i => fixes[i].Ident is not ("TOC" or "TOD") && fixes[i].Ident != plan.Origin.Icao && fixes[i].Ident != plan.Destination.Icao).ToList();
        string? Near(double nm) => named.Count == 0 ? null : fixes[named.MinBy(i => Math.Abs(along[i] - nm))].Ident;
        static double? Between(double? a, double? b, double share) => a + share * (b - a);
        List<PlannedPoint> points = [];
        for (var leg = 0; leg + 1 < fixes.Count; leg++)
        {
            var (a, b, length) = (fixes[leg], fixes[leg + 1], along[leg + 1] - along[leg]);
            for (var nm = 0d; nm < length; nm += StepNm)
            {
                var share = nm / length;
                points.Add(new(a.Lat + share * (b.Lat - a.Lat), Wrap(a.Lon + share * Wrap(b.Lon - a.Lon)), along[leg] + nm,
                    Between(a.AltitudeFt, b.AltitudeFt, share), Between(a.SecondsFromTakeOff, b.SecondsFromTakeOff, share), Near(along[leg] + nm)));
            }
        }
        points.Add(new(fixes[^1].Lat, fixes[^1].Lon, along[^1], fixes[^1].AltitudeFt, fixes[^1].SecondsFromTakeOff, Near(along[^1])));
        return points;
    }

    /// <summary>How far along the route the aircraft is, in the same miles as <see cref="Planned"/>; null when it can't be placed.</summary>
    public static double? Along(PlanSummary plan, double? lat, double? lon) => Locate(plan, lat, lon) is Located at ? at.Here : null;

    /// <summary>How much of the route is behind the aircraft, 0 to 1; null when it can't be placed.</summary>
    public static double? Share(PlanSummary plan, double? lat, double? lon) => Locate(plan, lat, lon) is Located at && at.Along[^1] > 0 ? at.Here / at.Along[^1] : null;

    /// <summary>How many fixes are named before the gate itself.</summary>
    private const int NextFixes = 3;

    /// <summary>
    /// To the top of climb in the climb, else to the top of descent. A top that is behind or not on the plan gives way to
    /// the next gate. Null when the aircraft can't be placed.
    /// </summary>
    public static RouteStretch? Stretch(PlanSummary plan, double? lat, double? lon, bool climbing)
    {
        if (Locate(plan, lat, lon) is not Located at) return null;
        var (fixes, along) = (at.Fixes, at.Along);
        int? Ahead(string ident) => fixes.FindIndex(f => f.Ident == ident) is >= 0 and var i && along[i] > at.Here ? i : null;
        var (gate, end) = climbing && Ahead("TOC") is { } toc ? ("topOfClimb", toc) : Ahead("TOD") is { } tod ? ("topOfDescent", tod) : ("landing", fixes.Count - 1);
        static bool Told(PlanFix f) => f is { WindFromDeg: not null, WindSpeedKt: not null };
        static PlanWind Wind(PlanFix f) => Told(f) ? new(f.Ident, f.WindFromDeg, f.WindSpeedKt) : new(f.Ident, null, null);
        // A top of climb still ahead in cruise is no gate of this stretch and no waypoint.
        var before = fixes.Take(end).Skip(at.Leg + 1).Where(f => f.Ident is not ("TOC" or "TOD")).ToList();
        var named = before.Where(Told).Take(NextFixes).ToList();
        return new(gate, at.Here, along[end], [.. named.Append(fixes[end]).Select(Wind)], before.Count - named.Count);
    }

    /// <summary>The navlog starts after take-off and need not reach the airport, so both airports end the route.</summary>
    internal static List<PlanFix> WithAirports(PlanSummary plan)
    {
        List<PlanFix> fixes = [.. plan.Fixes];
        if (plan.Origin is { Lat: { } oy, Lon: { } ox } && Geo.DistanceNm(oy, ox, fixes[0].Lat, fixes[0].Lon) > AtAirportNm)
            fixes.Insert(0, new(plan.Origin.Icao, oy, ox, null, 0, 0));
        if (plan.Destination is { Lat: { } dy, Lon: { } dx } && Geo.DistanceNm(dy, dx, fixes[^1].Lat, fixes[^1].Lon) > AtAirportNm)
            fixes.Add(new(plan.Destination.Icao, dy, dx, null, null, null));
        return fixes;
    }

    /// <returns>A <see cref="Located"/> or a <see cref="CantTellPlace"/>.</returns>
    private static object Locate(PlanSummary plan, double? lat, double? lon)
    {
        if (plan.Fixes.Count < 2) return new CantTellPlace(NoRoute);
        if (lat is not { } y || lon is not { } x) return new CantTellPlace(NoPosition);

        var fixes = WithAirports(plan);
        var (start, end) = (plan.Origin is { Lat: not null, Lon: not null }, plan.Destination is { Lat: not null, Lon: not null });
        var along = Geo.Along([.. fixes.Select(f => (f.Lat, f.Lon))]);

        // The nearest leg, on a flat projection around the aircraft.
        var (leg, share, cross, raw) = (0, 0d, double.MaxValue, 0d);
        var scale = Math.Cos(y * Math.PI / 180);
        for (var i = 0; i + 1 < fixes.Count; i++)
        {
            // The short way round, across the 180th meridian too.
            var east = Wrap(fixes[i].Lon - x);
            var (ax, ay) = (east * 60 * scale, (fixes[i].Lat - y) * 60);
            var (bx, by) = ((east + Wrap(fixes[i + 1].Lon - fixes[i].Lon)) * 60 * scale, (fixes[i + 1].Lat - y) * 60);
            var (dx2, dy2) = (bx - ax, by - ay);
            var length = dx2 * dx2 + dy2 * dy2;
            var unbounded = length == 0 ? 0 : -(ax * dx2 + ay * dy2) / length;
            var k = Math.Clamp(unbounded, 0, 1);
            var d = Math.Sqrt(Math.Pow(ax + k * dx2, 2) + Math.Pow(ay + k * dy2, 2));
            // At a joint the later leg wins: the fix there is behind.
            if (d <= cross + 1e-6) (leg, share, cross, raw) = (i, k, d, unbounded);
        }
        if (cross > OffRouteNm) return new CantTellPlace(OffRoute);
        if (!start && leg == 0 && raw < 0) return new CantTellPlace("The aircraft is before the first waypoint of the planned route.");
        if (!end && leg == fixes.Count - 2 && raw > 1) return new CantTellPlace("The aircraft is past the last waypoint of the planned route.");
        return new Located(fixes, along, leg, share);
    }

    /// <summary>What the stage detector asks of the route; null when the aircraft can't be placed. A top that isn't on the plan is neither ahead nor behind.</summary>
    public static RouteAhead? Ahead(PlanSummary plan, double? lat, double? lon)
    {
        if (Locate(plan, lat, lon) is not Located at) return null;
        double? Along(string ident) => at.Fixes.FindIndex(f => f.Ident == ident) is >= 0 and var i ? at.Along[i] : null;
        return new(at.Along[^1] - at.Here, Along("TOD") > at.Here, Along("TOC") <= at.Here, Along("TOD") - at.Here);
    }

    /// <returns>A <see cref="RoutePlace"/> or a <see cref="CantTellPlace"/>.</returns>
    /// <param name="trackDeg">The way the aircraft really goes, from true north; null when that is not known.</param>
    public static object Place(PlanSummary plan, double? lat, double? lon, double? groundSpeedKt, DateTimeOffset now, double? simRate = null, double? trackDeg = null, double? takeOffKt = null)
    {
        var located = Locate(plan, lat, lon);
        if (located is not Located at) return located;
        var (fixes, along, leg, share) = at;
        var here = at.Here;
        var timed = Timed(plan, at, groundSpeedKt, simRate, takeOffKt);
        double? Minutes(double nm) => timed(here + nm);
        DateTimeOffset? About(double? minutes) => minutes is { } m ? now.AddMinutes(m) : null;
        double? To(string ident)
        {
            for (var i = 0; i < fixes.Count; i++)
                if (fixes[i].Ident == ident) return along[i] > here ? along[i] - here : null;
            return null;
        }

        var (a, b) = (fixes[leg], fixes[leg + 1]);
        double? level = a.AltitudeFt is { } from && b.AltitudeFt is { } to ? from + share * (to - from) : null;
        var passed = fixes.Take(share >= 1 ? leg + 2 : leg + 1).LastOrDefault()?.FuelUsedKg;
        var toGo = along[^1] - here;
        var (tod, toc) = (To("TOD"), To("TOC"));
        // One left out by a short cut is behind the aircraft, and the one after it is not.
        bool Towards(PlanFix f) => trackDeg is not { } track || Geo.DistanceNm(lat!.Value, lon!.Value, f.Lat, f.Lon) < AtAirportNm
            || Math.Abs(Geo.TurnDeg(track, Geo.BearingDeg(lat.Value, lon.Value, f.Lat, f.Lon))) <= 90;
        var first = Enumerable.Range(leg + 1, Math.Min(2, fixes.Count - leg - 1)).Where(i => Towards(fixes[i])).Select(i => (int?)i).FirstOrDefault();
        // The near miles go by the speed of now; a top, or a landing among the three ahead, has one time only.
        var near = first is not { } n ? null : n + UpcomingFixes >= fixes.Count || fixes[n].Ident is "TOC" or "TOD" ? Minutes(along[n] - here) : PlanRoute.Minutes(along[n] - here, groundSpeedKt, simRate);
        var next = first is { } f1 ? new NextFix(fixes[f1].Ident, along[f1] - here, near) : null;
        var upcoming = first is not { } f2 ? [] : Enumerable.Range(f2, fixes.Count - f2).Take(UpcomingFixes)
            .Select(i => new AheadFix(fixes[i].Ident, along[i] - here, near + (Minutes(along[i] - here) - Minutes(along[f2] - here)), fixes[i].AltitudeFt))
            .ToList();
        return new RoutePlace(next, fixes[^1].Ident, toGo, Minutes(toGo), About(Minutes(toGo)),
            tod, tod is { } d1 ? Minutes(d1) : null, tod is { } d2 ? About(Minutes(d2)) : null,
            toc, toc is { } c ? Minutes(c) : null, toc is { } c2 ? About(Minutes(c2)) : null, level,
            plan.Fuel.TakeoffKg is { } takeoff && passed is { } used ? takeoff - used : null, upcoming);
    }
}
