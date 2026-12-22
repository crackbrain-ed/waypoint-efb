using System.Collections.Immutable;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>The plan's own filing link is untrusted input: only the page a network declares is one.</summary>
public static class FilingLink
{
    private const int MaxLength = 8192;

    public static Uri? Of(PluginFiling? page, string? link) =>
        page is not null && link is { Length: <= MaxLength } && Uri.TryCreate(link, UriKind.Absolute, out var address)
        && address is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } && address.Host == page.Host && address.AbsolutePath == page.Path
            ? address : null;

    /// <summary>Whether the address is the filing page of one of the networks.</summary>
    public static bool Is(PluginRegistry? plugins, Uri address) =>
        plugins?.Filling<IFlyingNetwork>().Any(n => Of(n.Plugin.Manifest?.Filing, address.AbsoluteUri) is not null) == true;
}

/// <summary>
/// How the flight's own network takes a plan. The core decides whether, when and that it is once; what is read and pressed on the
/// page is the network's plugin's, and it goes to no other. It needs no client.
/// </summary>
public sealed class NetworkFiling
{
    private readonly PluginEntry _network;
    private readonly FlyingNetworkFacts _facts;
    private readonly PluginFiling _page;
    private readonly FlightRoles _roles;
    private readonly Filled<IFilingPage>? _form;

    private NetworkFiling(PluginEntry network, FlyingNetworkFacts facts, PluginFiling page, FlightRoles roles, Filled<IFilingPage>? form) =>
        (_network, _facts, _page, _roles, _form) = (network, facts, page, roles, form);

    /// <summary>It is looked up; nothing is asked of the plugin. Null when a plan can't be filed there: the pilot is asked.</summary>
    /// <param name="network">The id of the network the flight is flown on.</param>
    public static NetworkFiling? Of(PluginRegistry? plugins, string? network)
    {
        if (network is null || plugins?.Find(network) is not { Manifest.Filing: { } page } entry
            || plugins.FactsOf(entry) is not { Filing: DoneBy.Page or DoneBy.Link } facts) return null;
        var roles = new FlightRoles(plugins);
        return roles.Choose<IFlyingNetwork>(network) == RoleChoice.Chosen
            ? new(entry, facts, page, roles, plugins.Filling<IFilingPage>().FirstOrDefault(p => p.Plugin == entry)) : null;
    }

    public string Plugin => _network.Id;

    /// <summary>What sentences call the network, the site its filing page is on, and the button that files.</summary>
    public string Name => _network.Name;
    public string Site => _network.Manifest!.Sites.First(s => s.Use == SiteUse.Pages && s.Hosts.Contains(_page.Host)).Name;
    public string? Button => _page.Button;

    /// <summary>wayPoint can file in a window of its own. Without it the pilot files on the page the link opens.</summary>
    public bool InWindow => _facts.Filing == DoneBy.Page && _page.Script is not null && _form is not null && _network.Failed is null;

    internal string? Script => _page.Script;

    /// <summary>The plan's filing link for this network; null when it has none that leads to its page.</summary>
    // A plan carries one link until K24, which is for the network Tools.FiledOn.
    public Uri? AddressOf(PlanSummary? plan) => _facts.FilingLinkKey == Tools.FiledOn ? FilingLink.Of(_page, plan?.FilingLink) : null;

    /// <summary>The flight plan inside an address <see cref="AddressOf"/> gave; null when it can't be read.</summary>
    public FilingText? TextIn(Uri address) => FilingText.Parse(address, _page.Text, _page.Endurance);

    public FilingText? TextOf(PlanSummary? plan) => AddressOf(plan) is { } address ? TextIn(address) : null;

    /// <summary>What the form's look says, by the plugin. Null, as for a page that says nothing, when that can't be told.</summary>
    public async Task<FilingLook?> ReadAsync(string json, CancellationToken ct)
    {
        if (_form is null || json.Length > PluginPages.LongestAnswer) return null;
        return (await _form.AskAsync((p, _) => Task.FromResult(p.Read(json)), ct)).Is(out var look) && Holds(look) ? look with
        {
            Fields = FilingFields.All.ToImmutableDictionary(f => f.Key, f => look.Fields.GetValueOrDefault(f.Key) is { Length: <= FilingFields.Longest } value ? value : null),
        } : null;
    }

    private static bool Holds(FilingLook look) =>
        double.IsFinite(look.Origin) && look is { Errors: >= 0, Buttons: >= 0, Usable: >= 0, Fields: not null };

    /// <summary>The one press, by the plugin of this network and no other. It is never tried again.</summary>
    /// <param name="allowed">Whether the pilot's switch is on now.</param>
    /// <param name="shown">Every value the form showed, each found to agree with the plan.</param>
    public Task<Answer<ActState>> FileAsync(Func<bool> allowed, IReadOnlyDictionary<string, string> shown, IOpenForm form, CancellationToken ct)
    {
        string? More(string field) => shown.GetValueOrDefault(field);
        var plan = new FilingHandOver(shown["callsign"], shown["type"], shown["departure"], shown["destination"], shown["alternate"], shown["level"],
            shown["offBlock"], shown["route"], More("equipment"), More("transponder"), More("speed"), More("eet"), More("endurance"), More("pob"), More("remarks"));
        return new PluginActions(action => action == Capability.File && allowed()).DoAsync<IFilesPlans>(_roles, (p, stop) => p.FileAsync(plan, form, stop), ct, onAPage: true);
    }
}
