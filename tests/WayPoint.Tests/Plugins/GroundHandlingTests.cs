using System.Reflection;
using System.Text.Json;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Plugins.Gsx;
using static WayPoint.Tests.Plugins.TestPlugin;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests.Plugins;

/// <summary>K4: what the ground handling says, and what the core makes of it.</summary>
public sealed class GroundHandlingTests
{
    private const string Id = "0123456789abcdef0123";
    private static readonly StartInfo Typed = new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0));

    /// <summary>One that answers what the test says, under the id of the one in the flow.</summary>
    private sealed class Handler(Func<OwnValues, Answer<HandlingStatus>> read) : IPlugin, IGroundHandling
    {
        public PluginManifest Manifest { get; } = Manifested("gsx");
        public Answer<HandlingStatus> Read(OwnValues own) => read(own);
    }

    /// <summary>One made before the catering and the pushback were in the contract. It stays as it is: it names neither.</summary>
    private sealed class Older : IPlugin, IGroundHandling
    {
        public PluginManifest Manifest { get; } = new("gsx", "Example handling", PluginKind.App, "1.0.0", 1, "truck", "sand", "An example.") { Capabilities = [Capability.SimRead] };
        public int Asked { get; private set; }

        public Answer<HandlingStatus> Read(OwnValues own)
        {
            Asked++;
            return Answer.Of(new HandlingStatus(HandlingState.Done, HandlingState.Running) { Boarded = 40, CargoPercent = 30 });
        }
    }

    /// <summary>What the flow holds of the last sample. No view shows the catering.</summary>
    private static HandlingStatus? Held(PlanFlow flow) =>
        (HandlingStatus?)typeof(PlanFlow).GetField("_handled", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(flow);

    private static HandlingStatus Read(SimSample sample)
    {
        var plugin = new GsxPlugin();
        Assert.True(plugin.Read(new OwnValues("gsx", sample)).Is(out var status));
        return status!;
    }

    private static PlanFlow Flow(IPlugin plugin, params string[] tools) =>
        new(Id, Typed, tools.Length == 0 ? [ProgramId.Msfs2024, ProgramId.Gsx] : tools, plugins: Started([plugin], new() { SimLoop = TimeSpan.FromSeconds(30) }).Registry);

    /// <summary>K4.3: of the sim it reads, and there is nothing else it could ask for. Being found and being closed are wayPoint's own work and give no way to the program.</summary>
    [Fact]
    public void The_plugin_asks_to_read_the_sim_and_to_be_found_and_closed_and_for_nothing_else() => Assert.Equal([Capability.SimRead, Capability.InstallRead, Capability.ProgramClose], new GsxPlugin().Manifest.Capabilities);

    [Fact]
    public void The_catering_and_the_pushback_are_read_by_the_names_seen_in_the_sim() => Assert.Equal(
        ["L:FSDT_GSX_CATERING_STATE", "L:FSDT_GSX_DEPARTURE_STATE"], new GsxPlugin().Manifest.Variables.Where(v => v.Key is "catering" or "pushback").Select(v => v.Name));

    [Theory]
    [InlineData(1, HandlingState.NotCalled)]
    [InlineData(2, HandlingState.NotAvailable)]
    [InlineData(3, HandlingState.Bypassed)]
    [InlineData(4, HandlingState.Called)]
    [InlineData(5, HandlingState.Running)]
    [InlineData(6, HandlingState.Done)]
    [InlineData(0, null)]
    [InlineData(7, null)]
    [InlineData(-1, null)]
    [InlineData(65535, null)]
    [InlineData(65536, null)]
    [InlineData(null, null)]
    public void Each_number_has_one_meaning_and_any_other_none(int? number, HandlingState? state)
    {
        foreach (var part in new[] { "refuel", "boarding", "catering", "pushback" })
        {
            var status = Read(Ground().Own($"gsx.{part}", number));
            HandlingState? Of(string one) => one == part ? state : null;
            Assert.Equal((Of("refuel"), Of("boarding"), Of("catering"), Of("pushback")), (status.Refuel, status.Boarding, status.Catering, status.Pushback));
        }
    }

    [Fact]
    public void The_page_gets_a_pushback_that_is_called_or_runs_and_no_other_word_of_it()
    {
        var flow = Flow(new GsxPlugin());
        foreach (var number in Enumerable.Range(0, 8))
        {
            flow.Sample(Ground().Own("gsx.pushback", number), true, At(number));
            var sent = JsonSerializer.SerializeToElement(flow.Loading(), WayPoint.Core.Session.Snapshot.Json);
            Assert.Equal(number switch { 4 => "called", 5 => "running", _ => null }, sent.TryGetProperty("pushback", out var word) ? word.GetString() : null);
        }
        flow.Sample(Ground().Own("gsx.pushback", 5), true, At(9));
        flow.Sample(Ground(), true, At(10));
        Assert.Null(flow.Loading()!.Pushback);
    }

    /// <summary>K4, risk 2: variables that are not in this sim read 0.</summary>
    [Fact]
    public void Absent_variables_are_no_state_no_passengers_and_no_percent()
    {
        var sample = Ground().Own("gsx.refuel", 0).Own("gsx.boarding", 0).Own("gsx.boarded", 0).Own("gsx.cargo", 0);
        Assert.Null(Read(sample).CargoPercent);
        Assert.Null(Read(sample.Own("gsx.boarding", 5)).CargoPercent);
        var flow = Flow(new GsxPlugin());
        flow.Sample(sample, true, At(1));
        var loading = flow.Loading()!;
        Assert.Equal(("cantTell", "cantTell", null, null, null),
            (loading.Boarding.State, loading.Refuel.State, loading.Boarded, loading.CargoPercent, loading.FuelNowKg));
        Assert.Equal("GSX state not known", loading.Boarding.Words);
    }

    /// <summary>K4, risk 3: through the reading of the sim itself, where a value that is no number of the declared range is left out.</summary>
    [Theory]
    [InlineData(65536)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void A_value_that_can_t_be_is_not_known(double value)
    {
        var assembler = new SampleAssembler(Declared);
        foreach (var own in Declared) assembler.SetDeclared(own.Key, value, At(0));
        SimSample? sample = null;
        for (var i = 1; i < 3; i++)
            foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false, Peak: false })) sample = assembler.Set(v.Field, 0, At(i)) ?? sample;
        Assert.Equal(new HandlingStatus(null, null), Read(sample!));
    }

    [Fact]
    public void A_plugin_gets_its_own_values_and_no_other_s()
    {
        var sample = Ground().Own("gsx.boarding", 5).Own("any2gsx.port", 8080);
        var own = new OwnValues("gsx", sample);
        Assert.Equal((5, null, null, null), (own.Whole("boarding"), own.Whole("port"), own.Whole("any2gsx.port"), own.Whole("gsx.boarding")));
    }

    /// <summary>K4.4: without a plugin for it, or with the program not in the flow, there is no loading to show.</summary>
    [Fact]
    public void Without_a_ground_handling_there_is_no_loading()
    {
        Assert.Null(new PlanFlow(Id, Typed, [ProgramId.Msfs2024, ProgramId.Gsx]).Loading());
        Assert.Null(Flow(new GsxPlugin(), ProgramId.Msfs2024).Loading());
        Assert.NotNull(Flow(new GsxPlugin()).Loading());
    }

    [Fact]
    public void One_that_fails_is_not_known_and_leaves_no_old_value()
    {
        var fails = false;
        var flow = Flow(new Handler(_ => fails ? throw new InvalidOperationException()
            : Answer.Of(new HandlingStatus(HandlingState.Running, HandlingState.Running) { Boarded = 40, CargoPercent = 30 })));
        flow.Sample(Ground(), true, At(1));
        Assert.Equal(("running", 40, 30), (flow.Loading()!.Boarding.State, flow.Loading()!.Boarded, flow.Loading()!.CargoPercent));
        fails = true;
        for (var i = 2; i < 7; i++)
        {
            flow.Sample(Ground(), true, At(i));
            var loading = flow.Loading()!;
            Assert.Equal(("cantTell", "cantTell", null, null), (loading.Boarding.State, loading.Refuel.State, loading.Boarded, loading.CargoPercent));
        }
    }

    /// <summary>The fuel is measured from where the refuel began, also when one answer in between was missing.</summary>
    [Fact]
    public void One_missing_answer_does_not_begin_the_refuel_again()
    {
        var asked = 0;
        var flow = Flow(new Handler(_ => ++asked == 2 ? Answer.CantTell<HandlingStatus>("Busy.") : Answer.Of(new HandlingStatus(HandlingState.Running, null))));
        flow.Sample(Ground() with { FuelKg = 3000 }, true, At(1));
        flow.Sample(Ground() with { FuelKg = 3040 }, true, At(2));
        Assert.Null(flow.Loading()!.FuelNowKg);
        flow.Sample(Ground() with { FuelKg = 3060 }, true, At(3));
        Assert.Equal(3060, flow.Loading()!.FuelNowKg);
    }

    [Fact]
    public void One_that_is_not_in_use_is_not_asked()
    {
        var (asked, on) = (0, true);
        var plugin = new Handler(_ => { asked++; return Answer.Of(new HandlingStatus(HandlingState.Called, HandlingState.Called)); });
        var flow = new PlanFlow(Id, Typed, [ProgramId.Gsx], plugins: Started([plugin], new() { SimLoop = TimeSpan.FromSeconds(30) }).Registry) { InUse = _ => on };
        flow.Sample(Ground(), true, At(1));
        on = false;
        flow.Sample(Ground(), true, At(2));
        Assert.Equal((1, "cantTell"), (asked, flow.Loading()!.Boarding.State));
    }

    /// <summary>B10, risk 1: the number is the one the plugins that are out there were made for, and what they give is still taken.</summary>
    [Fact]
    public void One_made_before_the_catering_and_the_pushback_is_still_taken_and_asked()
    {
        Assert.Equal(1, PluginManifest.CurrentContract);
        var older = new Older();
        Assert.Null(ManifestCheck.Refuse(older.Manifest));
        var flow = Flow(older);
        flow.Sample(Ground(), true, At(1));
        var loading = flow.Loading()!;
        Assert.Equal((1, "done", "running", 40, 30), (older.Asked, loading.Refuel.State, loading.Boarding.State, loading.Boarded, loading.CargoPercent));
        // A plugin that is already built calls this constructor: it takes these two and no more.
        Assert.NotNull(typeof(HandlingStatus).GetConstructor([typeof(HandlingState?), typeof(HandlingState?)]));
    }

    /// <summary>B10, risk 2: a part that nobody set is empty. The first state is "not called", so a part that could not be empty would say that.</summary>
    [Fact]
    public void One_made_before_leaves_the_catering_and_the_pushback_empty_and_never_not_called()
    {
        var flow = Flow(new Older());
        flow.Sample(Ground(), true, At(1));
        var held = Held(flow);
        Assert.NotNull(held);
        Assert.Null(held.Catering);
        Assert.Null(held.Pushback);
    }

    /// <summary>Each part comes through as the plugin set it, and is gone with an answer that fails.</summary>
    [Fact]
    public void The_catering_and_the_pushback_are_held_as_the_plugin_said_them()
    {
        var answer = Answer.Of(new HandlingStatus(null, null) { Catering = HandlingState.Done, Pushback = HandlingState.NotCalled });
        var flow = Flow(new Handler(_ => answer));
        flow.Sample(Ground(), true, At(1));
        Assert.Equal((HandlingState.Done, HandlingState.NotCalled), (Held(flow)!.Catering, Held(flow)!.Pushback));
        answer = Answer.Of(new HandlingStatus(null, null) { Pushback = HandlingState.Running });
        flow.Sample(Ground(), true, At(2));
        Assert.Equal((null, HandlingState.Running), (Held(flow)!.Catering, Held(flow)!.Pushback));
        answer = Answer.CantTell<HandlingStatus>("Busy.");
        flow.Sample(Ground(), true, At(3));
        Assert.Null(Held(flow));
    }
}
