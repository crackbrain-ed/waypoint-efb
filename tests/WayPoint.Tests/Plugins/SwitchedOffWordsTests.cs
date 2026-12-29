using System.Text.RegularExpressions;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Setup;
using WayPoint.Core.Tracking;

namespace WayPoint.Tests.Plugins;

/// <summary>What wayPoint would be said to do with a plugin that is off.</summary>
internal static class SwitchedOffWords
{
    /// <summary>What wayPoint does with each of them, by the verbs of its sentences.</summary>
    private static string[] Does(string id) => id switch
    {
        "vamsys" => ["books", "fills in", "handles", "completes", "submits"],
        "simbrief" => ["reads", "makes", "files", "checks", "connects", "handles", "completes", "submits", "picks up", "waits for SimBrief", "generates"],
        "vatsim" => ["files", "checks", "connects", "keeps looking"],
        _ => [],
    };

    /// <summary>The promises in this sentence that can't be kept while the plugin is off.</summary>
    public static IReadOnlyList<string> Promised(string id, string line) =>
    [
        .. Regex.Matches(line, $@"wayPoint (then )?({string.Join('|', Does(id).DefaultIfEmpty("(?!)"))})\b(?! no plan)").Select(m => m.Value),
        // Its sentences at work that don't name wayPoint.
        .. Regex.Matches(line, id switch { "simbrief" => "SimBrief is open in your browser|Reading it\\.", "vamsys" => "^(Opening|Finding|Choosing|Setting|Checking) (the|network) ?|^Looking in ", "vatsim" => "^Checking your plan", _ => "(?!)" }).Select(m => m.Value),
    ];
}

/// <summary>Risk 10: every sentence of the flows and of a flight's asks, with each plugin off. None has wayPoint do what it can't then.</summary>
public sealed class SwitchedOffWordsTests
{
    private static readonly string[] Services = ["vamsys", "simbrief", "vatsim", "fr24", "adsblol", "forecast", "charts"], Apps = ["gsx", "any2gsx", "activeSky", "vpilot", "pegasus"];
    private static readonly IReadOnlyDictionary<string, bool> Found = Support.Programs.All.ToDictionary(t => t, _ => true);

    private static SetupSettings On => SetupSettings.Empty with
    {
        Stored = true, Tools = Support.Programs.All.ToDictionary(t => t, _ => true), StartTools = true,
        Planner = PlannerId.Parse("example-pilot"), Member = MemberId.Parse("9000001"), Airline = AirlineSite.Parse("airline.example"),
        MakePlan = true, BookForMe = true, FileForMe = true, ConnectForMe = true, HandleTracker = true, SubmitReport = true,
    };

    private static IReadOnlyList<FlowLine> Lines(string way, SetupSettings s, bool keyed = true)
    {
        // The registry of its own: the gate is that of these settings.
        var plugins = Support.BuiltIns();
        plugins.SwitchedOn = p => s.HasOn(p);
        return FlowLines.For(plugins.Programs, way, s, Found, AppsFacts.None, [], keyed);
    }

    private static SetupSettings Unticked(string id) => On with { Tools = On.Tools.ToDictionary(t => t.Key, t => t.Key != id) };

    [Fact]
    public void No_line_of_a_flow_has_wayPoint_do_what_a_service_that_is_off_was_for()
    {
        foreach (var id in Services)
            foreach (var way in Support.Programs.Scenarios.Ids)
                foreach (var keyed in new[] { true, false })
                {
                    var uses = Support.Programs.Scenarios.Of(way);
                    var lines = Lines(way, On with { PluginsOff = [id] }, keyed);
                    if (id is "vamsys" or "simbrief" or "vatsim" && uses.InFlow().Concat([uses.Airline, uses.Planner, uses.Network]).Contains(id))
                        foreach (var line in lines) Assert.Empty(SwitchedOffWords.Promised(id, line.Does));
                    // Its own line says that it is off, claims nothing for wayPoint and has no switch.
                    foreach (var own in lines.Where(l => l.Id == id)) Assert.Equal((false, null, true, $"{own.Name} is switched off."), (own.ByWayPoint, own.Control, own.PluginOut, own.Does));
                    if (id == "adsblol") Assert.DoesNotContain(lines, l => l.Does.Contains("free source is used", StringComparison.Ordinal));
                }
    }

    /// <summary>What needs a service that is off is out with it, and nobody starts it.</summary>
    [Theory]
    [InlineData("vatsim", "vpilot")]
    [InlineData("vamsys", "pegasus")]
    public void What_needs_a_service_that_is_off_is_the_pilots(string off, string its)
    {
        var line = Lines(Tools.VamsysVatsim, On with { PluginsOff = [off] }).Single(l => l.Id == its);
        Assert.Equal((false, null, true), (line.ByWayPoint, line.Control, line.PluginOut));
        Assert.StartsWith("You ", line.Does);
    }

    /// <summary>With the planner off the booking stays wayPoint's; all that goes by the plan is the pilot's, with the switches as they are saved.</summary>
    [Fact]
    public void With_the_planner_off_the_booking_stays_and_what_needs_the_plan_says_so()
    {
        var lines = Lines(Tools.VamsysVatsim, On with { PluginsOff = ["simbrief"] }).ToDictionary(l => l.Id);
        Assert.Equal("wayPoint books the flight", lines["vamsys"].Does);
        Assert.Equal(["You file your plan while SimBrief is off", "wayPoint starts it; you press Connect", "You handle it while SimBrief is off", "You press Submit while SimBrief is off"],
            new[] { "vatsim", "vpilot", "pegasus", "report" }.Select(id => lines[id].Does));
        Assert.All(new[] { "pegasus", "report" }, id => Assert.Equal((true, false, false), (lines[id].Control!.On, lines[id].ByWayPoint, lines[id].PluginOut)));
    }

    /// <summary>By the other choice the booking is the pilot's while the planner is off, and its line says so.</summary>
    [Fact]
    public void With_the_other_choice_the_booking_is_the_pilots_while_the_planner_is_off()
    {
        var plugins = Support.BuiltIns();
        var s = On with { PluginsOff = ["simbrief"] };
        (plugins.SwitchedOn, plugins.Rules.BooksWithoutPlanner) = (p => s.HasOn(p), false);
        var line = FlowLines.For(plugins.Programs, Tools.VamsysOffline, s, Found, AppsFacts.None, [], true).Single(l => l.Id == "vamsys");
        Assert.Equal((false, "You book in vAMSYS, in wayPoint's window"), (line.ByWayPoint, line.Does));
    }

    /// <summary>"I've generated it" is kept over a restart: no plan is asked for again, and nothing that needs one.</summary>
    [Fact]
    public void The_pilots_word_for_the_plan_is_kept_over_a_restart()
    {
        var flow = Flow(Tools.SimBriefVatsim);
        var (result, effects) = flow.Done(AskId.MakePlan, Support.T0);
        Assert.Equal((Core.Session.CommandResult.Ok, "done"), (result, Ask(flow).State));
        var again = Flow(Tools.SimBriefVatsim);
        again.PlannerOff = false;
        again.Restore(null, null, [.. effects.Events.Select((e, i) => new Core.Recording.EventRow(i + 1, e.At, e.Kind, e.Detail, 1))]);
        Assert.Equal("done", Assert.Single(again.Asks()).State);
        Assert.False(again.ReadContext is { HasPlan: true, MakePlanSkipped: false });
        // With the planner on it is no press of the pilot's to close the ask by hand.
        var on = Flow(Tools.SimBriefVatsim);
        on.PlannerOff = false;
        Assert.Equal(Core.Session.CommandResult.AskClosed, on.Done(AskId.MakePlan, Support.T0).Result);
    }

    /// <summary>A tick alone takes nothing but the start: the lines are those of a wayPoint without switches for its plugins.</summary>
    [Fact]
    public void An_app_that_is_only_not_ticked_keeps_its_line_and_its_switches()
    {
        foreach (var id in Apps)
            foreach (var way in Support.Programs.Scenarios.Ids)
            {
                var s = Unticked(id);
                // Support's programs have no gate: they draw what was drawn before there was one.
                var before = FlowLines.For(Support.Programs, way, s, Found, AppsFacts.None, [], true);
                Assert.Equal(before, Lines(way, s));
                Assert.DoesNotContain(before, l => l.PluginOut);
            }
        var pegasus = Lines(Tools.VamsysVatsim, Unticked("pegasus")).Where(l => l.Id is "pegasus" or "report").ToList();
        Assert.Equal([("wayPoint handles it", true), ("wayPoint submits it in Pegasus", true)], pegasus.Select(l => (l.Does, l.Control!.On)));
    }

    /// <summary>In the state a program without its tick is told apart from a plugin that is switched off or lacks another.</summary>
    [Fact]
    public void A_missing_tick_is_told_apart_from_a_switch()
    {
        PluginUse Use(SetupSettings s, string id)
        {
            var plugins = Support.BuiltIns();
            plugins.SwitchedOn = p => s.HasOn(p);
            return plugins.Programs.Uses(s).Single(u => u.Id == id);
        }
        Assert.All(Apps, id => Assert.Equal((false, true, null), Said(Use(Unticked(id), id))));
        Assert.All(Services, id => Assert.Equal((false, false, null), Said(Use(On with { PluginsOff = [id] }, id))));
        Assert.Equal((false, false, "needs VATSIM"), Said(Use(On with { PluginsOff = ["vatsim"] }, "vpilot")));
        Assert.Equal((false, false, "needs VATSIM"), Said(Use(Unticked("vpilot") with { PluginsOff = ["vatsim"] }, "vpilot")));
        Assert.Equal((true, false, null), Said(Use(On, "vpilot")));

        static (bool, bool, string?) Said(PluginUse use) => (use.On, use.Unticked, use.Reason);
    }

    private static PlanFlow Flow(string way) => new("flight", new(way, "XEXA", "XEXB", Support.T0), [], plugins: SimBriefPlugged.Quiet) { PlannerOff = true };

    private static AskView Ask(PlanFlow flow) => flow.Asks().Single(a => a.Id == "makePlan");

    /// <summary>The ask for the plan at every step its window or the booking's can stand at.</summary>
    [Fact]
    public void With_the_planner_off_no_sentence_of_the_plan_or_the_booking_has_wayPoint_read_one()
    {
        List<string> lines = [];
        foreach (var at in Enum.GetValues<MakingAt>().Cast<MakingAt?>().Append(null).Where(a => a != MakingAt.Pressed))
            foreach (var pressed in new[] { false, true })
            {
                var flow = Flow(Tools.SimBriefOffline);
                if (pressed) flow.Press(Support.T0);
                (flow.OpensWindow, flow.Making) = (true, at is { } a ? new(a) : null);
                var ask = Ask(flow);
                Assert.Equal((null, null, null), (ask.Window, ask.Open, ask.Differs));
                lines.Add(ask.Line);
            }
        Assert.Equal(["SimBrief is switched off, so wayPoint reads no plan. Make your own, then press I've generated it to go on."], lines.Distinct());
        foreach (var at in Enum.GetValues<BookingAt>().Cast<BookingAt?>().Append(null))
            foreach (var (window, pressed) in new[] { (false, false), (true, false), (true, true) })
            {
                var flow = Flow(Tools.VamsysOffline);
                (flow.BooksInWindow, flow.BookPressed, flow.Booking) = (window, pressed, at is { } a ? new(a) : null);
                lines.Add(Ask(flow).Line);
            }
        Assert.All(lines, line => Assert.Empty(SwitchedOffWords.Promised("simbrief", line)));
        Assert.All(lines, line => Assert.DoesNotContain("SimBrief on", line, StringComparison.Ordinal));
        Assert.True(lines.Distinct().Count() > 30);
    }

    /// <summary>A plan that was looked for before the switch leaves nothing behind that asks to be read again.</summary>
    [Fact]
    public void A_look_for_the_plan_before_the_switch_is_not_spoken_of_after_it()
    {
        var flow = Flow(Tools.SimBriefOffline);
        flow.PlannerOff = false;
        flow.Read(new PlanAnswer.NoAnswer("timeout"), Support.T0);
        Assert.Contains("again", Ask(flow).Line);
        flow.PlannerOff = true;
        Assert.Equal((false, "SimBrief is switched off, so wayPoint reads no plan. Make your own, then press I've generated it to go on."), (Ask(flow).Stalled, Ask(flow).Line));
    }

    /// <summary>The press already made is still waited for, and said so.</summary>
    [Fact]
    public void A_plan_pressed_before_the_switch_is_still_waited_for()
    {
        var flow = Flow(Tools.SimBriefOffline);
        flow.Press(Support.T0);
        (flow.PressedInThisRun, flow.Making) = (true, new(MakingAt.Pressed));
        Assert.Equal(("working", "wayPoint pressed Generate and waits for SimBrief's plan. Nothing to press."), (Ask(flow).Window, Ask(flow).Line.Replace("Generate Flight", "Generate", StringComparison.Ordinal)));
    }
}
