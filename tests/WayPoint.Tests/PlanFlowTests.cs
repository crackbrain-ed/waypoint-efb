using WayPoint.Tests.Plugins;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed partial class PlanFlowTests
{
    private const string Id = "0123456789abcdef0123";
    private static readonly string Static = SimBriefAddress.StaticId(Id);
    private static readonly StartInfo Typed = new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0));
    private static readonly string[] All = [ProgramId.SimBrief, ProgramId.ActiveSky, ProgramId.Msfs2024, ProgramId.Gsx, ProgramId.Any2Gsx];

    private static PlanFlow Flow(params string[] tools) => new(Id, Typed, tools.Length == 0 ? All : tools, plugins: BuiltIns());
    private static AskView Ask(PlanFlow flow, string id) => flow.Asks().Single(a => a.Id == id);
    private static SimSample AtStand => Ground();
    private static Answer<LoadingStatus> Status(long ofp) => Answer.Of(new LoadingStatus("Preparation", ofp == 0 ? null : $"{ofp}"));

    private static PlanFlow Picked(params string[] tools)
    {
        var flow = Flow(tools);
        flow.Read(Plans.Read("matching.json", Static), At(40));
        return flow;
    }

    [Fact]
    public void A_plan_made_after_start_with_matching_airports_is_tonights()
    {
        var plan = Plans.Read("matching.json", "someone-else").Plan;
        Assert.IsType<Verdict.Tonights>(TonightsPlan.Judge(plan, Typed, Static, []));
        Assert.IsType<Verdict.NotTonights>(TonightsPlan.Judge(plan, Typed with { At = At(60) }, Static, []));
        Assert.IsType<Verdict.NotTonights>(TonightsPlan.Judge(plan, Typed with { At = plan.MadeAt }, Static, []));
        Assert.IsType<Verdict.Tonights>(TonightsPlan.Judge(plan with { StaticId = Static }, Typed with { At = At(600) }, Static, []));
    }

    [Fact]
    public void A_cancelled_flights_plan_is_never_tonights()
    {
        var plan = Plans.Read("matching.json", "wp-gone").Plan;
        var gone = new WayPoint.Core.Recording.CancelledFlight(At(100), "wp-gone", false, []);
        Assert.IsType<Verdict.Cancelled>(TonightsPlan.Judge(plan, Typed, Static, [gone]));
        Assert.IsType<Verdict.Cancelled>(TonightsPlan.Judge(plan with { StaticId = Static }, Typed, Static,
            [gone with { RequestIds = [plan.RequestId] }]));
        // A flight without an airline owns no booking, so it blocks none by its time.
        Assert.IsType<Verdict.Tonights>(TonightsPlan.Judge(plan with { StaticId = "other" }, Typed, Static, [gone]));
    }

    /// <summary>A second plan is made by mistake where the words forget wayPoint's own press, or name one that never was.</summary>
    [Theory]
    [InlineData("failed", "The plan was not read")]
    [InlineData("cut off", "The plan is not read yet")]
    [InlineData("two", "Two plans fit this flight")]
    [InlineData("none", "The new plan isn't there yet")]
    [InlineData("still the old one", "The new plan isn't there yet")]
    [InlineData("older", "SimBrief has an older plan")]
    [InlineData("cancelled", "SimBrief has an older plan")]
    [InlineData("cancelled, another route", "The new plan isn't there yet")]
    [InlineData("chosen is gone", "The plan you chose isn't the latest any more")]
    [InlineData("untagged", "The new plan isn't there yet")]
    [InlineData("unsure", "Is this your booking's plan?")]
    [InlineData("unsure, another route", "The new plan isn't there yet")]
    public void Every_plan_that_is_not_there_names_wayPoints_press_only_after_one(string state, string title)
    {
        var flow = NotThere(state);
        var planner = state is "two" or "none" ? "Example Planner" : "SimBrief";
        string[] ofPress = ["wayPoint does not generate", "only if it is missing", $"look in {planner} first"];
        var before = Ask(flow, "makePlan");
        Assert.Equal(title, before.Title);
        Assert.Matches("(press I've (generated|booked) it|[Pp]ress Use this plan)", before.Line);
        Assert.All(ofPress, words => Assert.DoesNotContain(words, before.Line));
        flow.Press(At(700));
        var after = Ask(flow, "makePlan");
        Assert.Equal(title, after.Title);
        Assert.Contains(ofPress[0], after.Line);
        Assert.True(after.Line.Contains(ofPress[1]) || after.Line.Contains(ofPress[2]), after.Line);
    }

    private static PlanFlow NotThere(string state)
    {
        if (state == "two") return ExamplePlannerTests.Pressed($"{ExamplePlannerTests.Good("a")}\n{ExamplePlannerTests.Good("b", made: 70)}").Flow;
        if (state == "none") return ExamplePlannerTests.Pressed(ExamplePlannerTests.Good(off: 4 * 3600)).Flow;
        var late = Typed with { At = At(600), To = state is "still the old one" || state.EndsWith("another route") ? "XEXD" : "XEXB" };
        if (state is "untagged" || state.StartsWith("unsure")) late = late with { Scenario = Tools.VamsysOffline };
        var flow = new PlanFlow(Id, late, [], state == "chosen is gone" ? new("X-EXMP", "XTWN", null, At(3600), PlanId: "900000009") : null,
            cancelled: state.StartsWith("cancelled") ? [new CancelledFlight(At(700), "wp-gone", false, [])] : [],
            plugins: state.StartsWith("unsure") ? TestPlugin.Started([new WayPoint.Plugins.SimBrief.SimBriefPlugin()]).Registry : BuiltIns());
        flow.Read(state is "failed" or "cut off" ? new PlanAnswer.NotFound() : Plans.Read("matching.json", "wp-gone"), At(710));
        if (state == "cut off")
        {
            flow.Checking();
            flow.Idle();
        }
        return flow;
    }

    [Theory]
    [InlineData("stopped Dispatch at 10:01Z", 60)]
    [InlineData("stopped Dispatch at 10:08Z", 480, 300, 10)]
    [InlineData("pressed Dispatch", 10)]
    [InlineData("pressed Dispatch", 20, 10)]
    public void An_older_plan_names_only_a_stop_that_came_after_it(string says, params int[] stops)
    {
        var flow = new PlanFlow(Id, Typed with { At = At(600) }, All, cancelled: stops.Select(at => new CancelledFlight(At(at), "wp-gone", false, [])).ToList(), plugins: BuiltIns());
        flow.Read(Plans.Read("matching.json", "wp-gone"), At(610));
        Assert.Equal($"XEXA to XEXB, made 10:00Z, before you {says}. If it is this flight's, press Use this plan.", Ask(flow, "makePlan").Line);
    }

    [Fact]
    public void An_older_plan_is_not_tonights_even_with_other_airports()
    {
        var flow = Flow();
        flow.Read(Plans.Read("older.json"), At(1));
        Assert.Null(flow.Plan);
        Assert.Equal("notTonights", flow.ReadView.Latest!.Verdict);
        Assert.IsType<Verdict.NotTonights>(TonightsPlan.Judge(Plans.Read("older.json").Plan, Typed with { To = "XEXD" }, Static, []));
    }

    [Fact]
    public void Tonights_with_another_destination_differs_and_names_both()
    {
        var flow = Flow();
        flow.Read(Plans.Read("differs.json", Static), At(40));
        var check = flow.Checks().Single(c => c.Id == "tonights");
        Assert.Equal(("differs", "plan to XEXD, you typed XEXB"), (check.State, check.Note));
        Assert.Equal("current", Ask(flow, "makePlan").State);
    }

    [Fact]
    public void The_first_picked_plan_stays_and_a_newer_read_only_raises_wait()
    {
        var flow = Picked();
        flow.Skip(AskId.LoadAtOrigin, At(41));
        flow.Read(Plans.Read("made-again.json", Static), At(50));
        Assert.Equal("900000002", flow.Plan!.RequestId);
        Assert.Equal("900000004", flow.ReadView.Latest!.RequestId);
        Assert.Equal("otherFlight", flow.ReadView.Status!.State);
    }

    [Fact]
    public void Make_the_plan_closes_seen_with_its_fact()
    {
        var flow = Flow();
        var effects = flow.Read(Plans.Read("matching.json", Static), At(40));
        Assert.Equal([EventKind.PlanPicked, EventKind.AskSeen], effects.Events.Select(e => e.Kind));
        var ask = Ask(flow, "makePlan");
        Assert.Equal(("seen", "Plan read, made 10:00Z, XEXA to XEXB."), (ask.State, ask.Fact));
        Assert.Equal("current", Ask(flow, "loadAtOrigin").State);
        Assert.Equal("Load the XTWN at XEXA", Ask(flow, "loadAtOrigin").Title);
    }

    [Fact]
    public void Load_at_origin_closes_within_5_nm_on_the_ground_with_a_flight_loaded()
    {
        var flow = Picked();
        flow.Sample(AtStand, false, At(41));
        Assert.Equal("current", Ask(flow, "loadAtOrigin").State);
        flow.Sample(AtStand with { OnGround = false }, true, At(42));
        Assert.Equal("current", Ask(flow, "loadAtOrigin").State);
        flow.Sample(AtStand, true, At(43));
        Assert.Equal("seen", Ask(flow, "loadAtOrigin").State);
        Assert.Equal("matches", flow.Checks().Single(c => c.Id == "atOrigin").State);
    }

    [Fact]
    public void Load_at_origin_differs_beyond_5_nm_and_says_the_distance()
    {
        var flow = Picked();
        flow.Sample(Ground(lat: -35.5), true, At(41));
        var check = flow.Checks().Single(c => c.Id == "atOrigin");
        Assert.Equal(("differs", "30 NM from XEXA"), (check.State, check.Note));
        Assert.Equal("current", Ask(flow, "loadAtOrigin").State);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Load_at_origin_without_coordinates_is_a_done_ask_and_cant_tell(string lineEnd)
    {
        var json = JsonNode.Parse(Plans.Read("matching.json", Static).Raw.ReplaceLineEndings(lineEnd))!;
        var origin = json["origin"]!.AsObject();
        Assert.True(origin.Remove("pos_lat"));
        Assert.True(origin.Remove("pos_long"));
        var raw = json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).ReplaceLineEndings(lineEnd);
        var flow = Flow();
        flow.Read(new PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), At(40));
        flow.Sample(AtStand, true, At(41));
        Assert.Equal(("current", "done"), (Ask(flow, "loadAtOrigin").State, Ask(flow, "loadAtOrigin").Kind));
        Assert.Equal("cantTell", flow.Checks().Single(c => c.Id == "atOrigin").State);
        Assert.Equal(CommandResult.Ok, flow.Done(AskId.LoadAtOrigin, At(42)).Result);
        Assert.Equal("done", Ask(flow, "loadAtOrigin").State);
    }

    [Fact]
    public void Not_this_time_on_make_the_plan_drops_the_plan_asks_and_reads()
    {
        var flow = Flow();
        flow.Skip(AskId.MakePlan, At(1));
        Assert.Equal(("makePlan", "skipped"), (Assert.Single(flow.Asks()).Id, flow.Asks()[0].State));
        Assert.True(flow.ReadContext.MakePlanSkipped);
        Assert.Equal(CommandResult.AskClosed, flow.Skip(AskId.MakePlan, At(2)).Result);
        Assert.Equal(CommandResult.NoAsk, flow.Skip(AskId.LoadAtOrigin, At(2)).Result);
    }

    [Fact]
    public void GSX_states_map_to_words_and_done_is_latched()
    {
        var flow = Picked();
        LoadingView After(int boarding, int refuel, int boarded = 0)
        {
            flow.Sample(AtStand.Own("gsx.boarding", boarding).Own("gsx.refuel", refuel).Own("gsx.boarded", boarded), true, At(50));
            return flow.Loading()!;
        }
        Assert.Equal(("Not yet", "Called in GSX"), (After(1, 4).Boarding.Words, flow.Loading()!.Refuel.Words));
        Assert.Equal("called", After(1, 4).Refuel.State);
        Assert.Equal(("running", (int?)10, (int?)120), (After(5, 5, 10).Boarding.State, flow.Loading()!.Boarded, flow.Loading()!.PaxPlanned));
        Assert.Equal("done", After(6, 6, 120).Boarding.State);
        Assert.Equal(("done", "done"), (After(1, 1).Boarding.State, flow.Loading()!.Refuel.State));
        // The count goes back to 0 at pushback, and may do so while the state is still at done.
        Assert.Equal(((int?)120, (int?)120), (flow.Loading()!.Boarded, After(6, 6).Boarded));
        // Done with no count ever read is not "0 on board", nor what stood there before it was called off.
        flow.SimGone();
        Assert.Null(After(6, 6).Boarded);
        flow.SimGone();
        After(5, 5, 90);
        After(1, 5, 90);
        Assert.Equal(((int?)0, (int?)null), (After(5, 5).Boarded, After(6, 6).Boarded));
    }

    [Theory]
    [InlineData("5:180 5:10 5:120 6:120", 120)]
    [InlineData("5:180 5:10 5:120 6:0", 120)]
    [InlineData("5:165 6:165 5:20 5:120 6:120", 120)]
    [InlineData("5:165 6:165 1:0 5:0 5:20 5:120 6:0 1:0", 120)]
    [InlineData("5:110 6:120 6:0 1:0", 120)]
    [InlineData("5:110 0:0 5:0 6:0", 110)]
    public void The_count_held_is_this_boardings_own(string series, int held)
    {
        var flow = Picked();
        foreach (var one in series.Split(' ').Select(x => x.Split(':').Select(int.Parse).ToArray()))
            flow.Sample(AtStand.Own("gsx.boarding", one[0]).Own("gsx.boarded", one[1]), true, At(50));
        Assert.Equal(("done", (int?)held), (flow.Loading()!.Boarding.State, flow.Loading()!.Boarded));
    }

    [Fact]
    public void GSX_zero_is_cant_tell_and_absent_outside_the_flow()
    {
        var flow = Picked();
        flow.Sample(AtStand.Own("gsx.boarding", 0).Own("gsx.refuel", 0), true, At(50));
        Assert.Equal("cantTell", flow.Loading()!.Boarding.State);
        Assert.Equal("absent", Picked(ProgramId.Any2Gsx).Loading()!.Boarding.State);
        Assert.Null(Picked(ProgramId.SimBrief).Loading());
    }

    [Fact]
    public void Fuel_is_given_only_once_a_GSX_refuel_proved_it_rising()
    {
        // Risk 1: a figure that is not the aircraft's own is never shown as loaded.
        double? Fuel(PlanFlow flow, int refuel, double kg, int t)
        {
            flow.Sample(AtStand.Own("gsx.refuel", refuel).Own("gsx.boarding", 1) with { FuelKg = kg }, true, At(t));
            return flow.Loading()!.FuelNowKg;
        }
        var flat = Picked();
        Assert.Null(Fuel(flat, 1, 3000, 50));
        Assert.Null(Fuel(flat, 4, 3000, 51));
        Assert.Null(Fuel(flat, 5, 3000, 52));
        Assert.Null(Fuel(flat, 5, 3049, 53));
        Assert.Null(Fuel(flat, 6, 3049, 54));

        var falling = Picked();
        Assert.Null(Fuel(falling, 5, 3000, 50));
        Assert.Null(Fuel(falling, 5, 2900, 51));
        Assert.Null(Fuel(falling, 6, 2800, 52));

        var rising = Picked();
        Assert.Null(Fuel(rising, 1, 3000, 49));
        Assert.Null(Fuel(rising, 4, 3000, 50));
        Assert.Equal(3050, Fuel(rising, 5, 3050, 51));
        Assert.Equal(5200, Fuel(rising, 6, 5200, 52));
        // More than planned is shown as it is; the target stays the plan's block fuel.
        Assert.Equal(9000, Fuel(rising, 6, 9000, 53));
        var blockFuel = Plans.Read("matching.json", Static).Plan.Fuel.RampKg;
        Assert.NotNull(blockFuel);
        Assert.Equal(blockFuel, rising.Loading()!.FuelPlanKg);
        // Done is latched, and a fuel figure lost says nothing.
        rising.Sample(AtStand.Own("gsx.refuel", 1) with { FuelKg = null }, true, At(54));
        Assert.Null(rising.Loading()!.FuelNowKg);

        // Seen first when already done: nothing to measure the rise against.
        var late = Picked();
        Assert.Null(Fuel(late, 6, 5200, 50));
        // Without GSX there is no refuel to prove it.
        var any2Only = Picked(ProgramId.Any2Gsx);
        any2Only.Sample(AtStand.Own("gsx.refuel", 5) with { FuelKg = 3000 }, true, At(50));
        any2Only.Sample(AtStand.Own("gsx.refuel", 5) with { FuelKg = 5000 }, true, At(51));
        Assert.Null(any2Only.Loading()!.FuelNowKg);
        // A new flight forgets the fuel the refuel began with.
        rising.SimGone();
        Assert.Null(Fuel(rising, 6, 9000, 60));
    }

    [Fact]
    public void A_refuel_called_off_and_called_again_begins_again()
    {
        var flow = Picked();
        double? Fuel(int refuel, double kg, int t)
        {
            flow.Sample(AtStand.Own("gsx.refuel", refuel).Own("gsx.boarding", 1) with { FuelKg = kg }, true, At(t));
            return flow.Loading()!.FuelNowKg;
        }
        Assert.Null(Fuel(4, 3000, 50));
        Assert.Null(Fuel(1, 3000, 51));
        Assert.Null(Fuel(1, 3100, 52));
        Assert.Null(Fuel(5, 3100, 53));
        Assert.Equal(3150, Fuel(5, 3150, 54));
    }

    [Theory]
    [InlineData("engines")]
    [InlineData("airborne")]
    [InlineData("brake")]
    public void Once_loading_ended_the_fuel_is_held_as_it_was(string moved)
    {
        var flow = Picked();
        var parked = AtStand.Own("gsx.boarding", 5) with { ParkingBrakeSet = true };
        flow.Sample(parked.Own("gsx.refuel", 5) with { FuelKg = 3000 }, true, At(50));
        flow.Sample(parked.Own("gsx.refuel", 6) with { FuelKg = 5000 }, true, At(51));
        flow.Sample(parked.Own("gsx.refuel", 6).Own("gsx.boarding", 6) with { FuelKg = 5000 }, true, At(52));
        Assert.Equal(5000, flow.Loading()!.FuelNowKg);
        SimSample Moved(double kg) => (moved switch
        {
            "engines" => parked with { EnginesRunning = [true, false, null, null], FuelKg = kg },
            "airborne" => parked with { OnGround = false, FuelKg = kg },
            _ => parked with { ParkingBrakeSet = null, FuelKg = kg },
        }).Own("gsx.refuel", 1).Own("gsx.boarding", 1);
        flow.Sample(Moved(4990), true, At(53));
        Assert.Equal(4990, flow.Loading()!.FuelNowKg);
        flow.Sample(Moved(4600), true, At(54));
        flow.Sample(parked with { FuelKg = 4900 }, true, At(55));
        Assert.Equal(4990, flow.Loading()!.FuelNowKg);
        // A new flight starts loading again.
        flow.SimGone();
        flow.Sample(parked.Own("gsx.refuel", 5) with { FuelKg = 3000 }, true, At(60));
        flow.Sample(parked.Own("gsx.refuel", 5) with { FuelKg = 3200 }, true, At(61));
        Assert.Equal(3200, flow.Loading()!.FuelNowKg);
    }

    /// <summary>K28.4: a brake the pilot's own file says was set and released ends no loading; the built-in's does.</summary>
    [Theory]
    [InlineData(true, 4600d)]
    [InlineData(false, 5000d)]
    public void The_pilots_own_file_ends_no_loading(bool own, double fuel)
    {
        var made = Plugins.AircraftProfileTests.Profile();
        var profile = own ? made with { Own = "0A" } : made;
        var reader = new WayPoint.Core.Plugins.AircraftReader(null) { Profiles = new([profile]) };
        var flow = Picked();
        void Feed(int t, int brake, double kg) => flow.Sample(reader.Read((AtStand with { AtcModel = "XTWN", AircraftTitle = "Example Twin", FuelKg = kg })
            .Own("gsx.refuel", 6).Own("gsx.boarding", 6) is var s ? s with { Declared = new Dictionary<string, double>(s.Declared) { [profile.KeyOf("brake")] = brake } } : s), true, At(t));
        flow.Sample(AtStand.Own("gsx.refuel", 5).Own("gsx.boarding", 5) with { FuelKg = 3000 }, true, At(50));
        Feed(51, 1, 5000);
        Feed(52, 0, 5000);
        Feed(53, 0, 4600);
        Assert.Equal(fuel, flow.Loading()!.FuelNowKg);
    }

    [Fact]
    public void Loading_does_not_end_before_boarding_is_done()
    {
        var flow = Picked();
        flow.Sample(AtStand.Own("gsx.refuel", 5).Own("gsx.boarding", 5) with { FuelKg = 3000 }, true, At(50));
        flow.Sample(AtStand.Own("gsx.refuel", 5).Own("gsx.boarding", 5) with { FuelKg = 3500, EnginesRunning = [true, null, null, null] }, true, At(51));
        flow.Sample(AtStand.Own("gsx.refuel", 5).Own("gsx.boarding", 5) with { FuelKg = 3600 }, true, At(52));
        Assert.Equal(3600, flow.Loading()!.FuelNowKg);
    }

    [Theory]
    [InlineData(5, 0, null)]
    [InlineData(5, 101, null)]
    [InlineData(5, -1, null)]
    [InlineData(5, null, null)]
    [InlineData(5, 1, 1)]
    [InlineData(5, 100, 100)]
    [InlineData(4, 40, null)]
    [InlineData(1, 40, null)]
    public void Cargo_is_a_percent_only_from_1_to_100_while_boarding_runs(int boarding, int? cargo, int? expected)
    {
        // Risk 2: an absent variable reads 0 and must not show "0 %" for ever.
        var flow = Picked();
        flow.Sample(AtStand.Own("gsx.boarding", boarding).Own("gsx.cargo", cargo), true, At(50));
        Assert.Equal(expected, flow.Loading()!.CargoPercent);
    }

    [Fact]
    public void Cargo_is_done_when_boarding_is_done_only_if_it_was_read()
    {
        var read = Picked();
        read.Sample(AtStand.Own("gsx.boarding", 5).Own("gsx.cargo", 60), true, At(50));
        read.Sample(AtStand.Own("gsx.boarding", 6).Own("gsx.cargo", 0), true, At(51));
        Assert.Equal(100, read.Loading()!.CargoPercent);
        read.SimGone();
        read.Sample(AtStand.Own("gsx.boarding", 6).Own("gsx.cargo", 0), true, At(52));
        Assert.Null(read.Loading()!.CargoPercent);

        var never = Picked();
        never.Sample(AtStand.Own("gsx.boarding", 5).Own("gsx.cargo", 0), true, At(50));
        never.Sample(AtStand.Own("gsx.boarding", 6).Own("gsx.cargo", 0), true, At(51));
        Assert.Equal(("done", (int?)null), (never.Loading()!.Boarding.State, never.Loading()!.CargoPercent));
        // Passengers and "Called" as before.
        var called = Picked();
        called.Sample(AtStand.Own("gsx.boarding", 4).Own("gsx.cargo", 30), true, At(50));
        Assert.Equal(("called", (int?)null), (called.Loading()!.Boarding.State, called.Loading()!.CargoPercent));
    }

    [Fact]
    public void Nothing_in_the_source_commands_GSX_or_Any2GSX()
    {
        // Risk 3: wayPoint reads GSX and Any2GSX and never triggers, picks or hands over control.
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var src = Path.Combine(root!.FullName, "src");
        Assert.True(Directory.Exists(Path.Combine(src, "WayPoint.Core")), src);
        var hits = Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(p => p is "node_modules" or "bin" or "obj" or "dist"))
            .Where(f => Path.GetExtension(f) is ".cs" or ".ts" or ".tsx" or ".js" or ".json" or ".html")
            .Where(f => File.ReadAllText(f) is var text && Commands.IsMatch(text))
            .ToList();
        Assert.Empty(hits);
        Assert.All(new[] { "\"service.trigger\"", "'menu.pick'", "\"menu.open\"", "gate.select", "settings.set\"", "command.run", "http://localhost:1/v1/external/x" }, c => Assert.Matches(Commands, c));
    }

    /// <summary>The words that command. A menu's own properties in code are not: those of the wire stand in quotes.</summary>
    private static readonly System.Text.RegularExpressions.Regex Commands =
        new(@"service\.trigger|menu\.pick|[""'`]menu\.|gate\.select|settings\.set\b|command\.run\b|/v1/external");

    [Fact]
    public void Planned_times_are_the_estimates_and_the_navlog_tops()
    {
        var times = PlanTimes.From(Plans.Read("matching.json").Plan);
        Assert.Equal(DateTimeOffset.Parse("2026-01-10T10:08:00Z"), times.TakeOff);
        Assert.Equal(DateTimeOffset.Parse("2026-01-10T10:20:15Z"), times.TopOfClimb);
        Assert.Equal(DateTimeOffset.Parse("2026-01-10T10:28:30Z"), times.TopOfDescent);
    }

    [Fact]
    public void A_real_form_plan_gives_both_tops_and_every_fix_time()
    {
        var plan = Plans.Read("matching.json").Plan;
        Assert.Contains("\"est_time_enroute\": \"00:35:00\"", Plans.Text("matching.json"));
        Assert.Equal([0, 300, 735, 1010, 1170, 1230, 1650, 1950], plan.Fixes.Select(f => f.SecondsFromTakeOff!.Value));
        var times = PlanTimes.From(plan);
        Assert.NotNull(times.TopOfClimb);
        Assert.NotNull(times.TopOfDescent);
    }

    [Fact]
    public void The_aircraft_is_placed_on_the_plan_route()
    {
        var plan = Plans.Read("matching.json").Plan;
        var place = Assert.IsType<RoutePlace>(PlanRoute.Place(plan, -35, -23.4, 420, At(0)));
        Assert.Equal("XAAAC", place.Next!.Ident);
        Assert.Equal("XEXB", place.LastIdent);
        Assert.InRange(place.ToGoNm, 117, 122);
        Assert.InRange(place.TodNm!.Value, 40, 45);
        // By the plan's times of the top of climb, XAAAC and the top of descent.
        Assert.Equal((1230 - (735 + 0.32 / 0.62 * 275)) / 60, place.TodMinutes!.Value, 1);
        Assert.Null(place.TocNm);
        Assert.Equal(25000, place.PlannedLevelFt);
        Assert.Equal(6300 - 900, place.PlanFuelHereKg);
        Assert.Equal(3, place.Upcoming.Count);
    }

    [Theory]
    [InlineData(4d, 4d)]
    [InlineData(0.5, 0.5)]
    [InlineData(0d, 1d)]
    [InlineData(null, 1d)]
    public void Every_minute_and_time_of_the_place_is_the_pilots(double? rate, double faster)
    {
        var plan = Plans.Read("matching.json").Plan;
        RoutePlace At_(double lon, double? simRate) => Assert.IsType<RoutePlace>(PlanRoute.Place(plan, -35, lon, 420, At(0), simRate));
        IEnumerable<double> Told(RoutePlace p) => new[]
        {
            p.Next!.Minutes, p.ToGoMinutes, p.TodMinutes, p.TocMinutes, p.Upcoming[^1].Minutes,
            (p.LandingAbout - At(0))?.TotalMinutes, (p.TodAbout - At(0))?.TotalMinutes, (p.TocAbout - At(0))?.TotalMinutes,
        }.Select(m => m!.Value);
        Assert.All(Told(At_(-24.9, null)).Zip(Told(At_(-24.9, rate))), p => Assert.Equal(p.First / faster, p.Second, 3));
        Assert.Equal(120 / 420d * 60 / faster, PlanRoute.Minutes(120, 420, rate)!.Value, 6);
        Assert.Null(PlanRoute.Minutes(120, 20, 4));
    }

    /// <summary>The plan is 35 minutes in the air. The take-off is a little before midnight.</summary>
    [Fact]
    public void In_the_air_the_times_ahead_are_the_plans_moved_by_the_take_off_and_by_what_was_gained_or_lost()
    {
        var plan = Plans.Read("matching.json").Plan;
        var off = DateTimeOffset.Parse("2026-01-10T23:50:00Z");
        RoutePlace At_(double lon, double minutes, double kt, double? takeOffKt = null) => Assert.IsType<RoutePlace>(PlanRoute.Place(plan, -35, lon, kt, off.AddMinutes(minutes), takeOffKt: takeOffKt));
        double Landing(RoutePlace p) => (p.LandingAbout!.Value - off).TotalMinutes;
        // Slow in the climb, where the plan has it; then 10 minutes late after a hold, and 3 early.
        for (var lon = -24.96; lon < -23.8; lon += 0.05)
        {
            var planned = PlanRoute.Planned(plan).Where(p => p.Lon >= lon).Min(p => p.SecondsFromTakeOff)!.Value / 60;
            var place = At_(lon, planned, 160);
            Assert.InRange(Landing(place), 33, 37);
            Assert.InRange((place.TocAbout!.Value - off).TotalMinutes, 11, 14);
            Assert.InRange((place.TodAbout!.Value - off).TotalMinutes, 19, 22);
        }
        Assert.Equal(45, Landing(At_(-24.4, 15, 230)), 1);
        Assert.Equal(32, Landing(At_(-23.1, 13.8333, 480)), 1);
        // The near miles go by the speed of now.
        Assert.Equal(At_(-24.8, 1.5, 200).Next!.DistanceNm / 200 * 60, At_(-24.8, 1.5, 200).Next!.Minutes!.Value, 3);
        // Past the top it slows down from the speed of now to the one it took off at. Slower than that, it goes on as it is.
        Assert.Equal(At_(-21.7, 27.5, 250, 150).ToGoNm / 200 * 60, At_(-21.7, 27.5, 250, 150).ToGoMinutes!.Value, 3);
        Assert.Equal(At_(-21.7, 27.5, 120, 150).ToGoNm / 120 * 60, At_(-21.7, 27.5, 120, 150).ToGoMinutes!.Value, 3);
        // The speed low in the climb says nothing of the descent.
        Assert.Equal(At_(-24.4, 5, 160, 150).LandingAbout, At_(-24.4, 5, 300, 150).LandingAbout);
        // A plan without times has the speed of now.
        foreach (var none in new double?[] { null, 0 })
        {
            var bare = plan with { Fixes = [.. plan.Fixes.Select(f => f with { SecondsFromTakeOff = none })] };
            var old = Assert.IsType<RoutePlace>(PlanRoute.Place(bare, -35, -23.4, 420, off));
            Assert.Equal((old.ToGoNm / 420 * 60, old.TodNm!.Value / 420 * 60), (old.ToGoMinutes!.Value, old.TodMinutes!.Value));
        }
    }

    /// <summary>On the equator, 840 miles: 110 to the top of climb, 620 level, 110 down.</summary>
    private static PlanSummary Long(double downMinutes, double levelKt = 414)
    {
        const double top = 24;
        var tod = top + 620 / levelKt * 60;
        var off = DateTimeOffset.Parse("2026-01-10T22:40:00Z");
        var plan = Plans.Read("matching.json").Plan;
        return plan with
        {
            Origin = new("XEXA", 0, 0), Destination = new("XEXB", 0, 14), Times = plan.Times with { EstOff = off, EstOn = off.AddMinutes(tod + downMinutes) },
            Fixes = [new("TOC", 0, 110 / 60d, 36000, top * 60, null), new("XAAAA", 0, 7, 36000, (top + 310 / levelKt * 60) * 60, null), new("TOD", 0, 730 / 60d, 36000, tod * 60, null),
                new("XAAAB", 0, 750 / 60d, 30000, (tod + 20 / 235d * 60) * 60, null)],
        };
    }

    private static double ToGo(PlanSummary plan, double nm, double kt, double? takeOffKt = 165, double? simRate = null) =>
        Assert.IsType<RoutePlace>(PlanRoute.Place(plan, 0, 14 - nm / 60, kt, At(0), simRate, takeOffKt: takeOffKt)).ToGoMinutes!.Value;

    /// <summary>Two flights that go down in about 20 minutes: one plan has 34 for it, the other 20.</summary>
    [Fact]
    public void The_time_to_go_is_right_in_cruise_and_down_to_the_landing_whatever_the_plan_has_for_the_way_down()
    {
        (double Nm, double Kt, double Lands)[] slowPlan = [(200, 420, 33), (120, 420, 21.5), (111, 420, 20.2), (109, 420, 19.8), (93, 420, 17.4), (76, 430, 15), (55, 410, 12), (35, 360, 9), (25, 245, 7), (13, 240, 4), (5, 180, 1.7)];
        (double Nm, double Kt, double Lands)[] fairPlan = [(200, 425, 32), (120, 470, 21), (111, 445, 20), (109, 445, 19.7), (80, 410, 15.5), (40, 330, 8.5), (20, 300, 5), (10, 255, 3)];
        foreach (var (plan, flown) in new[] { (Long(34), slowPlan), (Long(20, 456), fairPlan) })
        {
            foreach (var (nm, kt, lands) in flown)
                Assert.True(Math.Abs(ToGo(plan, nm, kt) - lands) <= 3, $"{nm} NM: {ToGo(plan, nm, kt):0.0} min, truly {lands}");
            // Over the top of descent at the speed it is flown at there.
            var (before, after) = (flown[2], flown[3]);
            Assert.InRange(ToGo(plan, before.Nm, before.Kt) - ToGo(plan, after.Nm, after.Kt) - (before.Lands - after.Lands), -2, 2);
        }
    }

    [Fact]
    public void Before_the_top_of_descent_the_time_to_go_does_not_hang_on_the_speed_of_the_moment()
    {
        foreach (var nm in new[] { 800d, 400, 120 })
            Assert.All(new[] { 230d, 520 }, kt => Assert.Equal(ToGo(Long(34), nm, 414), ToGo(Long(34), nm, kt), 6));
        // A mile flown in a second by the plan says nothing of its speed.
        var tiny = Long(34);
        var top = tiny.Fixes.Single(f => f.Ident == "TOD");
        tiny = tiny with { Fixes = [.. tiny.Fixes.Where(f => f != top && f.Ident != "XAAAB"), new("XAAAC", 0, 729 / 60d, 36000, top.SecondsFromTakeOff - 1, null), top, tiny.Fixes[^1]] };
        Assert.Equal(ToGo(Long(34), 400, 414), ToGo(tiny, 400, 414), 1);
    }

    [Fact]
    public void Past_the_top_of_descent_the_minutes_are_the_pilots_and_end_at_the_landing()
    {
        // The speed of now where the take-off was not seen.
        Assert.Equal(Geo.DistanceNm(0, 14 - 80 / 60d, 0, 14) / 420 * 60, ToGo(Long(34), 80, 420, takeOffKt: null), 6);
        foreach (var nm in new[] { 400d, 80 }) Assert.Equal(ToGo(Long(34), nm, 420) / 4, ToGo(Long(34), nm, 420, simRate: 4), 6);
        foreach (var nm in new[] { 120d, 80, 0 })
            Assert.Equal(ToGo(Long(34), nm, 420), PlanRoute.MinutesAhead(Long(34), 0, 14 - nm / 60, nm + 30, 420, null, 165)!.Value, 6);
    }

    /// <summary>A flight played every 10 seconds, with the plan's way down as it is mostly planned, too long and too short.</summary>
    [Theory]
    [InlineData(22, 414, 110, null)]
    [InlineData(34, 414, 110, null)]
    [InlineData(16, 414, 110, null)]
    // Another wind than planned.
    [InlineData(22, 470, 110, null)]
    [InlineData(22, 360, 110, null)]
    // Down early, and late.
    [InlineData(22, 414, 150, null)]
    [InlineData(34, 430, 90, null)]
    // Not seen to take off: the plan's times, and past the top the speed of now.
    [InlineData(22, 414, 110, "joined")]
    [InlineData(22, 414, 110, "no top")]
    [InlineData(22, 414, 110, "no times")]
    public void The_landing_time_does_not_jump_in_any_phase_of_a_flight(double planned, double cruise, double downAt, string? without)
    {
        var plan = Long(planned);
        if (without == "no top") plan = plan with { Fixes = [.. plan.Fixes.Where(f => f.Ident != "TOD")] };
        if (without == "no times") plan = plan with { Fixes = [.. plan.Fixes.Select(f => f with { SecondsFromTakeOff = null })] };
        double? takeOff = without == "joined" ? null : 160;
        var off = plan.Times.EstOff!.Value;
        List<(double Nm, double Kt, DateTimeOffset About)> told = [];
        var (nm, at) = (839d, off);
        for (; nm > 1; at = at.AddSeconds(10))
        {
            var kt = nm > 730 ? 160 + (cruise - 160) * (840 - nm) / 110 : nm > downAt ? cruise : Math.Sqrt(140 * 140 + (cruise * cruise - 140 * 140) * nm / downAt);
            var place = Assert.IsType<RoutePlace>(PlanRoute.Place(plan, 0, 14 - nm / 60, kt, at, takeOffKt: takeOff));
            Assert.Equal(at.AddMinutes(place.ToGoMinutes!.Value), place.LandingAbout);
            // ATC ahead is told by the same minutes.
            Assert.Equal(place.ToGoMinutes!.Value, PlanRoute.MinutesAhead(plan, 0, 14 - nm / 60, place.ToGoNm, kt, null, takeOff)!.Value, 6);
            Assert.True(place.Upcoming.Zip(place.Upcoming.Skip(1)).All(p => p.First.Minutes <= p.Second.Minutes));
            // The list ahead and the time to go name one landing.
            if (place.Upcoming[^1].Ident == "XEXB") Assert.Equal(place.ToGoMinutes!.Value, place.Upcoming[^1].Minutes!.Value, 6);
            told.Add((nm, kt, place.LandingAbout!.Value));
            nm -= kt / 360;
        }
        var climbs = without == "no times" ? 730 : 840;
        // At the top the speed that is flown takes over from the planned one.
        foreach (var (a, b) in told.Zip(told.Skip(1)).Where(p => p.First.Nm <= climbs && !(without == "joined" && p.First.Nm > 110 && p.Second.Nm <= 110)))
            Assert.True((b.About - a.About).Duration() < TimeSpan.FromMinutes(without is null && a.Nm > 110 && b.Nm <= 110 ? 2.5 : 0.5), $"{a.Nm:0} NM: {a.About:HH:mm:ss}, then {b.About:HH:mm:ss}");
        // Down 40 miles before the plan is a little slower than is told.
        if (without is null)
            foreach (var t in told.Where(t => t.Nm < 200)) Assert.True((t.About - at).Duration() < TimeSpan.FromMinutes(t.Nm > 110 && cruise is 470 or 360 ? 6 : downAt > 110 ? 4 : 3), $"{t.Nm:0} NM: {t.About:HH:mm:ss}, landed {at:HH:mm:ss}");
    }

    [Theory]
    [InlineData(-35, 90d, "XAAAC")]
    [InlineData(-35, null, "XAAAC")]
    // Flown back, or away to the side: none of them is ahead.
    [InlineData(-35, 270d, null)]
    // Cut short to the south: XAAAC is behind, and the one after it is not.
    [InlineData(-35.3, 190d, null)]
    [InlineData(-35.3, 120d, "XAAAD")]
    public void The_next_waypoint_is_never_one_behind_the_aircraft(double lat, double? track, string? next)
    {
        var plan = Plans.Read("matching.json").Plan;
        var place = Assert.IsType<RoutePlace>(PlanRoute.Place(plan, lat, -23.15, 420, At(0), trackDeg: track));
        Assert.Equal((next, next), (place.Next?.Ident, place.Upcoming.FirstOrDefault()?.Ident));
        Assert.NotNull(place.LandingAbout);
    }

    [Fact]
    public void A_time_at_the_destination_is_told_only_while_the_aircraft_can_be_seen_to_fly_there()
    {
        var plan = Plans.Read("matching.json").Plan with { Origin = new("XEXA", 0, 0), Destination = new("XEXB", 0, 15) };
        // A degree is 60 miles, and 8 minutes long.
        string Told(FlightStage stage, double feet, params double[] degrees) => ToldOf(plan, stage, feet, degrees);
        string ToldOf(PlanSummary plan, FlightStage stage, double feet, params double[] degrees)
        {
            var watch = new HeadingWatch();
            return string.Concat(degrees.Select((lon, i) =>
            {
                for (var m = 0; m < 8; m++) watch.Look(plan, Ground() with { Latitude = 0, Longitude = lon + (i + 1 < degrees.Length ? (degrees[i + 1] - lon) * m / 8 : 0), AltitudeFt = feet }, stage, 500, At((i * 8 + m) * 60));
                return watch.NotThere ? "-" : "+";
            }));
        }
        Assert.Equal("+++++", Told(FlightStage.Cruise, 35000, 5, 6, 7, 8, 9));
        // Back for more than 10 minutes and 50 miles, and on again.
        Assert.Equal("+--++", Told(FlightStage.Cruise, 35000, 5, 4, 3, 2, 3));
        Assert.Equal("---", Told(FlightStage.Descent, 9000, 1, 0.8, 0.6));
        Assert.Equal("+++", Told(FlightStage.Descent, 20000, 1, 1.1, 1.2));
        Assert.Equal("+++", Told(FlightStage.Approach, 3000, 14, 14.4, 14.8));
        Assert.Equal("---", Told(FlightStage.Approach, 3000, 1, 0.8, 0.6));
        Assert.Equal("+++", Told(FlightStage.Climb, 3000, 1, 0.8, 0.6));
        // Back to where it began: it flies away first, and only a landing elsewhere is another one.
        var round = plan with { Destination = plan.Origin };
        Assert.Equal("+++++", ToldOf(round, FlightStage.Cruise, 35000, 1, 2, 3, 2, 1));
        Assert.Equal("-++++", ToldOf(round, FlightStage.Approach, 3000, 0.6, 0.4, 0.3, 0.1, 0));
    }

    [Fact]
    public void The_stretch_goes_to_the_next_gate_with_the_plan_s_winds()
    {
        var plan = Plans.Read("matching.json").Plan;
        static string Said(RouteStretch? s) => s is null ? "none" : $"{s.Gate}: {string.Join(", ", s.Winds.Select(w => $"{w.Ident} {w.FromDeg}/{w.Kt}"))}";
        Assert.Equal("topOfClimb: XAAAA 250/8, XEXB 260/14, TOC 270/18".Replace("XEXB", plan.Fixes[1].Ident).Replace("XAAAA", plan.Fixes[0].Ident), Said(PlanRoute.Stretch(plan, plan.Origin.Lat, plan.Origin.Lon, climbing: true)));
        // In cruise a top of climb still ahead is no gate, and is not named.
        Assert.Equal($"topOfDescent: {plan.Fixes[0].Ident} 250/8, {plan.Fixes[1].Ident} 260/14, XAAAC 270/18, TOD 270/18", Said(PlanRoute.Stretch(plan, plan.Origin.Lat, plan.Origin.Lon, climbing: false)));
        Assert.Equal("topOfDescent: XAAAC 270/18, XAAAD 270/18, TOD 270/18", Said(PlanRoute.Stretch(plan, -35, -23.4, climbing: true)));
        var end = PlanRoute.Stretch(plan, plan.Destination.Lat, plan.Destination.Lon, climbing: false)!;
        Assert.Equal("landing", end.Gate);
        Assert.Null(PlanRoute.Stretch(plan, -33, -23.4, climbing: false));
        Assert.Null(PlanRoute.Stretch(plan, null, null, climbing: false));
    }

    [Fact]
    public void Three_waypoints_with_a_wind_are_named_and_the_others_counted()
    {
        var plan = Plans.Read("matching.json").Plan;
        PlanFix Fix(string ident, double lon, double? kt = 20) => plan.Fixes[0] with { Ident = ident, Lat = -35, Lon = lon, WindFromDeg = 270, WindSpeedKt = kt };
        (string, int) Said(params PlanFix[] fixes)
        {
            var s = PlanRoute.Stretch(plan with { Fixes = fixes }, -35, -24.95, climbing: false)!;
            return (string.Join(" ", s.Winds.Select(w => $"{w.Ident}{(w.Kt is null ? "?" : "")}")), s.More);
        }
        var start = Fix("START", -25);
        // B has no wind and takes no slot: A, C and D stand, B and E are the two more.
        Assert.Equal(("A C D TOD", 2), Said(start, Fix("A", -24.5), Fix("B", -24, null), Fix("C", -23.5), Fix("D", -23), Fix("E", -22.5), Fix("TOD", -22), Fix("Z", -21)));
        Assert.Equal(("A C D TOD", 0), Said(start, Fix("A", -24.5), Fix("C", -23.5), Fix("D", -23), Fix("TOD", -22), Fix("Z", -21)));
        // The gate keeps its place without one.
        Assert.Equal(("A TOD?", 0), Said(start, Fix("A", -24.5), Fix("TOD", -22, null), Fix("Z", -21)));
        Assert.Equal(("TOD?", 1), Said(start, Fix("A", -24.5, null), Fix("TOD", -22, null), Fix("Z", -21)));
    }

    [Fact]
    public void Off_the_route_is_cant_tell_and_slow_has_no_times()
    {
        var plan = Plans.Read("matching.json").Plan;
        Assert.Contains("50 NM", Assert.IsType<CantTellPlace>(PlanRoute.Place(plan, -33, -23.4, 420, At(0))).CantTell);
        Assert.IsType<CantTellPlace>(PlanRoute.Place(plan, null, null, 420, At(0)));
        var slow = Assert.IsType<RoutePlace>(PlanRoute.Place(plan, -35, -23.4, 10, At(0)));
        Assert.Null(slow.ToGoMinutes);
        Assert.Null(slow.LandingAbout);
    }

    /// <summary>TOC and TOD of the plan are at 23.72 W and 22.54 W. A plan that names neither says nothing of them.</summary>
    [Fact]
    public void The_route_says_which_top_is_behind()
    {
        var plan = Plans.Read("matching.json").Plan;
        (bool, bool)? Tops(double lon, PlanSummary? of = null) => PlanRoute.Ahead(of ?? plan, -35, lon) is { } at ? (at.TopOfDescentAhead, at.TopOfClimbBehind) : null;
        Assert.Equal((true, false), Tops(-24.95));
        Assert.Equal((true, true), Tops(-23.4));
        Assert.Equal((false, true), Tops(-21.5));
        Assert.Equal((false, false), Tops(-23.4, plan with { Fixes = [.. plan.Fixes.Where(f => f.Ident is not ("TOC" or "TOD"))] }));
        Assert.InRange(PlanRoute.Ahead(plan, -35, -23.4)!.ToGoNm, 117, 122);
        Assert.Null(PlanRoute.Ahead(plan, -33, -23.4));
        double? Miles(double lon, PlanSummary? of = null) => PlanRoute.Ahead(of ?? plan, -35, lon)!.TopOfDescentNm;
        Assert.Equal((true, true, true, true), (Miles(-24.95) is > 117 and < 120, Miles(-22.6) is > 2.5 and < 3.5, Miles(-22.54) is > -0.1 and < 0.1, Miles(-21.5) is > -53 and < -49));
        Assert.Null(Miles(-23.4, plan with { Fixes = [.. plan.Fixes.Where(f => f.Ident != "TOD")] }));
    }

    [Fact]
    public void Use_airports_rechecks_what_was_shown()
    {
        var flow = Flow();
        flow.Read(Plans.Read("differs.json", Static), At(40));
        Assert.Equal(CommandResult.QuestionChanged, flow.UseAirports(new("900000002", "XEXA", "XEXB"), At(41)).Result);
        Assert.Equal(CommandResult.QuestionChanged, flow.UseAirports(new("900000003", "XEXA", "XEXE"), At(41)).Result);
        Assert.Equal("XEXB", flow.Start.To);
        Assert.Equal(CommandResult.Ok, flow.UseAirports(new("900000003", "XEXA", "XEXB"), At(41)).Result);
        Assert.Equal(("XEXD", "seen"), (flow.Start.To, Ask(flow, "makePlan").State));
    }
}
