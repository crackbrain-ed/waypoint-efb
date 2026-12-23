using System.Reflection;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>X21: what a plugin does outside is a fixed list, and only the core asks for it.</summary>
public sealed class ActionTests
{
    private static readonly string[] All = [.. Capability.Actions];
    private static readonly SendingHandOver Booking = new("1", "example");
    private static readonly FilingHandOver Plan = new("WPT101", "XTWN", "XEXA", "XEXB", "", "F250", "1003", "DCT", null, null, null, null, null, null, null);

    private static IEverything Acting(string id, List<string> done, string[]? capabilities = null, Func<object>? answer = null) =>
        Whatever.Make(Manifested(id, PluginKind.Network, capabilities ?? All), m =>
        {
            lock (done) done.Add($"{id} {m.Name}");
            return answer?.Invoke() ?? Task.FromResult(Answer.Of(ActState.Done));
        });

    private static FlightRoles Flight(PluginRegistry registry, string id)
    {
        var flight = new FlightRoles(registry);
        Assert.Equal(RoleChoice.Chosen, flight.Choose<IFlyingNetwork>(id));
        Assert.Equal(RoleChoice.Chosen, flight.Choose<IAirline>(id));
        Assert.Equal(RoleChoice.Chosen, flight.Choose<IPlanSource>(id));
        Assert.Equal(RoleChoice.Chosen, flight.Choose<INetworkClient>(id));
        Assert.Equal(RoleChoice.Chosen, flight.Choose<IFlightTracker>(id));
        return flight;
    }

    private static TrackerPress Press(TrackerStep step) => new(1, step, null);

    private static readonly (string Action, string Member, Func<PluginActions, FlightRoles?, Task<Answer<ActState>>> Do)[] Each =
    [
        (Capability.Book, "BookAsync", (a, f) => a.DoAsync<IBooksFlights>(f, (p, ct) => p.BookAsync(new("XEXA", "XEXB", "X-EXMP", null, null, null), null!, ct), default)),
        (Capability.Jumpseat, "JumpseatAsync", (a, f) => a.DoAsync<IJumpseats>(f, (p, ct) => p.JumpseatAsync("XEXA", null!, ct), default)),
        (Capability.SwitchAirline, "SwitchAsync", (a, f) => a.DoAsync<ISwitchesAirlines>(f, (p, ct) => p.SwitchAsync("Sample Air", null!, ct), default)),
        (Capability.File, "SendAsync", (a, f) => a.DoAsync<ISendsPlans>(f, (p, ct) => p.SendAsync(Booking, ct), default)),
        (Capability.File, "FileAsync", (a, f) => a.DoAsync<IFilesPlans>(f, (p, ct) => p.FileAsync(Plan, null!, ct), default)),
        (Capability.MakePlan, "MakeAsync", (a, f) => a.DoAsync<IMakesPlans>(f,
            (p, ct) => p.MakeAsync(new("XEXA", "XEXB", null, null, null, null, null, null, null, null, "tag"), null!, ct), default)),
        (Capability.Connect, "ConnectAsync", (a, f) => a.DoAsync<IConnects>(f, (p, ct) => p.ConnectAsync(new(1, "WPT101", "XTWN", null), ct), default)),
        (Capability.Disconnect, "DisconnectAsync", (a, f) => a.DoAsync<IDisconnects>(f, (p, ct) => p.DisconnectAsync(1, ct), default)),
        (Capability.TrackerStart, "StartAsync", (a, f) => a.DoAsync<IStartsFlights>(f, (p, ct) => p.StartAsync(Press(TrackerStep.Start), ct), default)),
        (Capability.TrackerComplete, "CompleteAsync", (a, f) => a.DoAsync<ICompletesFlights>(f, (p, ct) => p.CompleteAsync(Press(TrackerStep.Complete), ct), default)),
        (Capability.TrackerSubmit, "SubmitAsync", (a, f) => a.DoAsync<ISubmitsReports>(f, (p, ct) => p.SubmitAsync(Press(TrackerStep.Submit), ct), default)),
    ];

    [Fact]
    public void The_actions_are_the_plan_s_and_none_cancels_changes_or_unpauses()
    {
        Assert.Equal(["book", "jumpseat", "switchAirline", "makePlan", "file", "connect", "disconnect", "trackerStart", "trackerComplete", "trackerSubmit"],
            Capability.Actions.Select(a => a["action.".Length..]));
        // Each action a plugin can be called for has its place, and no contract has a member with such a name.
        var acts = typeof(IAct).Assembly.GetTypes().Where(t => t.IsInterface && t != typeof(IAct) && t.IsAssignableTo(typeof(IAct))).ToList();
        Assert.Equal(acts.Select(t => t.Name).Order(), PluginActions.Known.Keys.Select(t => t.Name).Order());
        Assert.Equal(acts.Count, Each.Length);
        var members = typeof(IPlugin).Assembly.GetTypes().Where(t => t.Namespace == typeof(IPlugin).Namespace && t.IsInterface).SelectMany(t => t.GetMethods());
        Assert.DoesNotContain(members, m => new[] { "cancel", "delete", "remove", "change", "pause", "write", "set_" }.Any(w => m.Name.Contains(w, StringComparison.OrdinalIgnoreCase)));
        // An action is no contract: the ordinary way to ask a plugin does not take one.
        Assert.DoesNotContain(acts, t => t.IsAssignableTo(typeof(IContract)));
    }

    [Fact]
    public void An_unknown_action_is_refused() =>
        Assert.Equal("it asks for something wayPoint does not have", ManifestCheck.Refuse(Manifested("one", PluginKind.App, "action.cancel")));

    [Fact]
    public async Task With_the_pilot_s_switch_off_the_action_is_never_called()
    {
        foreach (var (action, member, act) in Each)
        {
            var done = new List<string>();
            var (registry, _) = Started([Acting("one", done)]);
            var flight = Flight(registry, "one");
            // Everything else is on: only this one's switch counts.
            var off = await act(new PluginActions(a => a != action), flight);
            Assert.Equal((false, "wayPoint does not do this for you now."), (off.Known, off.CantTell));
            Assert.Empty(done);
            Assert.True((await act(new PluginActions(a => a == action), flight)).Is(out var state) && state == ActState.Done);
            Assert.Equal([$"one {member}"], done);
        }
    }

    [Fact]
    public async Task An_action_the_manifest_does_not_name_is_never_called()
    {
        foreach (var (action, _, act) in Each)
        {
            var done = new List<string>();
            var (registry, _) = Started([Acting("one", done, All.Where(a => a != action).ToArray())]);
            Assert.False((await act(new PluginActions(_ => true), Flight(registry, "one"))).Given);
            Assert.Empty(done);
        }
    }

    [Fact]
    public async Task Only_the_plugin_the_flight_chose_is_called()
    {
        foreach (var (_, member, act) in Each)
        {
            var done = new List<string>();
            var (registry, _) = Started([Acting("one", done), Acting("two", done)]);
            var allowed = new PluginActions(_ => true);
            Assert.False((await act(allowed, null)).Given);
            Assert.False((await act(allowed, new FlightRoles(registry))).Given);
            Assert.Empty(done);
            await act(allowed, Flight(registry, "two"));
            Assert.Equal([$"two {member}"], done);
        }
    }

    /// <summary>Neither the plugin's side of the core nor what it is handed leads to another plugin or to an action.</summary>
    [Fact]
    public void A_plugin_is_handed_no_way_to_another_or_to_an_action()
    {
        Assert.Equal(["Get"], typeof(IPluginHost).GetMembers().Select(m => m.Name));
        var contracts = typeof(IPlugin).Assembly.GetTypes().Where(t => t.Namespace == typeof(IPlugin).Namespace).ToList();
        var used = contracts.SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)).SelectMany(m => m switch
        {
            MethodInfo f => f.GetParameters().Select(p => p.ParameterType).Append(f.ReturnType),
            ConstructorInfo c => c.GetParameters().Select(p => p.ParameterType),
            PropertyInfo p => [p.PropertyType],
            _ => [],
        }).SelectMany(Parts).Distinct();
        Assert.DoesNotContain(used, t => t.Namespace == typeof(PluginRegistry).Namespace);

        static IEnumerable<Type> Parts(Type t) => t.HasElementType ? Parts(t.GetElementType()!) : t.IsGenericType ? t.GetGenericArguments().SelectMany(Parts).Append(t) : [t];
    }

    [Fact]
    public async Task An_action_that_fails_is_called_once_and_not_again_by_itself()
    {
        var done = new List<string>();
        var (registry, log) = Started([Acting("one", done, answer: () => throw new InvalidOperationException())]);
        var answer = await Each[0].Do(new PluginActions(_ => true), Flight(registry, "one"));
        Assert.Equal("Example one could not answer.", answer.CantTell);
        Assert.Single(done);
        Assert.Single(log);
    }
}
