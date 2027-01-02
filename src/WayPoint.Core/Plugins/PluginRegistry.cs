using System.Collections.Concurrent;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>One plugin as the core knows it. The plugin itself is not to be had from here: only what it answers.</summary>
public sealed class PluginEntry
{
    private readonly PluginLimits _limits;
    private readonly TimeProvider _clock;
    private readonly Action<string> _log;
    private readonly ConcurrentDictionary<string, PluginGuard> _guards = new(StringComparer.Ordinal);
    private volatile string? _failed;

    internal PluginEntry(string id, string name, PluginManifest? manifest, PluginLimits limits, TimeProvider clock, Action<string> log) =>
        (Id, Name, Manifest, _limits, _clock, _log) = (id, name, manifest, limits, clock, log);

    public string Id { get; }
    public string Name { get; }

    /// <summary>What sentences call its program.</summary>
    public string Called => Manifest?.Program?.Called ?? Name;

    /// <summary>Null when there was none, or it was refused.</summary>
    public PluginManifest? Manifest { get; }

    internal IPlugin? Plugin { get; init; }

    /// <summary>Why the whole plugin is out until wayPoint restarts; null while it is not.</summary>
    public string? Failed => _failed;

    /// <summary>Set by the registry: why the pilot's switches keep it out.</summary>
    internal Func<string?>? KeptOut { get; set; }

    /// <summary>
    /// Why the pilot's switches keep it out, in plain words: it is switched off, or what it can't do without is. Null while it may be
    /// used. It has not failed by this, and what is saved of it stays.
    /// </summary>
    public string? Off => KeptOut?.Invoke();

    /// <summary>Set by the registry.</summary>
    internal Func<string?>? Needing { get; set; }

    /// <summary>What it can't do without, while that is switched off, as "needs Example"; else null. Its own switch is not changed by it.</summary>
    public string? Needs => Needing?.Invoke();

    /// <summary>What the pilot goes without while it is off, in one line; null for one that said nothing valid of itself.</summary>
    public string? WhenOff => Manifest is not { } m ? null : m.WhenOff
        ?? (m.Kind == PluginKind.Aircraft ? "wayPoint falls back to its general reading for these types." : "Not asked, not read and not started.");

    /// <summary>Neither failed nor kept out by a switch.</summary>
    public bool Usable => _failed is null && Off is null;

    /// <summary>Why it is not used, whichever it is; null while it is.</summary>
    public string? NotUsed => _failed is not null ? Trouble : Off;

    internal string StoppedWords => $"{Name} stopped answering. It is off until wayPoint restarts.";

    /// <summary>What went wrong in the plain words of the Plugins section; null while nothing is off.</summary>
    public string? Trouble => _failed is { } why ? $"{Name} is not used: {why}." : _guards.Values.Any(g => g.Count.Off) ? StoppedWords : null;

    /// <summary>The same for what these contracts give alone: a plugin whose other parts stopped still does this one.</summary>
    public string? TroubleOf(params ReadOnlySpan<Type> contracts)
    {
        if (_failed is not null) return Trouble;
        foreach (var contract in contracts)
            if (_guards.TryGetValue(contract.Name, out var guard) && guard.Count.Off) return StoppedWords;
        return null;
    }

    /// <summary>By contract, for those that were asked.</summary>
    public IReadOnlyDictionary<string, GuardCount> Counts => _guards.ToDictionary(g => g.Key, g => g.Value.Count);

    internal PluginGuard Guard(Type contract) =>
        _guards.GetOrAdd(contract.Name, name => new(this, name, _limits, _clock, _log));

    /// <param name="why">Holds nothing the plugin said.</param>
    internal void Fail(string why)
    {
        if (Interlocked.CompareExchange(ref _failed, why, null) is null) _log($"Plugin {Id} is not used: {why}.");
    }
}

/// <summary>A plugin that fills <typeparamref name="T"/>. Every call goes through the guard.</summary>
public sealed class Filled<T> where T : class, IContract
{
    private readonly T _part;

    internal Filled(PluginEntry plugin, T part) => (Plugin, _part) = (plugin, part);

    public PluginEntry Plugin { get; }

    /// <summary>A call on the sim loop: a pure function of what it is given.</summary>
    public Answer<TValue> Ask<TValue>(Func<T, Answer<TValue>> call) where TValue : notnull => new[] { this }.AskEach(call)[0];

    internal (PluginGuard, Func<Answer<TValue>>) Asked<TValue>(Func<T, Answer<TValue>> call) where TValue : notnull => (Plugin.Guard(typeof(T)), () => call(_part));

    /// <summary>A call that may read the PC or the network.</summary>
    /// <param name="within">What the contract allows, where that is less than the usual limit.</param>
    /// <param name="outsideCalls">How many answers from outside it may wait for, one after another: each has the time of one on top.</param>
    /// <param name="kept">It only reads what wayPoint already holds, such as the answer to what was sent: done also while the plugin is switched off.</param>
    public Task<Answer<TValue>> AskAsync<TValue>(Func<T, CancellationToken, Task<Answer<TValue>>> call, CancellationToken ct, TimeSpan? within = null, int outsideCalls = 0, bool kept = false)
        where TValue : notnull => Plugin.Guard(typeof(T)).AskAsync(stop => call(_part, stop), within, ct, outsideCalls, kept);
}

public static class FilledParts
{
    /// <summary>
    /// Asks every one of them the same on the sim loop, as at each sample. It costs the loop about what asking one does, where
    /// asking each by itself costs it a change of threads for each. One that hangs holds the loop for its limit, once: it is not
    /// called again while it hangs. Several that hang at the same sample hold it one after the other.
    /// </summary>
    /// <returns>An answer from each, in their order.</returns>
    public static IReadOnlyList<Answer<TValue>> AskEach<T, TValue>(this IReadOnlyList<Filled<T>> parts, Func<T, Answer<TValue>> call)
        where T : class, IContract where TValue : notnull => PluginGuard.AskEach(parts.Select(p => p.Asked(call)).ToList());
}

/// <summary>A flying network and a client program that name each other.</summary>
public sealed record NetworkPair(Filled<IFlyingNetwork> Network, Filled<INetworkClient> Client);

/// <summary>
/// The plugins of this wayPoint, from the one list it was built with. A plugin that is not in order, or that claims what
/// another one holds, is left out; wayPoint starts without it.
/// </summary>
public sealed class PluginRegistry
{
    private readonly List<PluginEntry> _all = [];

    private PluginRegistry() { }

    /// <summary>The ways to fly, and which plugin each has for every role.</summary>
    public Setup.ScenarioTable Scenarios { get; private init; } = Setup.ScenarioTable.None;

    /// <summary>The apps that are only started and closed: data, no plugins.</summary>
    public Apps.KnownApps Known { get; private init; } = Apps.KnownApps.None;

    /// <summary>In the order of the list, with those that were left out.</summary>
    public IReadOnlyList<PluginEntry> All => _all;

    /// <summary>Those with an account or a key of the pilot's: they send the pilot's data or cost something.</summary>
    public IEnumerable<string> Careful => _all.Where(p => p.Manifest is { Kind: not PluginKind.App } m && m.Settings.Any(s => s.Kind is SettingKind.Account or SettingKind.Secret)).Select(p => p.Id);

    /// <summary>Found at the start: a client is used with the network that names it and that it names, and with no other.</summary>
    public IReadOnlyList<NetworkPair> Pairs { get; private set; } = [];

    private readonly Dictionary<PluginEntry, FlyingNetworkFacts> _networks = [];

    /// <summary>What a flying network said of itself at the start; null when it said nothing, or is not in use.</summary>
    public FlyingNetworkFacts? FactsOf(PluginEntry network) => network.Failed is null ? _networks.GetValueOrDefault(network) : null;

    /// <summary>Where a flying network's events are counted: a site of its own, or none.</summary>
    public string? EventsSiteOf(string network) =>
        Find(network) is { } entry && FactsOf(entry)?.EventsSite is { } site && entry.Manifest!.Sites.Any(s => s.Key == site) ? site : null;

    private readonly Dictionary<PluginEntry, PlanSourceFacts> _planners = [];

    /// <summary>What a plan source said of itself at the start; null when it said nothing, or is not in use.</summary>
    public PlanSourceFacts? PlannerFactsOf(PluginEntry planner) => planner.Failed is null ? _planners.GetValueOrDefault(planner) : null;

    private readonly Dictionary<PluginEntry, AirlineFacts> _airlines = [];

    /// <summary>
    /// What an airline said of itself before it was started; null when it said nothing that is in order. It counts also once the plugin
    /// has failed: how the plans of its bookings are known does not change with that.
    /// </summary>
    public AirlineFacts? AirlineFactsOf(PluginEntry airline) => _airlines.GetValueOrDefault(airline);

    /// <param name="builtIn">Makes each plugin. One that throws is left out.</param>
    /// <param name="services">The host service of this type, for this plugin alone; null when wayPoint has none.</param>
    public static PluginRegistry Start(IEnumerable<Func<IPlugin>> builtIn, Action<string> log, Func<PluginManifest, Type, IHostService?>? services = null,
        PluginLimits? limits = null, TimeProvider? clock = null, Setup.ScenarioTable? scenarios = null, Apps.KnownApps? known = null)
    {
        var registry = new PluginRegistry { Scenarios = scenarios ?? Setup.ScenarioTable.None, Known = known ?? Apps.KnownApps.None };
        var (held, bounds) = (new HashSet<(ClaimKind, string)>(), limits ?? new());
        PluginEntry Entry(string id, string name, PluginManifest? manifest = null, IPlugin? plugin = null) =>
            new(id, name, manifest, bounds, clock ?? TimeProvider.System, log) { Plugin = plugin };
        foreach (var make in builtIn)
        {
            var (plugin, manifest, refused) = Read(make, bounds.Elsewhere);
            // What was refused may not be shown as it came: only an id and a name in order. One without an id of its own gets
            // one by its place in the list, of a shape no plugin's id has.
            var id = ManifestCheck.MayHave(manifest?.Id) && !registry._all.Any(p => p.Id.Equals(manifest!.Id, StringComparison.OrdinalIgnoreCase))
                ? manifest!.Id : $"refused.{registry._all.Count + 1}";
            if (refused is null && id != manifest!.Id) refused = "another one has its id";
            if (refused is null && ManifestCheck.Holds(manifest!).Any(held.Contains)) refused = "it claims what another one holds";
            var entry = refused is null ? Entry(id, manifest!.Name, manifest, plugin)
                : Entry(id, ManifestCheck.IsName(manifest?.Name) ? manifest!.Name : id);
            registry._all.Add(entry);
            if (refused is null)
            {
                if (plugin is IAirline airline && Said(() => airline.Facts, bounds.Elsewhere) is { } own && ManifestCheck.IsAirlineFacts(own)) registry._airlines[entry] = own;
                var host = new Host(entry, services);
                refused = InTime(() => plugin!.Start(host), bounds.Elsewhere);
            }
            if (refused is not null) entry.Fail(refused);
            else held.UnionWith(ManifestCheck.Holds(manifest!));
        }
        registry.Pair(bounds.Elsewhere, log);
        registry.FindNeeds();
        foreach (var entry in registry._all) (entry.KeptOut, entry.Needing) = (() => registry.OffWords(entry), () => registry.NeedOf(entry));
        return registry;
    }

    /// <summary>
    /// Whether the pilot has a plugin switched on, by the settings of now; null while they can't be read. Whoever puts wayPoint together
    /// gives it. Without it every plugin is on.
    /// </summary>
    public Func<PluginManifest, bool?> SwitchedOn { get; set; } = _ => true;

    /// <summary>By plugin, those of which it can't do without one.</summary>
    private readonly Dictionary<PluginEntry, IReadOnlyList<PluginEntry>> _needs = [];

    /// <summary>
    /// A client can't do without the network it is paired with, nor a tracker without the airline its flights are booked with. Both are
    /// known by what the plugins and the ways to fly say, never by a name.
    /// </summary>
    private void FindNeeds()
    {
        foreach (var pairs in Pairs.GroupBy(p => p.Client.Plugin)) _needs[pairs.Key] = [.. pairs.Select(p => p.Network.Plugin).Distinct()];
        var ways = Scenarios.Ids.Select(Scenarios.Of).ToList();
        foreach (var tracker in _all.Where(p => p.Plugin is IFlightTracker))
        {
            var flown = ways.Where(w => w.Tracker == tracker.Id).Select(w => w.Airline is { } airline ? Find(airline) : null).Distinct().ToList();
            if (flown.Count > 0 && !flown.Contains(null)) _needs[tracker] = [.. flown.OfType<PluginEntry>()];
        }
    }

    private string? OffWords(PluginEntry plugin)
    {
        if (plugin.Manifest is not { } manifest) return null;
        // A client is connected by a switch of its own, and is asked as ever while it is not ticked: the tick is about starting it.
        if (plugin.Plugin is not INetworkClient)
            switch (SwitchedOn(manifest))
            {
                case false: return $"{plugin.Name} is switched off.";
                case null: return $"{plugin.Name} is not used while your settings are not read.";
            }
        return NeedOf(plugin) is { } need ? $"{plugin.Name} {need}, which is off." : null;
    }

    /// <summary>What it can't do without, while that is switched off, as "needs Example"; else null.</summary>
    private string? NeedOf(PluginEntry plugin) => _needs.GetValueOrDefault(plugin) is { } needs && needs.All(n => n.Manifest is { } m && SwitchedOn(m) == false)
        ? $"needs {string.Join(" or ", needs.Select(n => n.Name))}" : null;

    /// <summary>
    /// The one gate: whether anything of this plugin may be called, read, started, pressed or asked for outside. Asked at each use, so a
    /// switch counts from the next one on. A plugin has no say in it and is not told.
    /// </summary>
    public bool MayUse(string? id) => id is not null && Find(id) is { Usable: true };

    /// <summary>Whether what the sim says of this declared variable counts.</summary>
    public bool Reads(string key) => _all.FirstOrDefault(p => p.Manifest?.Variables.Any(v => Sim.DeclaredVariable.KeyOf(p.Id, v.Key) == key) == true) is not { Off: not null };

    /// <summary>One that names the other in vain is said in the log, and the two are not used together.</summary>
    private void Pair(TimeSpan limit, Action<string> log)
    {
        List<(PluginEntry Plugin, NetworkClientFacts Facts)> clients = [];
        foreach (var entry in _all.Where(p => p.Failed is null))
        {
            if (entry.Plugin is IFlyingNetwork network && Said(() => network.Facts, limit) is { Clients: not null } facts) _networks[entry] = facts;
            if (entry.Plugin is INetworkClient client && Said(() => client.Facts, limit) is { } served) clients.Add((entry, served));
            if (entry.Plugin is IPlanSource planner && Said(() => planner.Facts, limit) is { Types: { Count: <= PlanLimits.MostTypes } } said) _planners[entry] = said;
        }
        List<NetworkPair> pairs = [];
        foreach (var (network, facts) in _networks)
            foreach (var (client, served) in clients)
            {
                var (names, named) = (served.Network == network.Id, facts.Clients.Contains(client.Id));
                if (names && named) pairs.Add(new(new(network, (IFlyingNetwork)network.Plugin!), new(client, (INetworkClient)client.Plugin!)));
                else if (names || named) log($"Plugin {client.Id} is not used with {network.Id}: only one of the two names the other.");
            }
        Pairs = pairs;
    }

    private static T? Said<T>(Func<T> ask, TimeSpan limit) where T : class
    {
        T? said = null;
        return InTime(() => said = ask(), limit) is null ? said : null;
    }

    /// <summary>The manifest is read once and can't change, so what was checked is what counts from then on.</summary>
    private static (IPlugin? Plugin, PluginManifest? Manifest, string? Refused) Read(Func<IPlugin> make, TimeSpan limit)
    {
        (IPlugin?, PluginManifest?, string?) read = default;
        var failed = InTime(() =>
        {
            var plugin = make();
            var manifest = plugin.Manifest;
            // What a source of real flights answers is stored, so it says for how long.
            read = (plugin, manifest, ManifestCheck.Refuse(manifest) ?? (plugin is IRealFlights && manifest.Keeps is null ? "it does not say how long its answers are kept" : null));
        }, limit);
        return failed is null ? read : (null, null, failed);
    }

    /// <summary>One step of the start; null when it went well.</summary>
    private static string? InTime(Action step, TimeSpan limit)
    {
        string? failed = null;
        var (_, end) = CallLane.Run([() =>
        {
            try { step(); }
            catch (Exception e) { failed = $"it did not start ({e.GetType().Name})"; }
        }], 0, limit);
        return end == CallEnd.Ended ? failed : "it did not start in time";
    }

    /// <summary>What the plugins in use declare to be read from the sim, in the order of the list.</summary>
    public IReadOnlyList<Sim.DeclaredVariable> Variables => VariablesOf(_all.Where(p => p.Failed is null).Select(p => p.Manifest));

    /// <summary>
    /// The same of a list that is not started: a flight written down is read before anything runs. One that has the id or
    /// claims what an earlier one holds is left out, as at the start.
    /// </summary>
    public static IReadOnlyList<Sim.DeclaredVariable> DeclaredBy(IEnumerable<Func<IPlugin>> builtIn) => VariablesOf(InOrder(builtIn));

    /// <summary>The sites of such a list, for the limiter: it stands before the plugins start, as what they are handed goes through it.</summary>
    public static Outside.OutsideSites SitesDeclaredBy(IEnumerable<Func<IPlugin>> builtIn) => new(InOrder(builtIn));

    /// <summary>
    /// What such a list declares, those that are refused at the start among them: whoever takes something of it looks at that itself.
    /// Beside it those whose declaration can't be read, or not whose files it speaks of: by name, or by their place in the list.
    /// </summary>
    public static (IReadOnlyList<PluginManifest> Read, IReadOnlyList<string> Unread) DeclarationsOf(IEnumerable<Func<IPlugin>> builtIn)
    {
        List<PluginManifest> read = [];
        List<string> unread = [];
        var at = 0;
        foreach (var make in builtIn)
        {
            at++;
            PluginManifest? manifest = null;
            var failed = InTime(() => manifest = make().Manifest, new PluginLimits().Elsewhere);
            if (failed is null && manifest is { SetupFiles: not null, Settings: not null } && ManifestCheck.IsId(manifest.Id)) read.Add(manifest);
            else unread.Add(failed is null && ManifestCheck.IsName(manifest?.Name) ? manifest!.Name : $"plugin {at}");
        }
        return (read, unread);
    }

    private static List<PluginManifest> InOrder(IEnumerable<Func<IPlugin>> builtIn)
    {
        var (ids, held) = (new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<(ClaimKind, string)>());
        List<PluginManifest> used = [];
        foreach (var make in builtIn)
        {
            if (Read(make, new PluginLimits().Elsewhere) is not { Refused: null, Manifest: { } manifest }) continue;
            if (!ids.Add(manifest.Id) || ManifestCheck.Holds(manifest).Any(held.Contains)) continue;
            held.UnionWith(ManifestCheck.Holds(manifest));
            used.Add(manifest);
        }
        return used;
    }

    private static List<Sim.DeclaredVariable> VariablesOf(IEnumerable<PluginManifest?> manifests) =>
        manifests.OfType<PluginManifest>().SelectMany(m => m.Variables.Select(v => new Sim.DeclaredVariable(Sim.DeclaredVariable.KeyOf(m.Id, v.Key), v)
        {
            OfAircraft = m.Kind == PluginKind.Aircraft,
            SetsBrakeAt = m.Profile?.Readings.GetValueOrDefault(AircraftReading.ParkingBrake) is { OnEveryAircraft: true } brake && brake.From == v.Key ? brake.OnWhen : null,
        })).ToList();

    /// <summary>
    /// The sim and the programs the plugins declared. What was declared is data and was checked: it counts also when the
    /// plugin's code has failed.
    /// </summary>
    public Setup.ProgramList Programs => new(_all.Where(p => p.Manifest?.Program is not null).Select(p =>
    {
        var (manifest, program) = (p.Manifest!, p.Manifest!.Program!);
        return new Setup.KnownProgram(p.Id, program.Called ?? manifest.Name, program.Process) { Via = program.Via, Start = program.Start, Close = program.Close,
            GivesWeather = p.Plugin is ISimWeather, IsClient = p.Plugin is INetworkClient, Tracks = p.Plugin is IFlightTracker,
            WithSim = program.Start is null && p.Plugin is (IGroundHandling or ILoadingStatus),
            ByHand = [.. (manifest.Window?.Controls ?? []).Where(c => c.For.Count == 0).Select(c => c.Key)] };
    })) { Rules = Rules, Plugins = _all, Scenarios = Scenarios, Known = Known, PlansOfBookings = _airlines.ToDictionary(a => a.Key.Id, a => a.Value.PlanOfBooking is not null) };

    /// <summary>The same ones for every list of programs made here.</summary>
    internal Setup.SwitchedOffRules Rules { get; } = new();

    /// <summary>The profiles of the aircraft in use.</summary>
    public AircraftProfiles Profiles => new(_all.Where(p => p.Usable).Select(p => p.Manifest?.Profile).OfType<AircraftProfile>());

    /// <summary>Also one that was left out, by the id it has here.</summary>
    public PluginEntry? Find(string id) => _all.FirstOrDefault(p => p.Id == id);

    /// <summary>The plugin whose sign-in with this key has a press of its own; null when none that wayPoint took declares one.</summary>
    public PluginEntry? SignedInByPress(string site) => _all.FirstOrDefault(p => p.Manifest?.SignIn is { ByPress: true } s && s.Site == site);

    /// <summary>The setting that is this saved value, with its plugin; null when no plugin that wayPoint took declares it.</summary>
    public (PluginManifest Manifest, PluginSetting Setting)? Declared(string saved) => _all.Select(p => p.Manifest).OfType<PluginManifest>()
        .SelectMany(m => m.Settings.Where(s => s.Saved == saved && s.Kind != SettingKind.Info).Select(s => ((PluginManifest, PluginSetting)?)(m, s))).FirstOrDefault();

    /// <summary>What is saved under this name is what its plugin declares; also when no plugin that wayPoint took declares it.</summary>
    public bool Fits(string saved, object value) => Declared(saved) is not { } declared || SettingCheck.Fits(declared.Manifest, declared.Setting, value);

    /// <summary>Those that fill a contract or a role, in the order of the list. One that has failed is still among them, and says so when asked.</summary>
    public IReadOnlyList<Filled<T>> Filling<T>() where T : class, IContract =>
        _all.Where(p => p.Manifest is not null).Select(p => (p, Part: p.Plugin as T)).Where(p => p.Part is not null).Select(p => new Filled<T>(p.p, p.Part!)).ToList();

    /// <summary>The plugin of this id in this role; null when it is not here, was refused, or is no such one. No other is given for it.</summary>
    public Filled<T>? Filler<T>(string? id) where T : class, IRole => id is null ? null : Filling<T>().FirstOrDefault(p => p.Plugin.Id == id);

    private sealed class Host(PluginEntry plugin, Func<PluginManifest, Type, IHostService?>? services) : IPluginHost
    {
        public T Get<T>() where T : class, IHostService
        {
            if (HostServices.CapabilityOf(typeof(T)) is not { } capability || !plugin.Manifest!.Capabilities.Contains(capability))
            {
                // Said to the core at once: the plugin may keep the exception to itself.
                plugin.Fail("it asked for something it did not declare");
                throw new ServiceRefusedException();
            }
            return services?.Invoke(plugin.Manifest, typeof(T)) as T ?? throw new NotSupportedException("wayPoint has no such service.");
        }
    }
}

/// <summary>Which capability hands out which service. Those of the core's own work hand out none.</summary>
public static class HostServices
{
    public static IReadOnlyDictionary<string, Type> ByCapability { get; } = new Dictionary<string, Type>
    {
        [Capability.SimRead] = typeof(ISimReader), [Capability.LoopbackGet] = typeof(ILoopbackReader), [Capability.OutsideHttp] = typeof(IOutsideClient),
        [Capability.PageWindow] = typeof(IOwnPages), [Capability.FilesRead] = typeof(IRootedFiles), [Capability.InstallRead] = typeof(IInstallReader),
        [Capability.ProcessWatch] = typeof(IOwnProcess), [Capability.WindowRead] = typeof(IOwnWindowReader), [Capability.WindowPress] = typeof(IOwnWindowPresser),
        [Capability.Secret] = typeof(IOwnSecrets), [Capability.PluginFile] = typeof(ICompanionFile), [Capability.PipeOwn] = typeof(ICompanionPipe),
    };

    /// <summary>Null for a type that is no host service.</summary>
    public static string? CapabilityOf(Type service) => ByCapability.Where(s => s.Value == service).Select(s => s.Key).FirstOrDefault();
}
