using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Starting;

namespace WayPoint.Core.Setup;

/// <summary>One program wayPoint knows: the sim, or the one a plugin declared.</summary>
/// <param name="Id">Its plugin's id, as the pilot's saved settings hold it.</param>
/// <param name="Name">What sentences call it.</param>
/// <param name="Process">Its process name, without ".exe".</param>
public sealed record KnownProgram(string Id, string Name, string Process)
{
    /// <summary>What is said beside it once it is found.</summary>
    public string? Via { get; init; }

    /// <summary>It connects the pilot to a flying network.</summary>
    public bool IsClient { get; init; }

    /// <summary>Its suggested place in the start order; null when wayPoint never starts it.</summary>
    public StartPlace? Start { get; init; }

    /// <summary>When it is asked to close, the lowest first; null when wayPoint never closes it.</summary>
    public int? Close { get; init; }

    /// <summary>It tracks a flight for the airline.</summary>
    public bool Tracks { get; init; }

    /// <summary>It gives the sim its weather.</summary>
    public bool GivesWeather { get; init; }

    /// <summary>It handles or loads the aircraft and is never started here: it starts with the sim.</summary>
    public bool WithSim { get; init; }

    /// <summary>The buttons of its window that wayPoint knows and never presses: they stay the pilot's.</summary>
    public IReadOnlyList<string> ByHand { get; init; } = [];
}

/// <summary>Whether the pilot lets wayPoint use a plugin.</summary>
/// <param name="Reason">Why it can't work although its own switch is on, such as "needs Example".</param>
/// <param name="Line">While it is off: what the pilot goes without.</param>
/// <param name="Unticked">A program that is off by its tick alone. A network's client can still be connected then, once it runs.</param>
public sealed record PluginUse(string Id, bool On,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Reason,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Line,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Unticked = false);

/// <summary>The choices for a flight whose plugin is switched off. This is the one place that makes them; only a test sets the other side of one.</summary>
public sealed class SwitchedOffRules
{
    /// <summary>
    /// wayPoint still books at the airline while the flight's planner is off. The airline has its plan made itself, so its booking needs
    /// nothing of the planner here: only the plan is then the pilot's. With false the booking is the pilot's too, and its window, its press
    /// and its sentences follow.
    /// </summary>
    public bool BooksWithoutPlanner { get; internal set; } = true;

    /// <summary>
    /// The pilot's own word for a step whose plugin is off ("Done", "I've booked it", "I've generated it") counts as that step done, and
    /// the flight's programs start. With false they wait for one more press, as they do after a skip.
    /// </summary>
    public bool OwnWordIsDone { get; internal set; } = true;
}

/// <summary>
/// The programs wayPoint works with. The sim is the core's own; every other is there because its plugin declared it, under the
/// plugin's id. What is not on this list is not looked for, started or closed.
/// </summary>
public sealed class ProgramList
{
    /// <summary>The sim's id. No plugin may have it.</summary>
    public const string Sim = "msfs2024";

    /// <summary>The sim's process.</summary>
    public const string SimProcess = "FlightSimulator2024";
    private const string OwnProcess = "WayPoint.App";

    /// <summary>The processes no plugin may name as its program's: the sim's and wayPoint's own.</summary>
    public static IReadOnlyList<string> Reserved { get; } = [SimProcess, OwnProcess];

    /// <summary>For a core without plugins.</summary>
    public static ProgramList SimOnly { get; } = new([]);

    private readonly IReadOnlyList<KnownProgram> _all;

    /// <param name="declared">In the order of the plugins, without the sim.</param>
    public ProgramList(IEnumerable<KnownProgram> declared)
    {
        _all = [new(Sim, "MSFS 2024", SimProcess), .. declared];
        All = _all.Select(p => p.Id).ToList();
        Clients = _all.Where(p => p.IsClient).Select(p => p.Id).ToList();
        Trackers = _all.Where(p => p.Tracks).Select(p => p.Id).ToList();
        Closable = _all.Where(p => p.Close is not null).OrderBy(p => p.Close).Select(p => p.Id).ToList();
        var starts = _all.Where(p => p.Start is not null).OrderBy(p => p.Start!.Rank).ToLookup(p => p.Start!.AfterSim, p => p.Id);
        (BeforeSim, AfterSim) = (starts[false].ToList(), starts[true].ToList());
        Startable = [.. BeforeSim, Sim, .. AfterSim];
        Order = new(this);
    }

    /// <summary>The programs a detector looks for, the sim first.</summary>
    public IReadOnlyList<string> All { get; }

    /// <summary>The programs that connect the pilot to a flying network.</summary>
    public IReadOnlyList<string> Clients { get; }

    /// <summary>The programs that track a flight for an airline.</summary>
    public IReadOnlyList<string> Trackers { get; }

    /// <summary>The programs wayPoint may ask to close when the sim has gone: never the sim, never wayPoint.</summary>
    public IReadOnlyList<string> Closable { get; }

    /// <summary>The programs wayPoint may start after Start, in start order.</summary>
    public IReadOnlyList<string> Startable { get; }

    /// <summary>Those of them that are suggested on this side of the sim.</summary>
    public IReadOnlyList<string> BeforeSim { get; }
    public IReadOnlyList<string> AfterSim { get; }

    public StartOrder Order { get; }

    /// <summary>All the plugins there are, those without a program and those that are not in use among them.</summary>
    public IReadOnlyList<PluginEntry> Plugins { get; init; } = [];

    /// <summary>The ways to fly, and which plugin each has for every role.</summary>
    public ScenarioTable Scenarios { get; init; } = ScenarioTable.None;

    /// <summary>The apps beside the plugins' programs that wayPoint can find by itself.</summary>
    public Apps.KnownApps Known { get; init; } = Apps.KnownApps.None;

    /// <summary>What this plugin declares; null when there is none of this id, or it was refused.</summary>
    public PluginManifest? Declared(string? id) => id is null ? null : Plugins.FirstOrDefault(p => p.Id == id)?.Manifest;

    /// <summary>A switch of the pilot's keeps this plugin out now. One that is not here is kept out by none.</summary>
    public bool KeptOut(string? id) => id is not null && Plugins.FirstOrDefault(p => p.Id == id)?.Off is not null;

    /// <summary>How each plugin stands with the pilot's switches: off by its own, or because of another, and what is gone then.</summary>
    public IReadOnlyList<PluginUse> Uses(SetupSettings settings) => [.. Plugins.Where(p => p.Manifest is not null).Select(p =>
    {
        var (off, needs) = (p.Off, p.Needs);
        var own = settings.HasOn(p.Manifest!);
        var on = off is null && own;
        return new PluginUse(p.Id, on, needs ?? (own ? off : null), on ? null : p.WhenOff, Unticked: !own && needs is null && p.Manifest!.Kind == PluginKind.App);
    })];

    /// <summary>What a flight does where a plugin of its own is switched off.</summary>
    public SwitchedOffRules Rules { get; init; } = new();

    /// <summary>By way to fly, the plugins a flight of it needs and can't have now; null while none is off.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? Needs()
    {
        var lacks = Scenarios.Ids.Select(id => (Id: id, On: Scenarios.Of(id)))
            .Select(w => (w.Id, Off: (IReadOnlyList<string>)[.. new[] { w.On.Airline, w.On.Planner, w.On.Network }.OfType<string>().Where(KeptOut)]))
            .Where(w => w.Off.Count > 0).ToDictionary(w => w.Id, w => w.Off);
        return lacks.Count > 0 ? lacks : null;
    }

    /// <summary>What is saved of this plugin. While it is kept out no switch lets wayPoint do anything there.</summary>
    public PluginValues Of(SetupSettings settings, string? id) => new(settings, Declared(id), used: !KeptOut(id));

    /// <summary>By airline whether the plan comes with a booking there, as it said of itself; none of one that said nothing.</summary>
    public IReadOnlyDictionary<string, bool> PlansOfBookings { get; init; } = new Dictionary<string, bool>();

    /// <summary>The key of this plugin's sign-in; null when it has none.</summary>
    public string? SignInOf(string? id) => Declared(id)?.SignIn?.Site;

    /// <summary>The plugin of this id is one of these, also when it has failed.</summary>
    public bool Fills<T>(string? id) where T : class => id is not null && Plugins.FirstOrDefault(p => p.Id == id)?.Plugin is T;

    /// <summary>The one that gives the sim its weather: of all weather programs one is used at a time. Null when no plugin has one.</summary>
    public KnownProgram? Weather => _all.FirstOrDefault(p => p.GivesWeather);

    public bool Has(string id) => Find(id) is not null;

    public KnownProgram? Find(string id) => _all.FirstOrDefault(p => p.Id == id);

    /// <summary>Null for what is no program.</summary>
    public string? ProcessName(string id) => Find(id)?.Process;

    public string Name(string id) => Find(id)?.Name ?? id;
}
