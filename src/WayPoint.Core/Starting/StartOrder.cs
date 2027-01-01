using WayPoint.Core.Apps;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>One program of a flight's run: a tool, or an app of the pilot's.</summary>
/// <param name="AfterSim">It starts once MSFS is ready.</param>
/// <param name="HasOptions">An app of the pilot's with start options.</param>
public sealed record StartEntry(string Id, string Name, string? Tool, bool AfterSim, bool HasOptions = false)
{
    /// <summary>The pilot pressed for it, so it may come to the front.</summary>
    public bool Pressed { get; init; }
}

/// <summary>
/// The one order in which a flight's programs start. It is a list of ids with MSFS among them: what stands before MSFS
/// starts before it, what stands after starts once MSFS is ready. One order serves every flow.
/// </summary>
public sealed class StartOrder(ProgramList programs)
{
    private const string Sim = ProgramList.Sim;

    /// <summary>The apps that belong to a flight: those with wayPoint start with wayPoint itself.</summary>
    public bool InFlight(PilotApp app) => app.Moment != AppMoment.WithWayPoint && !programs.Has(app.Id);

    /// <summary>The side of MSFS wayPoint suggests for an app; an app it doesn't know starts before it.</summary>
    public bool SuggestedAfter(string id) => programs.Known.Find(id)?.Moment == AppMoment.SimRuns;

    private bool Weather(string id) => programs.Known.Find(id) is { Group: "weather" };

    private int Place(string id) => programs.Known.Apps.ToList().FindIndex(a => a.Id == id);

    private List<PilotApp> AppsOf(SetupSettings s) => (s.Apps ?? []).Where(InFlight).ToList();

    /// <summary>
    /// The programs declared for before the sim and the apps that need no sim, then MSFS, then the weather programs that need it,
    /// the programs declared for after it and the rest of the apps that need it.
    /// </summary>
    public IReadOnlyList<string> Suggested(SetupSettings s)
    {
        var apps = AppsOf(s).Select(a => a.Id).ToList();
        var after = apps.Where(SuggestedAfter).ToList();
        return
        [
            .. programs.BeforeSim, .. apps.Except(after), Sim, .. after.Where(Weather).OrderBy(Place),
            .. programs.AfterSim, .. after.Where(id => !Weather(id)),
        ];
    }

    /// <summary>The order as it stands: the pilot's, with what it doesn't name yet at the end of its suggested side.</summary>
    public IReadOnlyList<string> Of(SetupSettings s)
    {
        var unknown = Unknown(s);
        return Whole(s).Where(id => !unknown.Contains(id)).ToList();
    }

    /// <summary>
    /// What the pilot's order names and nothing here has: the program of a plugin that is missing today. It is neither shown nor
    /// started, but the order is saved with it, so it stands where it stood once the plugin is back.
    /// </summary>
    private HashSet<string> Unknown(SetupSettings s) =>
        (s.StartOrder ?? []).Where(id => !programs.Has(id) && s.Apps?.Any(a => a.Id == id) != true).ToHashSet();

    /// <summary>The order to save: <see cref="Of"/>, and what is unknown at its place.</summary>
    private List<string> Whole(SetupSettings s)
    {
        var suggested = Suggested(s);
        if (s.StartOrder is not { } own || !own.Contains(Sim)) return suggested.ToList();
        var unknown = Unknown(s);
        var order = own.Distinct().Where(id => suggested.Contains(id) || unknown.Contains(id)).ToList();
        var sim = suggested.ToList().IndexOf(Sim);
        for (var i = 0; i < suggested.Count; i++)
        {
            if (order.Contains(suggested[i])) continue;
            if (i < sim) order.Insert(order.IndexOf(Sim), suggested[i]);
            else order.Add(suggested[i]);
        }
        return order;
    }

    public bool IsSuggested(SetupSettings s) => Of(s).SequenceEqual(Suggested(s));

    public bool After(SetupSettings s, string id)
    {
        var order = Of(s).ToList();
        return order.IndexOf(id) > order.IndexOf(Sim);
    }

    /// <summary>What a scenario's flow starts, in order: its tools, and the apps that are on.</summary>
    public IReadOnlyList<StartEntry> For(SetupSettings s, Func<string, bool> has)
    {
        var order = Of(s).ToList();
        var sim = order.IndexOf(Sim);
        var apps = AppsOf(s).Where(a => a.On).ToDictionary(a => a.Id);
        List<StartEntry> entries = [];
        for (var i = 0; i < order.Count; i++)
        {
            if (programs.Has(order[i]))
            {
                if (has(order[i])) entries.Add(new(order[i], programs.Name(order[i]), order[i], i > sim));
            }
            else if (apps.TryGetValue(order[i], out var app)) entries.Add(new(app.Id, app.Name, null, i > sim, StartOptions.Of(app, programs.Known) is { Length: > 0 }));
        }
        return entries;
    }

    /// <summary>The programs a scenario's page lists, whether or not they are found or switched on.</summary>
    public IReadOnlyList<StartEntry> Shown(SetupSettings s, string scenario) => For(s, programs.Scenarios.Of(scenario).InFlow().Contains);

    /// <summary>One step up or down among what the page lists; over MSFS it changes sides. MSFS itself stays.</summary>
    /// <returns>Null when there is nothing to move, or nowhere to go.</returns>
    public SetupSettings? Move(SetupSettings s, string scenario, string id, bool up)
    {
        var shown = Shown(s, scenario).Select(e => e.Id).ToList();
        var at = shown.IndexOf(id);
        var next = up ? at - 1 : at + 1;
        if (id == Sim || at < 0 || next < 0 || next >= shown.Count) return null;
        return s with { StartOrder = Moved(Whole(s), id, shown[next], up) };
    }

    /// <summary>Puts an app at the end of one side of MSFS; where it is there already, nothing changes.</summary>
    public SetupSettings ToSide(SetupSettings s, string id, bool after)
    {
        if (After(s, id) == after) return s;
        var order = Whole(s).Where(x => x != id).ToList();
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
    public SetupSettings Migrate(SetupSettings s)
    {
        var apps = AppsOf(s);
        bool After(PilotApp a) => a.Moment == ShippedBefore(a.Id) ? SuggestedAfter(a.Id) : a.Moment == AppMoment.SimRuns;
        var before = apps.Where(a => !After(a)).OrderBy(a => a.Moment == AppMoment.BeforeSim ? 1 : 0).Select(a => a.Id).ToList();
        var after = apps.Where(After).Select(a => a.Id).ToList();
        // Weather programs the pilot never moved go first; the rest of that side keeps its order behind the declared programs.
        List<string> order =
        [
            .. programs.BeforeSim, .. before, Sim, .. after.Where(Weather).OrderBy(Place),
            .. programs.AfterSim, .. after.Where(id => !Weather(id)),
        ];
        // From here on an app's moment only says whether it starts with wayPoint; the order says the rest.
        var next = s with { Apps = s.Apps?.Select(a => InFlight(a) ? a with { Moment = AppMoment.OnStart } : a).ToList() };
        return next with { StartOrder = order.SequenceEqual(Suggested(next)) ? null : order };
    }

    /// <summary>The moment an app had by itself up to 1.0.1.</summary>
    private AppMoment ShippedBefore(string id) => id is "rex-atmos-core" or "rex-atmos" or "rex-weather-force"
        ? AppMoment.BeforeSim : programs.Known.Find(id)?.Moment ?? AppMoment.OnStart;
}
