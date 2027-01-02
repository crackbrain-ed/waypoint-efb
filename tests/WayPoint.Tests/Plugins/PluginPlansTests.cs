using System.Collections.Concurrent;
using System.Collections.Immutable;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Plugins.TestPlugin;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests.Plugins;

/// <summary>K20: no planner's answer is taken as it is, and whatever its plugin does there is an answer or a reason.</summary>
public sealed class PluginPlansTests
{
    private const string Marker = "marker-pilot";
    private static readonly PlannerId Id = PlannerId.Parse(Marker)!;

    private static readonly SourcePlan Plan = new("1", "tag", At(0), new("XEXA", -35, -25), new("XEXB", -35, -21), "{}");

    /// <summary>A planner that gives what it is told to.</summary>
    private sealed class Gives(Func<string, Task<Answer<PlanFound>>> latest, ImmutableList<PlanAirframe>? airframes = null) : IPlugin, IPlanSource
    {
        public int Asked;
        public PluginManifest Manifest { get; } = Manifested("gives", PluginKind.Network) with
        {
            Capabilities = [Capability.OutsideHttp],
            Sites = [new("Gives", "Example Gives", TimeSpan.FromSeconds(1), 9, 9, "read it", "read") { Hosts = ["plans.example"] }],
        };
        public PlanSourceFacts Facts { get; init; } = new() { Tags = true };
        public void Start(IPluginHost host) { }
        public Task<Answer<PlanFound>> LatestAsync(string pilot, CancellationToken ct) { Interlocked.Increment(ref Asked); return latest(pilot); }
        public Task<Answer<PlanFound>> TaggedAsync(string pilot, string tag, CancellationToken ct) => LatestAsync(pilot, ct);
        public Task<Answer<SourcePlan>> KeptAsync(string document, CancellationToken ct) => throw new InvalidOperationException(document);
        public Task<Answer<ImmutableList<PlanAirframe>>> AirframesAsync(CancellationToken ct) => Task.FromResult(Answer.Of(airframes ?? []));
    }

    private static (PluginPlans Plans, PluginRegistry Registry, ConcurrentQueue<string> Log) Over(Gives plugin, TimeProvider? clock = null)
    {
        var (registry, log) = Started([plugin], clock: clock, scenarios: Registries.With(planner: "gives"));
        return (PluginPlans.Of(registry), registry, log);
    }

    private static Gives Says(SourcePlan? plan) => new(_ => Task.FromResult(Answer.Of(new PlanFound(plan))));
    private static async Task<PlanSummary?> Held(SourcePlan? plan) => (await Over(Says(plan)).Plans.ReadLatestAsync(Id, default) as PlanAnswer.Got)?.Plan;

    /// <summary>What the core keeps of a zone that a planner's plugin tells, at both ends.</summary>
    internal static int? HeldZone(int? told)
    {
        var held = Held(Plan with { FromZone = told, ToZone = told }).GetAwaiter().GetResult()!;
        Assert.Equal(held.OriginZone, held.DestinationZone);
        return held.OriginZone;
    }

    public static TheoryData<string> Bad => ["id", "long id", "time", "from", "code", "document", "long document", "fixes", "no fixes", "no times"];

    [Theory]
    [MemberData(nameof(Bad))]
    public async Task A_plan_without_its_needs_or_beyond_the_limits_cant_be_read_and_is_no_fault(string how)
    {
        var fix = new PlanFix("XAAAB", 0, 0, null, null, null);
        var bad = how switch
        {
            "id" => Plan with { Id = "" }, "long id" => Plan with { Id = new('x', PlanLimits.LongestId + 1) }, "time" => Plan with { MadeAt = DateTimeOffset.MaxValue },
            "from" => Plan with { From = null! }, "code" => Plan with { To = new(new('X', PlanLimits.LongestCode + 1), null, null) }, "document" => Plan with { Document = "" },
            "long document" => Plan with { Document = new('x', PlanLimits.LongestDocument + 1) }, "fixes" => Plan with { Fixes = [.. Enumerable.Repeat(fix, PlanLimits.MostFixes + 1)] },
            "no fixes" => Plan with { Fixes = null! }, _ => Plan with { Times = null! },
        };
        var (plans, registry, log) = Over(Says(bad));
        for (var i = 0; i < 4; i++) Assert.Equal("No answer from Example gives.", (await plans.ReadLatestAsync(Id, default)).Problem(plans.Planner));
        Assert.Equal((0L, false), (registry.All[0].Counts["IPlanSource"].Failures, registry.All[0].Counts["IPlanSource"].Off));
        Assert.Empty(log);
    }

    [Fact]
    public async Task An_odd_value_is_left_out_and_the_plan_stays()
    {
        var held = await Held(Plan with
        {
            From = new("XEXA", 1e300, double.NaN) { Name = new('x', PlanLimits.LongestName + 1) }, Callsign = new('X', PlanLimits.LongestCode + 1), Passengers = -1,
            InitialAltitudeFt = double.PositiveInfinity, Route = new('x', PlanLimits.LongestRoute + 1), Fuel = new(-1, 1e9, 3400) { TripKg = 1e9 },
            Times = new(DateTimeOffset.MinValue, At(5), null, null, double.NaN, 600), Briefing = "https://elsewhere.example/plan.pdf",
            Fixes = [new("XAAAB", 0, 0, 1e9, -1, null) { WindFromDeg = 361, WindSpeedKt = 20 }, new("", 0, 0, null, null, null), new("XAAAC", 91, 0, null, null, null), null!],
        });
        Assert.Equal((null, null, null, null, null, null, null, null), (held!.Origin.Lat, held.Origin.Lon, held.Origin.Name, held.Callsign, held.PaxCount, held.InitialAltitudeFt, held.Route, held.Ofp));
        Assert.Equal((null, null, 3400d, null), (held.Fuel.RampKg, held.Fuel.TakeoffKg, held.Fuel.LandingKg, held.Fuel.TripKg));
        Assert.Equal((null, At(5), null, 600d), (held.Times.EstOut, held.Times.EstOff, held.Times.EnrouteSeconds, held.Times.TaxiOutSeconds));
        Assert.Equal(new PlanFix("XAAAB", 0, 0, null, null, null) { WindSpeedKt = 20 }, Assert.Single(held.Fixes));
    }

    [Fact]
    public async Task No_alternate_and_one_that_is_not_told_stay_two_things()
    {
        foreach (var (given, held) in new[] { ("XEXC", "XEXC"), ("", ""), (" ", ""), (null, null), (new string('X', PlanLimits.LongestCode + 1), null) })
            Assert.Equal(held, (await Held(Plan with { Alternate = given }))!.Alternate);
    }

    [Theory]
    [InlineData("https://plans.example/a.pdf", true)]
    [InlineData("http://plans.example/a.pdf", false)]
    [InlineData("https://plans.example.evil.example/a.pdf", false)]
    [InlineData("https://plans.example@evil.example/a.pdf", false)]
    [InlineData("javascript:alert(1)", false)]
    public async Task The_whole_plan_to_read_is_opened_on_a_declared_host_only(string link, bool taken) =>
        Assert.Equal(taken ? link : null, (await Held(Plan with { Briefing = link }))!.Ofp);

    /// <summary>Reads plans that are kept, and is no planner.</summary>
    private sealed class Reads : IPlugin, IReadsKeptPlans
    {
        public PluginManifest Manifest { get; } = Manifested("reads");
        public void Start(IPluginHost host) { }
    }

    [Fact]
    public async Task One_planner_gives_the_plan_reads_it_back_and_says_where_it_may_be_opened()
    {
        const string link = "https://plans.example/a.pdf";
        var (registry, _) = Started([new Reads(), Says(Plan with { Briefing = link })], scenarios: Registries.With(planner: "gives"));
        var plans = PluginPlans.Of(registry);
        Assert.Equal(link, (await plans.ReadLatestAsync(Id, default) as PlanAnswer.Got)!.Plan.Ofp);
        await plans.KeptAsync("{}");
        Assert.Equal((false, 1L), (registry.All[0].Counts.ContainsKey("IReadsKeptPlans"), registry.All[1].Counts["IReadsKeptPlans"].Calls));
    }

    [Fact]
    public async Task A_long_plan_stays_whole()
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(Plans.Text("matching.json"))!;
        var fix = node["navlog"]![0]!;
        node["navlog"] = new System.Text.Json.Nodes.JsonArray([.. Enumerable.Range(0, 3000).Select(_ => fix.DeepClone())]);
        var route = string.Join(' ', Enumerable.Range(0, 2000).Select(i => $"XA{i:000}"));
        node["general"]!["route"] = route;
        var plan = SimBriefPlugged.Plan(node.ToJsonString());
        Assert.Equal((3000, route), (plan.Fixes.Count, plan.Route));
        Assert.Equal(PlanLimits.MostFixes, (await Held(Plan with { Fixes = [.. Enumerable.Repeat(new PlanFix("XAAAB", 0, 0, null, null, null), PlanLimits.MostFixes)] }))!.Fixes.Count);
    }

    /// <summary>The plan of another tag is not this flight's, whatever the plugin says.</summary>
    [Fact]
    public async Task By_its_tag_only_the_plan_that_carries_it_is_found()
    {
        var plans = Over(Says(Plan)).Plans;
        Assert.IsType<PlanAnswer.Got>(await plans.ReadByIdAsync(Id, "tag", default));
        Assert.IsType<PlanAnswer.NotFound>(await plans.ReadByIdAsync(Id, "TAG", default));
        Assert.IsType<PlanAnswer.NotFound>(await Over(Says(null)).Plans.ReadByIdAsync(Id, "tag", default));
    }

    [Fact]
    public async Task Airframes_beyond_the_limits_are_left_out_and_a_list_too_long_is_none()
    {
        PlanAirframe One(string key, string name = "Example", string type = "XTWN") => new(key, name, type, "not a type");
        var read = await Over(new(_ => null!, [One("1_1"), One("../x"), One("1_2", ""), One("1_3", new('x', PlanLimits.LongestAirframe + 1)), null!])).Plans.ReadAsync(default);
        Assert.Equal(("1_1", null), (Assert.Single(read.All!).Id, read.All![0].Icao));
        Assert.Null((await Over(new(_ => null!, [.. Enumerable.Repeat(One("1_1"), PlanLimits.MostAirframes + 1)])).Plans.ReadAsync(default)).All);
    }

    /// <summary>Risk 1: the exception carries the pilot's name, and no line, answer or text of the program does.</summary>
    [Fact]
    public async Task A_planner_that_throws_is_no_answer_is_off_after_three_and_tells_nobody_the_pilot()
    {
        var plugin = new Gives(pilot => throw new InvalidOperationException(pilot));
        var (plans, registry, log) = Over(plugin);
        var lines = new List<string>();
        var reader = new PlanReader(plans, lines.Add);
        for (var i = 0; i < 5; i++)
        {
            var read = await reader.ReadAsync(ReadReason.MadeThePlan, Id, "a", default, "tag");
            Assert.Equal("No answer from Example gives.", read.Problem(plans.Planner));
            Assert.DoesNotContain(Marker, read.ToString());
        }
        Assert.Equal((3, true), (plugin.Asked, registry.All[0].Counts["IPlanSource"].Off));
        // Nor does a reason of its own reach anything.
        var tells = await Over(new(pilot => Task.FromResult(Answer.CantTell<PlanFound>(pilot)))).Plans.ReadLatestAsync(Id, default);
        Assert.DoesNotContain(Marker, tells.ToString());
        Assert.Equal(KeptPlan.NotNow, await plans.KeptAsync(Marker));
        Assert.DoesNotContain(Marker, string.Join('\n', [.. lines, .. log, Id.ToString()!, $"{SetupSettings.Empty with { Planner = Id }}"]));
    }

    [Fact]
    public async Task A_planner_that_hangs_is_given_up_and_asked_no_more_until_it_is_back()
    {
        var clock = new ManualClock();
        var plugin = new Gives(_ => new TaskCompletionSource<Answer<PlanFound>>().Task);
        var (plans, _, _) = Over(plugin, clock);
        var asked = plans.ReadLatestAsync(Id, default);
        while ((clock.TimersCreated < 1 || Volatile.Read(ref plugin.Asked) < 1) && !asked.IsCompleted) await Task.Delay(1);
        clock.Advance(TimeSpan.FromSeconds(25));
        Assert.IsType<PlanAnswer.NoAnswer>(await asked.WaitAsync(Hung));
        Assert.IsType<PlanAnswer.NoAnswer>(await plans.ReadLatestAsync(Id, default));
        Assert.Equal(1, plugin.Asked);
    }

    [Fact]
    public async Task Without_a_planner_there_is_no_answer_and_no_plan_is_taken_for_the_flight_s()
    {
        foreach (var plans in new[] { PluginPlans.Of(null), PluginPlans.Of(Started([]).Registry) })
        {
            Assert.Equal("No answer from your planner.", (await plans.ReadLatestAsync(Id, default)).Problem(plans.Planner));
            Assert.IsType<PlanAnswer.NoAnswer>(await plans.ReadByIdAsync(Id, "tag", default));
            Assert.Null((await plans.ReadAsync(default)).All);
            Assert.Equal(KeptPlan.NotNow, await plans.KeptAsync("{}"));
            Assert.Equal((true, null, 0), (plans.Tags, plans.Site, plans.Types.Codes.Count));
        }
    }
}
