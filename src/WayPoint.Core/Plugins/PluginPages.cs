using System.Text.Json;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>
/// Where the windows of each plugin come from: the <c>page.window</c> it is handed, and the sign-in it declares. A window opens on
/// the plugin's own hosts alone, and runs a script that was built into the program. Whatever goes wrong is "can't tell", in words
/// that hold nothing of the page.
/// </summary>
/// <param name="host">Null opens nothing.</param>
/// <param name="plugins">Asked at each use: this stands before the plugins start.</param>
/// <param name="standIn">On a fake run, the page on this PC that stands for a plugin's site; null for one without. Its own addresses are then never opened.</param>
/// <param name="listed">Told the airframes a sign-in page listed, with the site's key.</param>
public sealed class PluginPages(IPageWindowHost? host, Func<PluginRegistry> plugins, Func<string, Uri?>? standIn = null,
    Action<string, IReadOnlyList<PageOption>>? listed = null, Action<string>? log = null)
{
    private const string Look = """{"do":"look"}""";

    /// <summary>The longest answer of a page that is read, in characters. The longest one the sign-in scripts give is far below it.</summary>
    public const int LongestAnswer = 64 * 1024;

    /// <summary>For a run without windows.</summary>
    public static PluginPages Nothing { get; } = new(null, () => throw new NotSupportedException());

    /// <summary>The host the pilot gave for this plugin, where it opens pages there; null while none is saved.</summary>
    public Func<string, string?> PilotsHost { get; set; } = _ => null;

    public IOwnPages For(PluginManifest plugin) => new Own(this, plugin.Id);

    /// <summary>The window for a site's sign-in; null for a site nobody in use declares, and while there is nowhere to start.</summary>
    public SessionPage? SignIn(string site)
    {
        if (plugins().Filling<ISignInPage>().FirstOrDefault(p => p.Plugin.Manifest!.SignIn?.Site == site) is not { } page) return null;
        var (plugin, signIn) = (page.Plugin, page.Plugin.Manifest!.SignIn!);
        if ((signIn.Host ?? PilotsHost(plugin.Id)) is not { } at || Place(plugin, new Uri($"https://{at}{signIn.Path}")) is not { } place
            || ScriptOf(plugin, signIn.Script) is not { } script) return null;
        var steps = StepsOf(plugin);
        return new(Titled(signIn.Title), place.Start, place.Rules, script, Look, async answer =>
        {
            if (answer.Json is not { Length: <= LongestAnswer } json) return default;
            var seen = new SeenPage(PageOf(answer.Address), PageOf(place.Start), SignInPages.Is(answer.Address, hosts: steps), json);
            if (!(await page.AskAsync((p, _) => Task.FromResult(p.Judge(seen)), CancellationToken.None)).Is(out var look)) return default;
            if (look.Airframes is { Count: > 0 } airframes) listed?.Invoke(site, airframes);
            return (look.SignedIn switch { true => SessionState.SignedIn, false => SessionState.SignedOut, _ => null }, look.MoreToCome);
        }) { Plugin = plugin.Id, StepHosts = steps, Account = AccountOf(plugin.Manifest!, place.Start) };
    }

    /// <summary>What a plugin is told of where a page is: a sign-in carries a code of the pilot's in the rest of its address.</summary>
    internal static string PageOf(Uri address) => address.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);

    private static IReadOnlyList<string> StepsOf(PluginEntry plugin) => plugin.Manifest!.SignIn is { HostsAreSteps: true } signIn ? signIn.Hosts : [];

    /// <summary>
    /// The window for the filing form of a network; null for an address that is not its own, and without its script. Nothing is
    /// asked of the plugin.
    /// </summary>
    /// <param name="address">The plan's filing link, checked by <see cref="Network.NetworkFiling.AddressOf"/>.</param>
    public Network.FilingPlace? Filing(Network.NetworkFiling on, Uri address)
    {
        if (plugins().Find(on.Plugin) is not { Manifest: { } manifest } plugin || Place(plugin, address) is not { } place
            || on.Script is not { } name || ScriptOf(plugin, name) is not { } script) return null;
        return new(Titled(manifest.SignIn?.Title ?? on.Site), Titled(on.Site), place.Start, place.Rules, script, StepsOf(plugin)) { Account = AccountOf(manifest, place.Start) };
    }

    /// <summary>
    /// The airline of a flight or of the pilot, at the address the pilot saved. Null for any other address, for one another plugin holds, and without
    /// its pages' scripts: then nothing is opened. Nothing is asked of the plugin.
    /// </summary>
    /// <param name="id">Its plugin; no other is looked at. Null: the pilot's.</param>
    public Booking.Lists.AirlineSource? Airline(Uri on, string? id = null)
    {
        if (plugins().Filler<IAirline>(id ?? plugins().Scenarios.Pilots.Airline) is not { Plugin: { Usable: true, Manifest: { } manifest } plugin } airline) return null;
        if (manifest.Airline is not { } declared) return new(airline, null, null);
        Uri? At(string? path) => path is null ? null : Place(plugin, new Uri(on, path))?.Start;
        if (Place(plugin, new Uri(on, declared.Flights)) is not { } place || At(declared.Events) is not { } events
            || ScriptOf(plugin, declared.Script) is not { } script || ScriptOf(plugin, declared.EventsScript) is not { } eventsScript) return null;
        var name = manifest.Sites.First(s => s.Use == SiteUse.PilotsPages).Name;
        var roles = new FlightRoles(plugins());
        roles.Choose<IAirline>(plugin.Id);
        Filled<T>? Part<T>() where T : class, IContract => plugins().Filling<T>().FirstOrDefault(p => p.Plugin == plugin);
        // A script that is missing takes its own press away and nothing else.
        Booking.Lists.PressPlace? Presses(string? file, string title) => file is not null && ScriptOf(plugin, file) is { } its ? new(Titled(title), its) : null;
        return new(airline, Part<IAirlinePages>(),
            new(name, Titled(manifest.SignIn!.Title), place.Rules, place.Start, events, script, eventsScript, At(declared.Choice), At(declared.Booking))
            {
                Paths = Booking.AirlinePaths.Of(declared), Account = AccountOf(manifest, place.Start), Books = Presses(declared.Books?.Script, name), Jumpseats = Presses(declared.Jumpseats?.Script, $"Jumpseat in {name}"),
                // The looks of a switch are those of the lists. A window that only reads has no script that presses.
                Switches = Presses(declared.SwitchScript, manifest.SignIn!.Title) is { } switches ? switches with { Script = $"function (command) {{ return command.do === 'pick' ? ({switches.Script})(command) : ({script})(command); }}" } : null,
            }) { Booking = Part<IBookingPage>(), Jumpseat = Part<IJumpseatPage>(), Roles = roles };
    }

    /// <summary>
    /// The window for the page a plan is made on; null for an address that is not the planner's own, and without its script. Nothing
    /// is asked of the plugin.
    /// </summary>
    public Plans.PlanPlace? Planning(Plans.PlanMaking on, Uri address)
    {
        if (plugins().Find(on.Plugin) is not { Manifest: { Planning: { Script: { } name, MadePath: { } made } } manifest } plugin
            || Place(plugin, address) is not { } place || ScriptOf(plugin, name) is not { } script) return null;
        return new(Titled(plugin.Name), place.Start, place.Rules, script, made, manifest.SignIn?.Hosts ?? []) { Account = AccountOf(manifest, place.Start) };
    }

    /// <summary>The name the plugin gives the account, or its own site's where the pilot's address is on it: an airline's own domain has no name but the airline's.</summary>
    private static string? AccountOf(PluginManifest manifest, Uri start) => manifest.SignIn is { Account: { } own } ? own : manifest.SignIn is { } signIn && manifest.Sites.FirstOrDefault(s => s.Use == SiteUse.PilotsPages) is { } site
        && signIn.Hosts.Any(h => start.Host == h || start.Host.EndsWith("." + h, StringComparison.Ordinal)) ? site.Name : null;

    private static string Titled(string words) => words + " · wayPoint";

    /// <summary>Where a window of the plugin's starts and all it may show; null for an address that is not its own.</summary>
    private (Uri Start, PageRules Rules)? Place(PluginEntry plugin, Uri address)
    {
        if (plugin is not { Usable: true, Manifest: { } manifest } || address is not { Scheme: "https", IsDefaultPort: true, UserInfo: "" }) return null;
        var hosts = manifest.Sites.Where(s => s.Use == SiteUse.Pages).SelectMany(s => s.Hosts).ToList();
        if (manifest.Sites.Any(s => s.Use == SiteUse.PilotsPages) && PilotsHost(manifest.Id) is { } pilots && !HeldByAnother(manifest, pilots)) hosts.Add(pilots);
        if (!hosts.Contains(address.Host)) return null;
        // The real host is dropped before the window sees an address.
        if (standIn is not null) return standIn(plugin.Id) is { } origin ? (new(origin, address.PathAndQuery), new([origin])) : null;
        return (address, new([.. hosts.Concat(manifest.SignIn?.Hosts ?? []).Distinct().Select(h => new Uri("https://" + h))]));
    }

    private bool HeldByAnother(PluginManifest manifest, string name) => plugins().All.Any(p => p.Manifest is { } other && other.Id != manifest.Id
        && ManifestCheck.Holds(other).Contains(ManifestCheck.KeyOf(new(ClaimKind.Host, name))));

    /// <summary>The file of this name in the plugin's own folder, as it was built in. Its folder is the plugin's namespace, so another's is not to be had.</summary>
    private string? ScriptOf(PluginEntry plugin, string name)
    {
        if (plugin.Plugin?.GetType() is not { Assembly.IsDynamic: false } type || !ManifestCheck.IsScript(name)) return null;
        using var file = type.Assembly.GetManifestResourceStream(type, name + ".js");
        if (file is null)
        {
            log?.Invoke($"Plugin {plugin.Id}: it has no such page script.");
            return null;
        }
        using var text = new StreamReader(file);
        return "function (command) {\n" + PageSigns.Robot + PageSigns.SignIn + text.ReadToEnd() + "\n}";
    }

    private Answer<IOwnWindow> Open(string id, string address, string name)
    {
        static Answer<IOwnWindow> No(string why) => Answer.CantTell<IOwnWindow>(why);
        if (host is null) return No("no window on this run");
        if (plugins().Find(id) is not { } plugin || !Uri.TryCreate(address, UriKind.Absolute, out var to) || Place(plugin, to) is not { } place)
            return No("not an address of a declared page");
        if (ScriptOf(plugin, name) is not { } script) return No("no such script");
        if (host.Until(place.Start) is { } held) return No(held.Words);
        var window = new Window();
        window.Opened(host.Open(new(Titled(plugin.Name), place.Start, place.Rules, script) { Plugin = id }, _ => window.Close()));
        return Answer.Of<IOwnWindow>(window);
    }

    private sealed class Own(PluginPages of, string plugin) : IOwnPages
    {
        public Answer<IOwnWindow> Open(string address, string script) => of.Open(plugin, address, script);
    }

    private sealed class Window : IOwnWindow
    {
        private readonly object _gate = new();
        private IPageWindow? _window;
        private bool _closed;

        public void Opened(IPageWindow window)
        {
            lock (_gate)
            {
                _window = window;
                if (!_closed) return;
            }
            // It ended while it was opened.
            window.Close();
        }

        public async Task<Answer<string>> AskAsync(string command, CancellationToken ct)
        {
            static Answer<string> No(string why) => Answer.CantTell<string>(why);
            string value;
            // Written anew, so what the page is handed is a value whatever it holds.
            try { value = JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(command)); }
            catch (JsonException) { return No("the command is not JSON"); }
            IPageWindow? window;
            lock (_gate) window = _closed ? null : _window;
            if (window is null) return No("the window is gone");
            // As an act: nothing the plugin's script does passes for a click of the pilot's.
            return await window.AskAsync(value, acts: true).WaitAsync(ct) switch
            {
                null => No("no page yet"),
                { Check: true } => No("a security check stands before the page"),
                { Json.Length: > LongestAnswer } => No("the page's answer is too long"),
                { Json: { } json } => Answer.Of(json),
                _ => No("the page said nothing"),
            };
        }

        public void Close()
        {
            IPageWindow? window;
            lock (_gate) (window, _closed) = (_window, true);
            window?.Close();
        }
    }
}
