using WayPoint.Core.Apps;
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
    string? Place = null);

/// <summary>What the lines need to know of the pilot's apps and of the weather programs on this PC.</summary>
/// <param name="Missing">The ids of the pilot's apps whose file is not there.</param>
/// <param name="OtherWeather">The weather programs found beside the one with a plugin.</param>
public sealed record AppsFacts(IReadOnlyList<PilotApp> Apps, IReadOnlySet<string> Missing, IReadOnlySet<string> OtherWeather)
{
    public static AppsFacts None { get; } = new([], new HashSet<string>(), new HashSet<string>());
}

/// <summary>A flow is what wayPoint does, in the order it does it: booking, plan and filing first, then the programs.</summary>
public static class FlowLines
{
    public static IReadOnlyList<FlowLine> For(ProgramList programs, string scenario, SetupSettings s, IReadOnlyDictionary<string, bool> found, AppsFacts apps,
        IReadOnlyList<string> pegasusAsks, bool fr24Key = false)
    {
        var (airline, online) = (Tools.Airline(scenario), Tools.Online(scenario));
        var flow = Tools.Flow(scenario, s);
        var lines = new List<FlowLine>();
        var known = KnownApps.Shipped;
        string GroupOf(string id) => known.Find(id)?.Group ?? "own";

        void App(PilotApp a, string does, string? place = null) =>
            lines.Add(new(a.Id, a.Name, does, true, apps.Missing.Contains(a.Id) ? "missing" : "found",
                apps.Missing.Contains(a.Id) ? null : new("switch", true), GroupOf(a.Id), place));

        // On only when nothing but a missing file stops it.
        bool On(string tool) => s.StartTools && s.DontStart?.Contains(tool) != true && s.Tools.GetValueOrDefault(tool);

        void Program(string tool, string does, string place, FlowControl? other = null)
        {
            var (there, on) = (found.GetValueOrDefault(tool), On(tool));
            var control = !there ? null : other ?? new FlowControl("switch", on);
            lines.Add(new(tool, programs.Name(tool), on ? does : "You start it", on && there, there ? "found" : "missing", control, Place: place));
        }

        foreach (var app in apps.Apps.Where(a => a.On && a.Moment == AppMoment.WithWayPoint)) App(app, "wayPoint starts it with itself");
        if (airline)
            lines.Add(new("vamsys", "vAMSYS", s.BookForMe ? "wayPoint books the flight" : "You book in vAMSYS, in wayPoint's window", s.BookForMe,
                s.Airline is null ? "notSetUp" : "account", new("account", s.BookForMe)));
        if (Tools.HasPlan(scenario))
            lines.Add(new("simbrief", "SimBrief",
                airline ? "vAMSYS makes the plan, wayPoint reads it" : s.SimBriefInBrowser ? "You generate it in SimBrief, in your browser"
                    : s.MakePlan ? "wayPoint makes the plan" : "You press Generate in wayPoint's window",
                airline || s is { MakePlan: true, SimBriefInBrowser: false }, s.SimBrief is null ? "notSetUp" : "account", new("account", s.MakePlan)));
        if (online) lines.Add(Vatsim(s));
        var own = apps.Apps.ToDictionary(a => a.Id);
        foreach (var entry in programs.Order.Shown(s with { Apps = apps.Apps }, scenario))
        {
            var place = entry.AfterSim ? "after" : "before";
            if (entry.Tool is { } weather && weather == programs.Weather?.Id)
            {
                // One weather program at a time: with another one here, the line offers the swap.
                var swap = apps.OtherWeather.Count > 0 && found.GetValueOrDefault(weather);
                Program(weather, "wayPoint starts it", place, swap ? new("swap", On(weather)) : null);
                continue;
            }
            switch (entry.Tool)
            {
                case ProgramList.Sim:
                    Program(ProgramList.Sim, "wayPoint starts it and waits until it is ready", "sim");
                    foreach (var tool in new[] { Tools.Gsx, Tools.Any2Gsx }.Where(flow.Contains))
                        lines.Add(new(tool, programs.Name(tool), "Starts with the sim; wayPoint follows boarding", false,
                            found.GetValueOrDefault(tool) ? "found" : "missing", null));
                    break;
                case Tools.VPilot:
                    lines.Add(Client(programs, entry.Tool, found.GetValueOrDefault(Tools.VPilot), On(Tools.VPilot), s.ConnectForMe) with { Place = place });
                    break;
                case Tools.Pegasus:
                    var handles = !s.HandlePegasus ? "You handle it"
                        : pegasusAsks.Contains("refresh") || pegasusAsks.Contains("start") ? "wayPoint completes the flight; you press Refresh and Start"
                        : "wayPoint handles it";
                    lines.Add(new(entry.Id, entry.Name, handles, s.HandlePegasus, found.GetValueOrDefault(Tools.Pegasus) ? "found" : "missing",
                        new("switch", s.HandlePegasus), Place: place));
                    break;
                default:
                    App(own[entry.Id], !entry.AfterSim && StartOrder.SuggestedAfter(entry.Id)
                        ? "Needs MSFS running. Move it below MSFS." : "wayPoint starts it", place);
                    break;
            }
        }
        if (airline)
            lines.Add(new("report", "Flight report", s.SubmitsReport ? $"wayPoint submits it in {programs.Name(Tools.Pegasus)}" : "You press Submit", s.SubmitsReport,
                found.GetValueOrDefault(Tools.Pegasus) ? "found" : "missing", new("switch", s.SubmitsReport, s.HandlePegasus)));
        lines.Add(new("fr24", "Flightradar24", "Finds the real flight on your route for the debrief; without a key a free source is used", true,
            fr24Key ? "account" : "notSetUp", new("account", fr24Key)));
        return lines;
    }

    /// <summary>The VATSIM line, on its own: filing for the pilot changes here alone.</summary>
    private static FlowLine Vatsim(SetupSettings s) =>
        new("vatsim", "VATSIM", s.FileForMe ? "wayPoint files the plan once every value matches" : "wayPoint checks your filing; you press Submit",
            true, s.Vatsim is null ? "notSetUp" : "account", new("account", true));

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
