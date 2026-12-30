using System.Collections.Concurrent;
using System.Net;
using WayPoint.App;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests.Plugins;

/// <summary>K20.4, K20.5, risk 4: a planner without a tag. Its plan is found by route, aircraft and time, or not at all.</summary>
public sealed class ExamplePlannerTests
{
    private const string Pilot = "marker-pilot";
    private static readonly PlannerId Id = PlannerId.Parse(Pilot)!;
    private static readonly FlightPick Pick = new("X-EXMP", "XTWN", "XMP123", At(3600));
    private static readonly StartInfo Start = new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0));

    private sealed class Outside(Func<string> plans) : HttpMessageHandler
    {
        public ConcurrentQueue<string> Asked { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Enqueue(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(plans()) });
        }
    }

    private static PluginRegistry Registry(HttpMessageHandler outside, params Func<IPlugin>[] plugins) => Registries.Start(plugins, _ => { },
        Services.HostParts(new FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null),
            PluginOutside.Through(new HttpClient(outside), new(plugins.Select(p => p().Manifest)), "1.2"), PluginPages.Nothing), scenarios: Registries.With(planner: "exampleplanner"));

    internal static string Good(string id = "a", int made = 60, int off = 3600) => ExamplePlanner.Line(id, At(made), off: At(off));

    /// <summary>A flight of the pick above after one press, with these plans at the planner.</summary>
    internal static (PlanFlow Flow, PlanAnswer Read) Pressed(string plans, FlightPick? pick = null, StartInfo? start = null, IReadOnlySet<string>? flown = null)
    {
        var registry = Registry(new Outside(() => plans), () => new ExamplePlanner());
        var flow = new PlanFlow("0123456789abcdef0123", start ?? Start, [], pick ?? Pick, flown: flown, plugins: registry);
        flow.PageOpened();
        // No tag to ask by.
        Assert.Null(flow.ReadId);
        var read = PluginPlans.Of(registry).ReadLatestAsync(Id, default).GetAwaiter().GetResult();
        flow.Read(read, At(100));
        return (flow, read);
    }

    private static AskView Make(PlanFlow flow) => flow.Asks().Single(a => a.Id == "makePlan");

    [Fact]
    public async Task The_plan_of_this_route_aircraft_and_time_is_taken_and_the_page_says_by_what()
    {
        var other = ExamplePlanner.Line("newer", At(90), "XEXA", "XEXD", off: At(3600));
        var (flow, _) = Pressed($"{other}\n{Good()}");
        Assert.Equal(("a", "seen"), (flow.Picked!.RequestId, Make(flow).State));
        Assert.Equal(("current", "Plan is current, matched by route, aircraft and time"), (flow.ReadView.Status!.State, flow.ReadView.Status.Line));
        // Only its own line is kept with the flight, and it is read back from there.
        Assert.Equal(Good(), flow.Record!.RawJson);
        Assert.Null(flow.Record.StaticId);
        var outside = new Outside(() => "");
        var registry = Registry(outside, () => new ExamplePlanner());
        var again = new PlanFlow("0123456789abcdef0123", Start, [], Pick, plugins: registry);
        again.Restore(flow.Record, (await PluginPlans.Of(registry).KeptAsync(flow.Record.RawJson)).Plan, [.. flow.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0))], false);
        Assert.Equal("a", again.Picked!.RequestId);
        Assert.Empty(outside.Asked);
        Assert.Null(flow.Picked.FilingLink);
        Assert.All(flow.Picked.Fixes, f => Assert.Null(f.WindFromDeg));
    }

    [Theory]
    [InlineData("9", "09")]
    [InlineData("9L", "09L")]
    [InlineData("09", "09")]
    [InlineData("27R", "27R")]
    public void The_plan_s_runway_is_written_as_every_other_source_has_it(string said, string runway)
    {
        var picked = Pressed(ExamplePlanner.Line("a", At(60), off: At(3600), more: [$"out={said}", $"in={said}"])).Flow.Picked!;
        Assert.Equal((runway, runway), (picked.OriginRunway, picked.DestinationRunway));
    }

    [Fact]
    public void By_which_is_only_what_both_sides_say()
    {
        var (flow, _) = Pressed(ExamplePlanner.Line("a", At(60), type: "", registration: ""));
        Assert.Equal("Plan is current, matched by route", flow.ReadView.Status!.Line);
        Assert.Equal("Plan is current, matched by route and time", Pressed(ExamplePlanner.Line("a", At(60), type: "", registration: "", off: At(3600))).Flow.ReadView.Status!.Line);
    }

    [Fact]
    public void Plans_for_other_routes_other_aircraft_or_another_time_are_refused()
    {
        string[] others =
        [
            ExamplePlanner.Line("to", At(60), "XEXA", "XEXD", off: At(3600)), ExamplePlanner.Line("from", At(61), "XEXD", "XEXB", off: At(3600)),
            ExamplePlanner.Line("type", At(62), type: "XONE", registration: "", off: At(3600)), ExamplePlanner.Line("registration", At(63), registration: "X-EXMQ", off: At(3600)),
            ExamplePlanner.Line("time", At(64), off: At(3600 + 3 * 3600)),
        ];
        foreach (var plans in others.Append(string.Join('\n', others)))
        {
            var (flow, _) = Pressed(plans);
            Assert.Null(flow.Picked);
            Assert.Equal(("current", "The new plan isn't there yet", "No plan in Example Planner fits this flight's route, aircraft and time. Generate it there, then press I've generated it."),
                (Make(flow).State, Make(flow).Title, Make(flow).Line));
            Assert.Null(Make(flow).Offers);
        }
    }

    [Fact]
    public void Two_that_match_equally_are_cant_tell_and_the_ask_stays()
    {
        var (flow, _) = Pressed($"{Good("a")}\n{Good("b", made: 70)}");
        Assert.Null(flow.Picked);
        Assert.Equal(("current", "Two plans fit this flight"), (Make(flow).State, Make(flow).Title));
        Assert.Equal("Keep only the one you fly in Example Planner, then press I've generated it.", Make(flow).Line);
        // The nearer off blocks is no tie.
        Assert.Equal("b", Pressed($"{Good("a", off: 3000)}\n{Good("b")}").Flow.Picked!.RequestId);
    }

    [Fact]
    public async Task With_a_plan_in_use_a_second_equal_one_is_said_and_nothing_changes()
    {
        var plans = Good();
        var registry = Registry(new Outside(() => plans), () => new ExamplePlanner());
        var flow = new PlanFlow("0123456789abcdef0123", Start, [], Pick, plugins: registry);
        flow.Read(await PluginPlans.Of(registry).ReadLatestAsync(Id, default), At(100));
        plans = $"{Good()}\n{Good("b", made: 110)}";
        flow.Read(await PluginPlans.Of(registry).ReadLatestAsync(Id, default), At(120));
        Assert.Equal("a", flow.Picked!.RequestId);
        Assert.Equal(("cantTell", "Two plans in Example Planner fit this flight"), (flow.ReadView.Status!.State, flow.ReadView.Status.Line));
        Assert.False(flow.FilingChecksPass);
    }

    [Fact]
    public void An_older_plan_is_only_offered_and_one_chosen_on_Fly_or_flown_before_is_kept_apart()
    {
        var older = Good("old", made: -600);
        var (flow, _) = Pressed(older);
        Assert.Null(flow.Picked);
        Assert.Equal("old", Make(flow).Offers!.RequestId);
        Assert.Equal(CommandResult.Ok, flow.UseOffered("old", At(110)).Result);
        Assert.Equal("old", flow.Picked!.RequestId);
        // Chosen by name, it is the one of two that are equal.
        Assert.Equal("old", Pressed($"{older}\n{Good("old2", made: -500)}", Pick with { PlanId = "old" }).Flow.Picked!.RequestId);
        // A plan already flown is not this flight's.
        Assert.Null(Pressed(Good(), flown: new HashSet<string> { "a" }).Flow.Picked);
        // Without a route there is nothing to match.
        Assert.Null(Pressed(Good(), start: new(Tools.VamsysOffline, "", "", At(0))).Flow.Picked);
    }

    [Fact]
    public async Task One_press_is_one_call_and_the_other_planner_is_not_asked()
    {
        var outside = new Outside(() => Good());
        var plans = PluginPlans.Of(Registry(outside, () => new ExamplePlanner(), () => new WayPoint.Plugins.SimBrief.SimBriefPlugin()));
        Assert.Equal(("Example Planner", false, "ExamplePlans", 0), (plans.Planner, plans.Tags, plans.Site, plans.Types.Codes.Count));
        Assert.IsType<PlanAnswer.Got>(await plans.ReadLatestAsync(Id, default));
        Assert.Equal([$"https://{ExamplePlanner.Host}/of/{Pilot}"], outside.Asked);
        // What it does not have is not asked for, and the shelf says why.
        Assert.IsType<PlanAnswer.NotFound>(await plans.ReadByIdAsync(Id, "wp_1", default));
        Assert.Null((await plans.ReadAsync(default)).All);
        Assert.Single(outside.Asked);
    }

    [Fact]
    public async Task In_the_program_its_plan_is_read_on_the_press_and_taken()
    {
        var outside = new Outside(() => ExamplePlanner.Line("a", At(1), off: At(3600)));
        var source = new PumpedSource();
        source.Hand.Advance(T0 - source.Hand.GetUtcNow());
        var plugins = Registry(outside, [() => new ExamplePlanner(), .. WayPoint.Plugins.BuiltIn.All]);
        await using (var host = await Host.Start(source, pages: new ScriptedPages(), plugins: plugins, simBrief: _ => PluginPlans.Of(plugins)))
        {
            await host.SetUp();
            await host.Setup("simbrief", new { value = Pilot, from = "connections" });
            var asked = outside.Asked.Count;
            var state = await host.Ok("/api/flights", Plans.Start(Tools.SimBriefOffline));
            var id = state.GetProperty("flight").GetProperty("id").GetString()!;
            var (status, _) = await host.Post($"/api/flights/{id}/plan/read", new { reason = "made" });
            Assert.Equal(HttpStatusCode.OK, status);
            state = await host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind == System.Text.Json.JsonValueKind.Object);
            Assert.Equal("a", state.GetProperty("flight").GetProperty("plan").GetProperty("requestId").GetString());
            // X11: the press, and nothing of its own.
            Assert.Equal(asked + 1, outside.Asked.Count);
            Assert.DoesNotContain(host.Log, l => l.Contains(Pilot));
        }
    }
}
