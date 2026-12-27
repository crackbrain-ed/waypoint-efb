using WayPoint.Core.Apps;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Starting;

namespace WayPoint.Core.Setup;

/// <param name="Kind">switch, swap or account.</param>
/// <param name="Enabled">False where another switch has to be on first.</param>
public sealed record FlowControl(string Kind, bool On, bool Enabled = true);

/// <param name="State">found, missing, account or notSetUp.</param>
/// <param name="ByWayPoint">wayPoint does this step itself, as the settings are now.</param>
/// <param name="Group">The group of the pilot's app, for its icon.</param>
/// <param name="Place">Where it stands in the start order: before, sim or after; null for a line that is not part of it.</param>
public sealed record FlowLine(string Id, string Name, string Does, bool ByWayPoint, string State, FlowControl? Control, string? Group = null,
    string? Place = null)
{
    /// <summary>The plugin it is of is missing, was refused or failed: nothing the plugin does can be switched. A program that is only not found is not that.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PluginOut { get; init; }

    /// <summary>What went wrong in its plugin, in the words of the Plugins section, where <see cref="Does"/> doesn't say it already.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Trouble { get; init; }
}

/// <summary>What the lines need to know of the pilot's apps and of the weather programs on this PC.</summary>
/// <param name="Missing">The ids of the pilot's apps whose file is not there.</param>
/// <param name="OtherWeather">The weather programs found beside the one with a plugin.</param>
public sealed record AppsFacts(IReadOnlyList<PilotApp> Apps, IReadOnlySet<string> Missing, IReadOnlySet<string> OtherWeather)
{
    public static AppsFacts None { get; } = new([], new HashSet<string>(), new HashSet<string>());
}

/// <summary>
/// A flow is what wayPoint does, in the order it does it: booking, plan and filing first, then the programs. Which lines there are the
/// scenario's roles say, and each line is its own plugin's: its name, its account and its switch. A plugin that is not in use keeps its
/// line, which says so.
/// </summary>
public static class FlowLines
{
    /// <param name="byHand">The buttons of the scenario's tracker that stay the pilot's.</param>
    /// <param name="keyed">The key for the real flights is saved.</param>
    public static IReadOnlyList<FlowLine> For(ProgramList programs, string scenario, SetupSettings s, IReadOnlyDictionary<string, bool> found, AppsFacts apps,
        IReadOnlyList<string> byHand, bool keyed = false)
    {
        var on = programs.Scenarios.Of(scenario);
        var flow = on.Flow(s, programs);
        var lines = new List<FlowLine>();
        var known = programs.Known;
        string GroupOf(string id) => known.Find(id)?.Group ?? "own";
        PluginEntry? Entry(string id) => programs.Plugins.FirstOrDefault(p => p.Id == id);
        string Name(string? id) => id is null ? "" : Entry(id)?.Name ?? id;
        PluginValues Its(string? id) => s.Of(programs.Declared(id));
        // The switch of what a program's plugin does itself: with the plugin not in use that is the pilot's, whatever is saved. A program
        // that is only not ticked is not started, and keeps its line and its switches.
        bool Works(string id) => Entry(id) is { Failed: null } its && (programs.Has(id) ? its.Needs : its.Off) is null;
        // Nothing of a flight is known without its plan: wayPoint files, connects and handles by the plan it read.
        var planless = programs.KeptOut(on.Planner) ? $" while {Name(on.Planner)} is off" : null;
        bool Does(string id, SettingUse use) => Works(id) && planless is null && Its(id).On(use);

        void App(PilotApp a, string does, string? place = null) =>
            lines.Add(new(a.Id, a.Name, does, true, apps.Missing.Contains(a.Id) ? "missing" : "found",
                apps.Missing.Contains(a.Id) ? null : new("switch", true), GroupOf(a.Id), place));

        // On only when nothing but a missing file stops it.
        bool On(string tool) => s.StartTools && s.DontStart?.Contains(tool) != true && s.Tools.GetValueOrDefault(tool);

        void Program(string tool, string does, string place, FlowControl? other = null)
        {
            var (there, starts) = (found.GetValueOrDefault(tool), On(tool));
            var control = !there ? null : other ?? new FlowControl("switch", starts);
            lines.Add(new(tool, programs.Name(tool), starts ? does : "You start it", starts && there, there ? "found" : "missing", control, Place: place));
        }

        // The service with this id, by what is saved of it. One that is not in use does nothing, and there is nothing to switch.
        void Service(string id, string does, bool byWayPoint, FlowControl? control) =>
            lines.Add(Works(id) ? new(id, Name(id), does, byWayPoint, Its(id).Lacks ? "notSetUp" : "account", control)
                : new(id, Name(id), Entry(id) is { } entry ? entry.NotUsed! : "Its plugin is missing", false, "missing", null) { PluginOut = true });

        FlowControl? Switch(string kind, string id, SettingUse use, bool enabled = true) =>
            programs.Declared(id)?.Settings.Any(x => x.Use == use) == true ? new(kind, Its(id).On(use), enabled) : null;

        foreach (var app in apps.Apps.Where(a => a.On && a.Moment == AppMoment.WithWayPoint)) App(app, "wayPoint starts it with itself");
        if (on.Airline is { } airline)
        {
            var books = Its(airline).On(SettingUse.Book) && (planless is null || programs.Rules.BooksWithoutPlanner);
            var control = Switch("account", airline, SettingUse.Book);
            Service(airline, books ? "wayPoint books the flight" : control is null ? $"You book at {Name(airline)}" : $"You book in {Name(airline)}, in wayPoint's window", books, control);
        }
        if (on.Planner is { } planner)
        {
            var (its, control) = (Its(planner), Switch("account", planner, SettingUse.MakePlan));
            // A booked flight's plan is never made by wayPoint: it comes with the booking, or the airline said that the pilot makes it.
            bool? sent = on.Airline is { } from && programs.PlansOfBookings.TryGetValue(from, out var comes) ? comes : null;
            var (makes, browser) = (its.On(SettingUse.MakePlan), its.On(SettingUse.InBrowser));
            Service(planner,
                sent == true ? $"{Name(on.Airline)} makes the plan, wayPoint reads it" : sent is null && on.Booked ? "wayPoint reads your plan" : sent == false || control is null ? $"You make the plan in {Name(planner)}, wayPoint reads it"
                    : browser ? $"You generate it in {Name(planner)}, in your browser" : makes ? "wayPoint makes the plan" : "You press Generate in wayPoint's window",
                on.Booked ? sent != false : makes && !browser, control);
        }
        if (on.Network is { } network)
        {
            var files = programs.Fills<IFilesPlans>(network);
            Service(network, planless is not null ? $"You file your plan{planless}"
                    : !files ? "You file your plan; wayPoint checks it" : Its(network).On(SettingUse.File) ? "wayPoint files the plan once every value matches" : "wayPoint checks your flight plan; you press Submit",
                planless is null, new("account", true));
        }
        var own = apps.Apps.ToDictionary(a => a.Id);
        foreach (var entry in programs.Order.Shown(s with { Apps = apps.Apps }, scenario))
        {
            var place = entry.AfterSim ? "after" : "before";
            if (entry.Tool is not { } tool)
                App(own[entry.Id], !entry.AfterSim && programs.Order.SuggestedAfter(entry.Id)
                    ? "Needs MSFS running. Move it below MSFS." : "wayPoint starts it", place);
            else if (tool == on.Weather)
            {
                // One weather program at a time: with another one here, the line offers the swap.
                var swap = apps.OtherWeather.Count > 0 && found.GetValueOrDefault(tool);
                Program(tool, "wayPoint starts it", place, swap ? new("swap", On(tool)) : null);
            }
            else if (tool == ProgramList.Sim)
            {
                Program(tool, "wayPoint starts it and waits until it is ready", "sim");
                foreach (var with in new[] { on.Handling, on.Loading }.OfType<string>().Where(id => flow.Contains(id) && programs.Declared(id) is not null))
                    lines.Add(new(with, programs.Name(with), "Starts with the sim; wayPoint follows boarding", false,
                        found.GetValueOrDefault(with) ? "found" : "missing", null));
            }
            else if (tool == on.Client)
            {
                // Without its network it is not started either.
                var client = Client(programs, tool, found.GetValueOrDefault(tool), On(tool) && !(programs.KeptOut(tool) && s.Tools.GetValueOrDefault(tool)), Does(tool, SettingUse.Connect));
                lines.Add(client with { Place = place, Control = Works(tool) ? client.Control : null, PluginOut = !Works(tool) });
            }
            else if (tool == on.Tracker)
            {
                var handles = Does(tool, SettingUse.Handle);
                lines.Add(new(entry.Id, entry.Name, !handles ? $"You handle it{(Works(tool) ? planless : null)}"
                        : byHand.Contains("refresh") || byHand.Contains("start") ? "wayPoint completes the flight; you press Refresh and Start"
                        : "wayPoint handles it",
                    handles, found.GetValueOrDefault(tool) ? "found" : "missing", Works(tool) ? new("switch", Its(tool).On(SettingUse.Handle)) : null, Place: place) { PluginOut = !Works(tool) });
            }
            else Program(tool, "wayPoint starts it", place);
        }
        // A program whose plugin is not here at all is in no list of programs, and still the flight's.
        // With a weather app of the pilot's own on, none is missing.
        var weather = apps.Apps.Any(a => a.On && GroupOf(a.Id) == "weather") ? null : on.Weather;
        foreach (var lost in new[] { weather, on.Handling, on.Loading, on.Client, on.Tracker }.OfType<string>().Where(id => programs.Declared(id) is null)) Service(lost, "", false, null);
        if (on.Tracker is { } tracker)
        {
            var submits = Does(tracker, SettingUse.Submit);
            lines.Add(new("report", "Flight report", submits ? $"wayPoint submits it in {programs.Name(tracker)}" : $"You press Submit{(Works(tracker) ? planless : null)}", submits,
                found.GetValueOrDefault(tracker) ? "found" : "missing", Works(tracker) ? new("switch", Its(tracker).On(SettingUse.Submit), Its(tracker).On(SettingUse.Handle)) : null) { PluginOut = !Works(tracker) });
        }
        if (programs.Scenarios.RealFlights is { } realFlights)
        {
            // The free source is asked where there is no key, and is a plugin with a switch of its own.
            var free = programs.Plugins.Where(p => p.Plugin is IRealFlights && p.Id != realFlights).ToList();
            var noFree = free.Count > 0 && free.All(p => p.Off is not null);
            if (programs.KeptOut(realFlights)) Service(realFlights, "", false, null);
            else lines.Add(new(realFlights, Name(realFlights), !noFree ? "Finds the real flight on your route for the debrief; without a key a free source is used"
                    : keyed ? "Finds the real flight on your route for the debrief" : "Finds no real flight without its key while the free source is off",
                keyed || !noFree, keyed ? "account" : "notSetUp", new("account", keyed)));
        }
        return [.. lines.Select(l => Entry(l.Id)?.Trouble is { } trouble && trouble != l.Does ? l with { Trouble = trouble } : l)];
    }

    /// <summary>The line of the flying network's client, on its own: connecting for the pilot changes here alone.</summary>
    private static FlowLine Client(ProgramList programs, string id, bool there, bool on, bool connect) =>
        new(id, programs.Name(id), (on, connect) switch
        {
            (true, true) => "wayPoint starts it and connects it after a countdown",
            (true, false) => "wayPoint starts it; you press Connect",
            (false, true) => "You start it; wayPoint connects it after a countdown",
            _ => "You start it",
        }, on && there, there ? "found" : "missing", there ? new("switch", on) : null);
}
