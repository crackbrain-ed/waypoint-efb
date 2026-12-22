using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>X5 and X6: who holds what, and which host service a plugin gets.</summary>
public sealed class RegistryTests
{
    [Fact]
    public void Plugins_are_found_by_id_and_by_what_they_fill()
    {
        var both = Whatever.Make(Manifested("both", PluginKind.Network), _ => null);
        var (registry, log) = Started([new TestPlugin(Manifested("reads")), both]);
        Assert.Equal(["reads", "both"], registry.All.Select(p => p.Id));
        Assert.Equal("reads", registry.Find("reads")!.Id);
        Assert.Null(registry.Find("Reads"));
        Assert.Equal(["reads", "both"], registry.Filling<IReadsSample>().Select(f => f.Plugin.Id));
        Assert.Equal(["both"], registry.Filling<IFlyingNetwork>().Select(f => f.Plugin.Id));
        Assert.Empty(log);
    }

    [Fact]
    public void A_second_plugin_with_the_same_id_is_refused()
    {
        var (registry, log) = Started([new TestPlugin(Manifested("one")), new TestPlugin(Manifested("one") with { Name = "Second" })]);
        Assert.Equal("Example one", registry.Find("one")!.Name);
        Assert.Equal([null, "another one has its id"], registry.All.Select(p => p.Failed));
        Assert.Equal("Plugin refused.2 is not used: another one has its id.", Assert.Single(log));
        Assert.Single(registry.Filling<IReadsSample>());
    }

    [Fact]
    public void Ids_that_differ_only_in_case_are_one_id_and_a_refused_plugin_s_own_is_nobody_else_s()
    {
        var (registry, _) = Started([new TestPlugin(Manifested("one")), new TestPlugin(Manifested("oNe")), new TestPlugin(Manifested("one")),
            new TestPlugin(Manifested("Bad")), new TestPlugin(Manifested("refused")), new TestPlugin(Manifested("refused-2"))]);
        Assert.Equal(["one", "refused.2", "refused.3", "refused.4", "refused", "refused-2"], registry.All.Select(p => p.Id));
        Assert.Equal([null, "another one has its id", "another one has its id", "its id is not valid", null, null], registry.All.Select(p => p.Failed));
        // No plugin can have an id of that shape.
        Assert.All(registry.All.Where(p => p.Failed is not null), p => Assert.False(ManifestCheck.IsId(p.Id)));
    }

    [Fact]
    public void Of_many_that_choose_a_role_at_once_one_does()
    {
        var (registry, _) = Started(Enumerable.Range(0, 8).Select(i => Whatever.Make(Manifested($"network{i}", PluginKind.Network), _ => null)));
        for (var round = 0; round < 200; round++)
        {
            var flight = new FlightRoles(registry);
            var chosen = new RoleChoice[8];
            Parallel.For(0, 8, i =>
            {
                chosen[i] = flight.Choose<IFlyingNetwork>($"network{i}");
                flight.Choose<IAirline>($"network{i}");
            });
            Assert.Equal($"network{Array.IndexOf(chosen, RoleChoice.Chosen)}", flight.Of<IFlyingNetwork>()!.Plugin.Id);
            Assert.Equal(7, chosen.Count(c => c == RoleChoice.Taken));
        }
    }

    [Theory]
    [InlineData(ClaimKind.Host, "one.example", "one.example")]
    [InlineData(ClaimKind.Process, "ExampleApp", "exampleapp")]
    [InlineData(ClaimKind.Variable, "example.height", "Example.Height")]
    [InlineData(ClaimKind.SessionSite, "example", "example")]
    [InlineData(ClaimKind.SecretSlot, "example-key", "example-key")]
    [InlineData(ClaimKind.Route, "/api/example/{id}", "/api/example/{other}")]
    public void A_second_claim_on_the_same_thing_is_refused(ClaimKind kind, string first, string second)
    {
        var started = false;
        var (registry, _) = Started(
        [
            new TestPlugin(Manifested("one") with { Claims = [new(kind, first)] }),
            new TestPlugin(Manifested("two") with { Claims = [new(ClaimKind.Host, "two.example"), new(kind, second)] }, start: _ => started = true),
            // What a refused plugin named is not held by it.
            new TestPlugin(Manifested("three") with { Claims = [new(ClaimKind.Host, "two.example")] }),
        ]);
        Assert.Equal([null, "it claims what another one holds", null], registry.All.Select(p => p.Failed));
        Assert.False(started);
    }

    [Fact]
    public void The_process_of_another_one_s_program_is_refused()
    {
        static PluginManifest With(string id, string process) => Manifested(id, PluginKind.App, Capability.InstallRead) with
        { Program = new(process) { Record = new(RecordBy.UserKey, id) } };
        var (registry, _) = Started([new TestPlugin(With("one", "ExampleApp")), new TestPlugin(With("two", "exampleapp")),
            new TestPlugin(Manifested("three") with { Claims = [new(ClaimKind.Process, "ExampleApp")] }), new TestPlugin(With("four", "OtherApp"))]);
        Assert.Equal([null, "it claims what another one holds", "it claims what another one holds", null], registry.All.Select(p => p.Failed));
    }

    [Fact]
    public void The_same_name_for_two_kinds_of_thing_is_no_clash()
    {
        var (registry, _) = Started([new TestPlugin(Manifested("one") with { Claims = [new(ClaimKind.SecretSlot, "example")] }),
            new TestPlugin(Manifested("two") with { Claims = [new(ClaimKind.SessionSite, "example")] })]);
        Assert.All(registry.All, p => Assert.Null(p.Failed));
    }

    [Fact]
    public void A_flight_has_one_plugin_for_each_role()
    {
        IPlugin Made(string id) => Whatever.Make(Manifested(id, PluginKind.Network), _ => null);
        var (registry, _) = Started([Made("one"), Made("two"), new TestPlugin(Manifested("app"))]);
        var flight = new FlightRoles(registry);
        Assert.Null(flight.Of<IFlyingNetwork>());
        Assert.Equal(RoleChoice.NoSuchPlugin, flight.Choose<IFlyingNetwork>("nobody"));
        Assert.Equal(RoleChoice.NotItsRole, flight.Choose<IFlyingNetwork>("app"));
        Assert.Equal(RoleChoice.Chosen, flight.Choose<IFlyingNetwork>("one"));
        Assert.Equal(RoleChoice.Taken, flight.Choose<IFlyingNetwork>("two"));
        Assert.Equal("one", flight.Of<IFlyingNetwork>()!.Plugin.Id);
        // Another role, and another flight, are each their own.
        Assert.Equal(RoleChoice.Chosen, flight.Choose<IAirline>("two"));
        Assert.Equal(RoleChoice.Chosen, new FlightRoles(registry).Choose<IFlyingNetwork>("two"));
    }

    private sealed class Service : ISimReader, ILoopbackReader, IOutsideClient, IOwnPages, IRootedFiles, IInstallReader, IOwnProcess, IOwnWindowReader,
        IOwnWindowPresser, IOwnSecrets, ICompanionFile, ICompanionPipe
    {
        Task<Answer<string>> ILoopbackReader.GetAsync(string path, CancellationToken ct) => throw new NotSupportedException();
        Task<Answer<string>> IOutsideClient.GetAsync(string address, CancellationToken ct) => throw new NotSupportedException();
        public Task<Answer<FileText>> ReadAsync(string path, CancellationToken ct) => throw new NotSupportedException();
        public Task<Answer<bool>> LinesBackAsync(Func<string, bool> found, CancellationToken ct) => throw new NotSupportedException();
        public Answer<IOwnWindow> Open(string address, string script) => throw new NotSupportedException();
        public Task<Answer<bool>> SendAsync(string line, CancellationToken ct) => throw new NotSupportedException();
        public Task<Answer<WindowSeen>> ReadAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<Answer<bool>> PressAsync(int press, Func<WindowSeen, TrackerLook> look, CancellationToken ct) => throw new NotSupportedException();
        public Answer<bool> Found() => throw new NotSupportedException();
        public Answer<bool> Running() => throw new NotSupportedException();
    }

    private static Action<IPluginHost> Asks(string capability) => host =>
    {
        try { typeof(IPluginHost).GetMethod("Get")!.MakeGenericMethod(HostServices.ByCapability[capability]).Invoke(host, null); }
        catch (System.Reflection.TargetInvocationException e) { throw e.InnerException!; }
    };

    public static TheoryData<string> WithService() => new(HostServices.ByCapability.Keys);

    [Theory]
    [MemberData(nameof(WithService))]
    public void A_service_is_handed_out_for_its_own_capability_only(string capability)
    {
        var others = Capability.All.Where(c => c != capability).ToArray();
        var (registry, log) = Started([new TestPlugin(Manifested("asks", PluginKind.App, capability), start: Asks(capability)),
            new TestPlugin(Manifested("undeclared", PluginKind.App, others), start: Asks(capability))], services: (_, _) => new Service());
        Assert.Equal([null, "it asked for something it did not declare"], registry.All.Select(p => p.Failed));
        Assert.Single(log);
        // Nothing more is asked of it.
        var part = registry.Filling<IReadsSample>()[1];
        Assert.Equal("Example undeclared is not working.", part.Ask(p => p.Height(Support.Ground())).CantTell);
        Assert.DoesNotContain(part.Plugin.Counts.Values, c => c.Calls > 0);
    }

    [Fact]
    public void Keeping_the_refusal_to_itself_does_not_help_and_asking_later_fails_it_too()
    {
        IPluginHost? kept = null;
        var (registry, _) = Started(
        [
            new TestPlugin(Manifested("hides"), start: h => Assert.Throws<ServiceRefusedException>(h.Get<ISimReader>)),
            new TestPlugin(Manifested("later"), start: h => kept = h),
        ], services: (_, _) => new Service());
        Assert.NotNull(registry.All[0].Failed);
        Assert.Null(registry.All[1].Failed);
        Assert.Throws<ServiceRefusedException>(kept!.Get<IOwnSecrets>);
        Assert.Equal("it asked for something it did not declare", registry.All[1].Failed);
    }

    [Fact]
    public void Every_capability_has_its_service_but_the_core_s_own_work()
    {
        Assert.Equal(Capability.All.Except([Capability.ProgramStart, Capability.ProgramClose, .. Capability.Actions]), HostServices.ByCapability.Keys);
        var services = typeof(IHostService).Assembly.GetTypes().Where(t => t.IsInterface && t != typeof(IHostService) && t.IsAssignableTo(typeof(IHostService)));
        Assert.Equal(services.Select(t => t.Name).Order(), HostServices.ByCapability.Values.Select(t => t.Name).Order());
        // Each is given for the plugin that asks, by its own manifest.
        PluginManifest? given = null;
        Started([new TestPlugin(Manifested("asks", PluginKind.App, Capability.Secret), start: Asks(Capability.Secret))],
            services: (m, _) => { given = m; return new Service(); });
        Assert.Equal("asks", given!.Id);
    }

    [Fact]
    public void A_plugin_that_never_gets_done_starting_is_left_out()
    {
        using var never = new ManualResetEventSlim();
        var (registry, _) = Started([new TestPlugin(Manifested("hangs"), start: _ => never.Wait()), new TestPlugin(Manifested("beside"))],
            new() { Elsewhere = TimeSpan.FromSeconds(5) });
        Assert.Equal(["it did not start in time", null], registry.All.Select(p => p.Failed));
        never.Set();
    }
}
