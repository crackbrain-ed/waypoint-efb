using WayPoint.Core.Aircraft;
using WayPoint.Core.Insights;
using WayPoint.Core.Plans;

namespace WayPoint.Core.Session;

/// <summary>What Fly lists beside the airline's flights: the routes flown before, and the plan already made at the planner.</summary>
public sealed partial class FlightSession
{
    private PlanOffer? _latestPlan;
    private (int Version, string? From, IReadOnlyList<FlownRoute> Routes)? _flown;

    private (int Version, IReadOnlyDictionary<string, IReadOnlyList<string>> Airlines)? _flownFor;

    /// <summary>The airlines each registration was flown for, from the callsigns in the logbook as it is held.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<string>> FlownFor()
    {
        if (_flownFor is { } held && held.Version == _bookVersion) return held.Airlines;
        var airlines = FlownRoutes.Airlines(BookTold);
        _flownFor = (_bookVersion, airlines);
        return airlines;
    }

    private PlanLook? _planLook;

    /// <summary>What became of the last look for a plan at the planner that the pilot pressed for: null before one. A plan read before stays, with its time, until another is.</summary>
    public void PlanLooked(PlanLook? look, PlanSummary? plan)
    {
        if (look is null) _planGot = null;
        if (look is null || plan is not null) _latestPlan = plan is null ? null : PlanOffer.Of(plan);
        _planLook = look is null ? null : look with { ReadAt = look.ReadAt ?? _planLook?.ReadAt };
    }

    /// <summary>From the logbook as it is held: worked out again only when it or the suggested From changed.</summary>
    private IReadOnlyList<FlownRoute> FlownOffer(string? from)
    {
        if (_flown is { } held && held.Version == _bookVersion && held.From == from) return held.Routes;
        var routes = FlownRoutes.From(BookTold, from);
        _flown = (_bookVersion, from, routes);
        return routes;
    }
}
