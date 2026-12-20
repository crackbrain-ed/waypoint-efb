using WayPoint.Core.Apps;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>One program of a flight's run: a tool, or an app of the pilot's.</summary>
/// <param name="AfterSim">It starts once MSFS is ready.</param>
/// <param name="HasOptions">An app of the pilot's with start options.</param>
public sealed record StartEntry(string Id, string Name, ToolId? Tool, bool AfterSim, bool HasOptions = false);

/// <summary>
/// The one order in which a flight's programs start. It is a list of ids with MSFS among them: what stands before MSFS
/// starts before it, what stands after starts once MSFS is ready. One order serves every flow.
/// </summary>
public static class StartOrder
{
    public static string Sim { get; } = Tools.Id(ToolId.Msfs2024);

    private static string Sky { get; } = Tools.Id(ToolId.ActiveSky);

    /// <summary>The apps that belong to a flight: those with wayPoint start with wayPoint itself.</summary>
    public static bool InFlight(PilotApp app) => app.Moment != AppMoment.WithWayPoint && Tools.Parse(app.Id) is null;

    /// <summary>The side of MSFS wayPoint suggests for an app; an app it doesn't know starts before it.</summary>
    public static bool SuggestedAfter(string id) => KnownApps.Shipped.Find(id)?.Moment == AppMoment.SimRuns;

    private static bool Weather(string id) => KnownApps.Shipped.Find(id) is { Group: "weather" };

    private static int Place(string id) => KnownApps.Shipped.Apps.ToList().FindIndex(a => a.Id == id);

    private static List<PilotApp> AppsOf(SetupSettings s) => (s.Apps ?? []).Where(InFlight).ToList();

    /// <summary>
    /// Active Sky and the apps that need no sim, then MSFS, then the weather programs that need it, vPilot, Pegasus and the
    /// rest of the apps that need it.
    /// </summary>
    public static IReadOnlyList<string> Suggested(SetupSettings s)
    {
        var apps = AppsOf(s).Select(a => a.Id).ToList();
        var after = apps.Where(SuggestedAfter).ToList();
        return
        [
            Sky, .. apps.Except(after), Sim, .. after.Where(Weather).OrderBy(Place),
            Tools.Id(ToolId.VPilot), Tools.Id(ToolId.Pegasus), .. after.Where(id => !Weather(id)),
        ];
    }

    /// <summary>The order as it stands: the pilot's, with what it doesn't name yet at the end of its suggested side.</summary>
    public static IReadOnlyList<string> Of(SetupSettings s)
    {
        var suggested = Suggested(s);
        if (s.StartOrder is not { } own || !own.Contains(Sim)) return suggested;
        var order = own.Distinct().Where(suggested.Contains).ToList();
        var sim = suggested.ToList().IndexOf(Sim);
        for (var i = 0; i < suggested.Count; i++)
        {
            if (order.Contains(suggested[i])) continue;
            if (i < sim) order.Insert(order.IndexOf(Sim), suggested[i]);
            else order.Add(suggested[i]);
        }
        return order;
    }

    public static bool IsSuggested(SetupSettings s) => Of(s).SequenceEqual(Suggested(s));

    public static bool After(SetupSettings s, string id)
    {
        var order = Of(s).ToList();
        return order.IndexOf(id) > order.IndexOf(Sim);
    }

    /// <summary>What a scenario's flow starts, in order: its tools, and the apps that are on.</summary>
    public static IReadOnlyList<StartEntry> For(SetupSettings s, Func<ToolId, bool> has)
    {
        var order = Of(s).ToList();
        var sim = order.IndexOf(Sim);
        var apps = AppsOf(s).Where(a => a.On).ToDictionary(a => a.Id);
        List<StartEntry> entries = [];
        for (var i = 0; i < order.Count; i++)
        {
            if (Tools.Parse(order[i]) is { } tool)
            {
                if (has(tool)) entries.Add(new(order[i], ToolStarting.Name(tool), tool, i > sim));
            }
            else if (apps.TryGetValue(order[i], out var app)) entries.Add(new(app.Id, app.Name, null, i > sim, StartOptions.Of(app) is { Length: > 0 }));
        }
        return entries;
    }

    /// <summary>The programs a scenario's page lists, whether or not they are found or switched on.</summary>
    public static IReadOnlyList<StartEntry> Shown(SetupSettings s, string scenario) => For(s, t => t switch
    {
        ToolId.VPilot => Tools.Online(scenario),
        ToolId.Pegasus => Tools.Airline(scenario),
        _ => true,
    });

    /// <summary>One step up or down among what the page lists; over MSFS it changes sides. MSFS itself stays.</summary>
    /// <returns>Null when there is nothing to move, or nowhere to go.</returns>
    public static SetupSettings? Move(SetupSettings s, string scenario, string id, bool up)
    {
        var shown = Shown(s, scenario).Select(e => e.Id).ToList();
        var at = shown.IndexOf(id);
        var next = up ? at - 1 : at + 1;
        if (id == Sim || at < 0 || next < 0 || next >= shown.Count) return null;
        return s with { StartOrder = Moved(Of(s), id, shown[next], up) };
    }

    /// <summary>Puts an app at the end of one side of MSFS; where it is there already, nothing changes.</summary>
    public static SetupSettings ToSide(SetupSettings s, string id, bool after)
    {
        if (After(s, id) == after) return s;
        var order = Of(s).Where(x => x != id).ToList();
        if (after) order.Add(id);
        else order.Insert(order.IndexOf(Sim), id);
        return s with { StartOrder = order };
    }

    private static List<string> Moved(IReadOnlyList<string> order, string id, string over, bool before)
    {
        var next = order.Where(x => x != id).ToList();
        next.Insert(next.IndexOf(over) + (before ? 0 : 1), id);
        return next;
    }

    /// <summary>
    /// Settings from before there was an order. An app that still has the moment wayPoint shipped takes its suggested place;
    /// one the pilot changed keeps its side of MSFS. The order is kept only where it differs from the suggested one.
    /// </summary>
    public static SetupSettings Migrate(SetupSettings s)
    {
        var apps = AppsOf(s);
        bool After(PilotApp a) => a.Moment == ShippedBefore(a.Id) ? SuggestedAfter(a.Id) : a.Moment == AppMoment.SimRuns;
        var before = apps.Where(a => !After(a)).OrderBy(a => a.Moment == AppMoment.BeforeSim ? 1 : 0).Select(a => a.Id).ToList();
        var after = apps.Where(After).Select(a => a.Id).ToList();
        // Weather programs the pilot never moved go first; the rest of that side keeps its order behind vPilot and Pegasus.
        List<string> order =
        [
            Sky, .. before, Sim, .. after.Where(Weather).OrderBy(Place),
            Tools.Id(ToolId.VPilot), Tools.Id(ToolId.Pegasus), .. after.Where(id => !Weather(id)),
        ];
        // From here on an app's moment only says whether it starts with wayPoint; the order says the rest.
        var next = s with { Apps = s.Apps?.Select(a => InFlight(a) ? a with { Moment = AppMoment.OnStart } : a).ToList() };
        return next with { StartOrder = order.SequenceEqual(Suggested(next)) ? null : order };
    }

    /// <summary>The moment an app had by itself up to 1.0.1.</summary>
    private static AppMoment ShippedBefore(string id) => id is "rex-atmos-core" or "rex-atmos" or "rex-weather-force"
        ? AppMoment.BeforeSim : KnownApps.Shipped.Find(id)?.Moment ?? AppMoment.OnStart;
}
