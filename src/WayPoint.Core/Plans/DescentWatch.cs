using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Plans;

/// <summary>Tells a pilot who is there that the plan's top of descent is near, once per plan. In memory only: a restart tells nothing old.</summary>
public sealed class DescentWatch(FlightAlerts alerts)
{
    public const double AheadMinutes = 5;

    /// <summary>The plans it was told for, was known for at the first look, or was passed for while the pilot was away.</summary>
    private readonly HashSet<string> _done = [];
    private string? _plan;
    private bool _looked;

    /// <summary>Once a second.</summary>
    /// <param name="minutes">To the top of descent at the speed of now, in the pilot's time; null when it can't be told, and that is no look.</param>
    /// <param name="away">The time away has its own alert, earlier than this one.</param>
    /// <param name="quiet">A critical phase: it waits, and then says the minutes that are left.</param>
    public void Look(string? planId, double? minutes, DateTimeOffset? about, FlightStage? stage, bool away, bool quiet, DateTimeOffset now)
    {
        if (planId != _plan)
        {
            if (_plan is { } was) alerts.Drop(Id(was));
            (_plan, _looked) = (planId, false);
        }
        if (planId is null) return;
        var before = stage is FlightStage.Climb or FlightStage.Cruise;
        if (away || !before) alerts.Drop(Id(planId));
        if (minutes is not { } left) return;
        var first = !_looked;
        _looked = true;
        if (left > AheadMinutes) return;
        if (first || away) _done.Add(planId);
        else if (before && !quiet && _done.Add(planId))
            alerts.Raise(new(Id(planId), ToastKind.TopOfDescent, $"Top of descent in {Math.Max(1, Math.Round(left)):0} min",
                $"By your plan and your speed now{(about is { } at ? $", about {FlightBrief.Clock(at)}" : "")}.", now));
    }

    private static string Id(string planId) => $"descent:{planId}";
}
