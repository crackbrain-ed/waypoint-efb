using System.Collections.Concurrent;
using System.Threading.Channels;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Replay;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K3: the sim's variables that plugins declare. The files' part of X8 is in FakeRunTests.</summary>
public sealed class PluginVariableTests
{
    private static readonly PluginVariable Good = new("height", "L:EXAMPLE_HEIGHT", "number", 0, 100);

    private static PluginManifest With(params PluginVariable[] variables) =>
        Manifested("example", PluginKind.App, Capability.SimRead) with { Variables = [.. variables] };

    // Risk 2 and X8: a name is a name and nothing else.

    [Theory]
    [InlineData("L:S_MIP_PARKING_BRAKE")]
    [InlineData("L:A22X Parking Brake")]
    [InlineData("L:1")]
    [InlineData("L:a b c")]
    public void A_name_of_a_local_variable_passes_with_single_spaces_too(string name) => Assert.Null(ManifestCheck.Refuse(With(Good with { Name = name })));

    [Theory]
    [InlineData("K:PARKING_BRAKES")]
    [InlineData("H:EXAMPLE")]
    [InlineData("A:PLANE ALTITUDE")]
    [InlineData("PLANE ALTITUDE")]
    [InlineData("l:EXAMPLE")]
    [InlineData("L:EXAMPLE:1")]
    [InlineData("L:K:EXAMPLE")]
    [InlineData("1 >L:EXAMPLE")]
    [InlineData("L:EXAMPLE>")]
    [InlineData("(L:EXAMPLE)")]
    [InlineData("L:EXAMPLE(")]
    [InlineData("L:EXAMPLE)")]
    [InlineData("L:EXAMPLE,number")]
    [InlineData("L:EXAMPLE'")]
    [InlineData("L:EXAMPLE\"")]
    [InlineData("L:EXAM\nPLE")]
    [InlineData("L:EXAMPLE\n")]
    [InlineData("L:EXAM\rPLE")]
    [InlineData("L:EXAM\tPLE")]
    [InlineData("L:EXAM\0PLE")]
    [InlineData("L: EXAMPLE")]
    [InlineData(" L:EXAMPLE")]
    [InlineData("L:EXAMPLE ")]
    [InlineData("L:EXAMPLE  TWO")]
    [InlineData("L:EX\u00C4MPLE")]
    [InlineData("L:EXAMPLE\u0661")]
    [InlineData("L:EXAMPLE-1")]
    [InlineData("L:")]
    [InlineData("")]
    [InlineData(null)]
    public void Any_other_name_is_refused(string? name) =>
        Assert.Equal("it declares a sim variable that is not valid", ManifestCheck.Refuse(With(Good with { Name = name! })));

    [Fact]
    public void A_name_has_at_most_64_characters_and_a_plugin_at_most_40_variables()
    {
        const string wrong = "it declares a sim variable that is not valid";
        Assert.Null(ManifestCheck.Refuse(With(Good with { Name = "L:" + new string('A', 62) })));
        Assert.Equal(wrong, ManifestCheck.Refuse(With(Good with { Name = "L:" + new string('A', 63) })));
        PluginVariable[] Many(int count) => Enumerable.Range(1, count).Select(i => Good with { Key = $"v{i}", Name = $"L:EXAMPLE_{i}" }).ToArray();
        Assert.Null(ManifestCheck.Refuse(With(Many(40))));
        Assert.Equal(wrong, ManifestCheck.Refuse(With(Many(41))));
    }

    [Fact]
    public void A_variable_is_refused_for_its_key_its_unit_its_range_or_its_field()
    {
        PluginVariable[] wrong =
        [
            Good with { Key = "" }, Good with { Key = "Height" }, Good with { Key = "two.parts" }, Good with { Key = "two parts" }, Good with { Key = new string('k', 33) }, Good with { Key = null! },
            Good with { Unit = "" }, Good with { Unit = "Number" }, Good with { Unit = "string" }, Good with { Unit = null! },
            Good with { Min = 1, Max = 0 }, Good with { Min = double.NaN }, Good with { Max = double.PositiveInfinity },
            Good with { FixtureField = "" }, Good with { FixtureField = "two words" },
            // The file's own fields: a number, a yes or no, a text, the engines, and what every line has.
            Good with { FixtureField = "fuelKg" }, Good with { FixtureField = "onGround" }, Good with { FixtureField = "aircraft" }, Good with { FixtureField = "atcId" },
            Good with { FixtureField = "engines" }, Good with { FixtureField = "t" }, Good with { FixtureField = "type" }, Good with { FixtureField = "fuelkg" },
            null!,
        ];
        Assert.All(wrong, v => Assert.Equal("it declares a sim variable that is not valid", ManifestCheck.Refuse(With(v))));
        Assert.Equal("it declares a sim variable that is not valid", ManifestCheck.Refuse(With() with { Variables = null! }));
        Assert.Equal("it declares a sim variable twice", ManifestCheck.Refuse(With(Good, Good with { Key = "heighT", Name = "L:EXAMPLE_2" })));
        Assert.Equal("it declares a sim variable twice", ManifestCheck.Refuse(With(Good with { FixtureField = "one" }, Good with { Key = "second", FixtureField = "one" })));
    }

    [Fact]
    public void An_app_asks_to_read_the_sim_an_aircraft_need_not_and_a_network_may_not()
    {
        PluginManifest Of(PluginKind kind, params string[] capabilities) => Manifested("example", kind, capabilities) with { Variables = [Good] };
        const string silent = "it declares a sim variable and does not ask to read the sim";
        Assert.Null(ManifestCheck.Refuse(Of(PluginKind.App, Capability.SimRead)));
        Assert.Equal(silent, ManifestCheck.Refuse(Of(PluginKind.App)));
        Assert.Null(ManifestCheck.Refuse(Of(PluginKind.Aircraft)));
        Assert.Equal(silent, ManifestCheck.Refuse(Of(PluginKind.Network)));
        Assert.Equal("it asks for something its kind may not have", ManifestCheck.Refuse(Of(PluginKind.Network, Capability.SimRead)));
    }

    // Whose a variable is.

    [Fact]
    public void Each_is_known_by_its_plugin_and_of_one_left_out_none_is_read()
    {
        var field = With(Good with { FixtureField = "height" });
        var (registry, _) = Started(
        [
            new TestPlugin(field with { Id = "one" }), new TestPlugin(With(Good) with { Id = "two" }),
            new TestPlugin(field with { Id = "three" }),
            new TestPlugin(With() with { Id = "four", Claims = [new(ClaimKind.Variable, "one.height")] }),
            new TestPlugin(With(Good with { Name = "K:EXAMPLE" }) with { Id = "five" }),
            new TestPlugin(With(Good) with { Id = "six" }, start: _ => throw new InvalidOperationException()),
        ]);
        Assert.Equal([null, null, "it claims what another one holds", "it claims what another one holds", "it declares a sim variable that is not valid",
            "it did not start (InvalidOperationException)"], registry.All.Select(p => p.Failed));
        // Two may read the same of the sim, each under its own key.
        Assert.Equal(["one.height", "two.height"], registry.Variables.Select(v => v.Key));
    }

    /// <summary>K3.4. A replay's file is read before the plugins start, the sim's link opens after: both go by the same list.</summary>
    [Fact]
    public void The_program_s_own_are_the_same_before_and_after_the_start()
    {
        var registry = Registries.Start(WayPoint.Plugins.BuiltIn.All, _ => { });
        Assert.Equal(registry.Variables, PluginRegistry.DeclaredBy(WayPoint.Plugins.BuiltIn.All));
        // The core's own list names none of them.
        Assert.DoesNotContain(SimVariables.All, v => v.Name.Contains("L:"));
        Assert.All(registry.Variables, v => Assert.StartsWith("L:", v.Variable.Name));
    }

    /// <summary>K3.3: the file's fields are the plugins'. Without the plugin the field is unknown, as any other.</summary>
    [Fact]
    public void A_flight_written_down_holds_a_plugin_s_field_only_with_that_plugin()
    {
        const string flight = """
            {"type":"header","version":1,"name":"t","startUtc":"2026-01-10T10:00:00Z","sim":"Example sim"}
            {"t":0,"type":"connected"}
            {"t":0,"type":"state","height":7}
            {"t":2,"type":"state","height":null}
            """;
        IReadOnlyList<DeclaredVariable> own = [new("example.height", Good with { FixtureField = "height" }), new("example.unwritten", Good)];
        Assert.Throws<FixtureFormatException>(() => FixtureFlight.Parse(new StringReader(flight), []));
        var samples = FixtureFlight.Parse(new StringReader(flight), own).Signals().OfType<SimSampled>().Select(s => s.Sample).ToList();
        Assert.Equal([7, 7, null], samples.Select(s => s.Whole("example.height")));
        Assert.All(samples, s => Assert.False(s.Declared.ContainsKey("example.unwritten")));
    }

    [Fact]
    public void A_field_two_plugins_declare_is_the_first_one_s_and_the_file_is_still_read()
    {
        var one = With(Good with { FixtureField = "height" }) with { Id = "one" };
        IPlugin Made(PluginManifest m) => new TestPlugin(m);
        var declared = PluginRegistry.DeclaredBy([() => Made(one), () => Made(one with { Id = "two" }), () => Made(one with { Name = "Second" }), () => throw new InvalidOperationException()]);
        Assert.Equal(["one.height"], declared.Select(v => v.Key));
        var flight = FixtureFlight.Parse(new StringReader("""
            {"type":"header","version":1,"name":"t","startUtc":"2026-01-10T10:00:00Z","sim":"Example sim"}
            {"t":0,"type":"connected"}
            {"t":0,"type":"state","height":7}
            """), declared);
        Assert.Equal(7, flight.Signals().OfType<SimSampled>().First().Sample.Whole("one.height"));
    }

    [Theory]
    [InlineData(2.6, 3)]
    [InlineData(2147483647, int.MaxValue)]
    [InlineData(-2147483648, int.MinValue)]
    [InlineData(2147483648, null)]
    [InlineData(-2147483649, null)]
    [InlineData(1e300, null)]
    [InlineData(double.NaN, null)]
    [InlineData(double.NegativeInfinity, null)]
    public void A_whole_number_too_large_for_one_is_can_t_tell(double read, int? whole) =>
        Assert.Equal(whole, new SimSample { Declared = new Dictionary<string, double> { ["example.height"] = read } }.Whole("example.height"));

    // Risk 3: the number a link asks by.

    private static readonly SimReadList Reads = new([.. Support.Declared, new("example.spaced", Good with { Name = "L:EXAMPLE Two Words" })]);

    [Fact]
    public void What_comes_under_a_number_is_the_variable_that_was_asked_for_by_it()
    {
        Assert.Equal(SimVariables.All.Count + 11, Reads.All.Count);
        // The declared ones have the last numbers and are asked for first, then the optional ones; none is left out.
        Assert.Equal(Enumerable.Range(0, Reads.All.Count).OrderBy(n => n < SimVariables.All.Count).ThenBy(n => n < SimVariables.All.Count && !SimVariables.All[n].Optional), Reads.ToAsk.Select(a => a.Number));
        Assert.All(Reads.ToAsk, a => Assert.Same(Reads.All[a.Number], a.Variable));
        for (var number = 0; number < Reads.All.Count; number++)
        {
            var (name, unit, _) = Reads.All[number];
            var value = 1000 + number;
            // Found by its name, not by its place.
            if (SimVariables.All.SingleOrDefault(v => v.Name == name) is { } stock)
            {
                Assert.Equal<SimLinkMessage>(unit is null ? new LinkText(stock.Field, $"text {number}") : new LinkValue(stock.Field, value),
                    unit is null ? Reads.Text(number, $"text {number}") : Reads.Value(number, value));
                Assert.Equal(new LinkRejected(stock.Field), Reads.Rejected(number));
            }
            else
            {
                var key = Reads.Declared.Single(v => v.Variable.Name == name).Key;
                Assert.Equal(new LinkDeclared(key, value), Reads.Value(number, value));
                Assert.Equal(new LinkDeclaredRejected(key), Reads.Rejected(number));
            }
        }
    }

    /// <summary>A link that answers what it was asked for by number and in that order, as the sim's does, and says no to some.</summary>
    private sealed class Link(Func<int, SimRequest, double?> answer, SimReadList asked, int rounds, params string[] refused) : ISimLink
    {
        private int _round;
        public void Pump(TimeSpan wait, Action<SimLinkMessage> deliver)
        {
            if (_round == 0)
                foreach (var (number, variable) in asked.ToAsk) if (refused.Contains(variable.Name)) deliver(asked.Rejected(number));
            if (_round++ == rounds) deliver(new LinkQuit());
            else
                foreach (var (number, variable) in asked.ToAsk)
                    if (variable.Unit is not null && answer(number, variable) is { } value) deliver(asked.Value(number, value));
        }
        public void CheckAlive() { }
        public void AskAirports(uint request) { }
        public void AskAirport(uint request, AirportPart part, string ident) { }
        public void Dispose() { }
    }

    private sealed class Factory(Func<SimReadList, ISimLink> make) : ISimLinkFactory
    {
        private bool _made;
        public ISimLink Open(SimReadList variables)
        {
            if (_made) throw new SimNotRunningException();
            _made = true;
            return make(variables);
        }
    }

    private static async Task<(List<SimSample> Samples, List<string> Log)> Run(Func<int, SimRequest, double?> answer, int rounds, params string[] refused)
    {
        var signals = Channel.CreateUnbounded<SimSignal>();
        using var stop = new CancellationTokenSource();
        var log = new ConcurrentQueue<string>();
        var run = new SimLinkSource(new Factory(v => new Link(answer, v, rounds, refused)), Reads, new ManualClock(), new SimLinkTiming(), log.Enqueue).RunAsync(signals.Writer, stop.Token);
        List<SimSample> samples = [];
        while (await signals.Reader.ReadAsync().AsTask().WaitAsync(Support.Hung) is var signal and not SimClosed)
            if (signal is SimSampled { Sample: var sample }) samples.Add(sample);
        stop.Cancel();
        await run.WaitAsync(Support.Hung);
        return (samples, [.. log]);
    }

    /// <summary>Each its own value, within its range; a declared one's says its place.</summary>
    private static double? Known(int number, SimRequest variable) =>
        variable.Name is "L:S_MIP_PARKING_BRAKE" or "L:A22X Parking Brake" ? 1 : variable.Name.StartsWith("L:") ? number - SimVariables.All.Count + 11
        : variable.Name switch { "PLANE LATITUDE" => 12.5, "PLANE LONGITUDE" => 13.5, "AMBIENT WIND VELOCITY" => 14, "AIRSPEED MACH" => 0.5, "FLAPS NUM HANDLE POSITIONS" => 6, "VELOCITY BODY Z" => -2.5, "PLANE HEADING DEGREES TRUE" => 274.6, _ => 0 };

    private static readonly Dictionary<string, double> Expected = new()
    {
        ["gsx.refuel"] = 11, ["gsx.boarding"] = 12, ["gsx.boarded"] = 13, ["gsx.cargo"] = 14, ["gsx.catering"] = 15, ["gsx.pushback"] = 16, ["any2gsx.port"] = 17,
        ["a220-300.parkingBrakeSwitch"] = 1, ["a220-300.autopilotMaster"] = 19, ["fenix-a320.parkingBrakeSwitch"] = 1, ["example.spaced"] = 21,
    };

    /// <summary>The first sample too: none has to wait for the next second.</summary>
    [Fact]
    public async Task Every_value_reaches_the_sample_under_its_own_key()
    {
        var (samples, log) = await Run(Known, 2);
        Assert.All(samples, s =>
        {
            Assert.Equal(Expected.OrderBy(d => d.Key), s.Declared.OrderBy(d => d.Key));
            Assert.Equal((12.5, 13.5, 14d, 0.5, 6, true), (s.Latitude, s.Longitude, s.WindSpeedKt, s.Mach, s.FlapPositions, s.ParkingBrakeSet));
            Assert.Equal((false, false, false, 0, -2.5, 274.6), (s.OnRunway, s.OnParkingSpot, s.PushbackAttached, s.PushbackState, s.ForwardSpeedKt, s.HeadingTrueDeg));
        });
        Assert.Equal(2, samples.Count);
        Assert.DoesNotContain(log, l => l.Contains("rejected"));
    }

    [Theory]
    [InlineData("L:EXAMPLE Two Words", "example.spaced")]
    [InlineData("L:FSDT_GSX_BOARDING_STATE", "gsx.boarding")]
    [InlineData("L:A22X Parking Brake", "a220-300.parkingBrakeSwitch")]
    [InlineData("L:S_MIP_PARKING_BRAKE", "fenix-a320.parkingBrakeSwitch")]
    [InlineData("BRAKE PARKING POSITION", null)]
    public async Task One_the_sim_rejects_is_lost_alone(string name, string? key)
    {
        // It goes on sending the one it rejected: that counts for nothing.
        var (samples, log) = await Run(Known, 2, name);
        Assert.Equal(2, samples.Count);
        Assert.All(samples, s =>
        {
            Assert.Equal(Expected.Where(d => d.Key != key).OrderBy(d => d.Key), s.Declared.OrderBy(d => d.Key));
            Assert.Equal((12.5, 0.5, key == "fenix-a320.parkingBrakeSwitch" ? (bool?)null : true), (s.Latitude, s.Mach, s.ParkingBrakeSet));
        });
        Assert.Equal([$"The sim rejected '{name}'."], log.Where(l => l.Contains("rejected")));
    }

    // Risk 4.

    [Fact]
    public async Task Samples_come_at_the_same_rate_when_no_declared_one_ever_answers()
    {
        var (with, _) = await Run(Known, 20);
        var (without, _) = await Run((n, v) => v.Name.StartsWith("L:") ? null : Known(n, v), 20);
        Assert.Equal((20, 20), (with.Count, without.Count));
        Assert.All(without, s => Assert.Empty(s.Declared));
    }

    [Fact]
    public void An_aircraft_s_own_brake_goes_with_the_aircraft_and_with_its_age_and_the_others_stay()
    {
        var a = new SampleAssembler(Support.Declared);
        SimSample At(double seconds)
        {
            SimSample? done = null;
            foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false, Peak: false })) done = a.Set(v.Field, 0, Support.At(seconds)) ?? done;
            return done!;
        }
        a.SetDeclared("fenix-a320.parkingBrakeSwitch", 1, Support.At(0));
        a.SetDeclared("gsx.boarding", 5, Support.At(0));
        Assert.Equal((true, 2), (At(1).ParkingBrakeSet, At(2).Declared.Count));
        Assert.Equal((null, "gsx.boarding"), (At(6).ParkingBrakeSet, Assert.Single(At(7).Declared).Key));
        a.SetDeclared("fenix-a320.parkingBrakeSwitch", 1, Support.At(8));
        a.ClearBrake();
        Assert.Equal((null, "gsx.boarding"), (At(9).ParkingBrakeSet, Assert.Single(At(10).Declared).Key));
        // Out of its range it is not read, and what was read before does not stand in for it.
        a.SetDeclared("gsx.boarding", 65536, Support.At(11));
        a.SetDeclared("gsx.refuel", double.NaN, Support.At(11));
        a.SetDeclared("example.unknown", 1, Support.At(11));
        Assert.Empty(At(12).Declared);
    }

    // Risk 1, X8.

    [Fact]
    public void Nothing_a_plugin_or_the_link_is_given_can_write()
    {
        static IEnumerable<string> Members(Type type) => type.GetMembers().Select(m => m.Name).Order(StringComparer.Ordinal);
        Assert.Empty(Members(typeof(ISimReader)));
        Assert.Equal(["AskAirport", "AskAirports", "CheckAlive", "Pump"], Members(typeof(ISimLink)));
        Assert.Equal(["Open"], Members(typeof(ISimLinkFactory)));
    }

    private const string Sim = "Microsoft.FlightSimulator.SimConnect.SimConnect";

    /// <summary>All the program may use of SimConnect: it listens, asks and lets go.</summary>
    private static readonly string[] Allowed =
    [
        ".ctor", "AddToDataDefinition", "Dispose", "GetLastSentPacketID", "ReceiveMessage", "RegisterDataDefineStruct", "RequestDataOnSimObject", "RequestSystemState",
        "SIMCONNECT_OBJECT_ID_USER", "SIMCONNECT_UNUSED", // two numbers it names
        "SubscribeToSystemEvent", "add_OnRecvEvent", "add_OnRecvEventFilename", "add_OnRecvException", "add_OnRecvOpen", "add_OnRecvQuit", "add_OnRecvSimobjectData", "add_OnRecvSystemState",
        // The airport's map, read: the list, the fields of a row, the rows, and their three answers.
        "RequestFacilitiesList_EX1", "AddToFacilityDefinition", "RegisterFacilityDataDefineStruct", "RequestFacilityData",
        "add_OnRecvAirportList", "add_OnRecvFacilityData", "add_OnRecvFacilityDataEnd",
    ];

    /// <summary>From the built file, where a call names the type it is made on: what the source calls the object is nothing to it.</summary>
    private static List<string> NotAllowed(string file) => new BuiltFile(Path.Combine(AppContext.BaseDirectory, file)).Uses
        .Where(u => u.Type == Sim && u.From != Sim && u.Member is not null && !Allowed.Contains(u.Member)).Select(u => $"{u.From}: {u.Member}").Order(StringComparer.Ordinal).ToList();

    [Fact]
    public void The_program_calls_nothing_of_SimConnect_but_what_reads()
    {
        Assert.Empty(NotAllowed("WayPoint.App.dll"));
        var app = new BuiltFile(Path.Combine(AppContext.BaseDirectory, "WayPoint.App.dll"));
        Assert.Equal(["WayPoint.App.SimConnectLink"], app.Uses.Where(u => u.Type == Sim && u.Member is not null).Select(u => u.From).Distinct());
        // The planted ones below, under other names, and one that is not called but handed on.
        Assert.Equal(["WayPoint.Tests.Plugins.PlantedSimWriter: SetDataOnSimObject", "WayPoint.Tests.Plugins.PlantedSimWriter: TransmitClientEvent"], NotAllowed("WayPoint.Tests.dll"));
    }
}
