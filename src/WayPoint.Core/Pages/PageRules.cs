namespace WayPoint.Core.Pages;

public enum PageVerdict { Load, Browser, Refuse }

/// <summary>What wayPoint's own window may show. The list is about pages; frames have a looser rule.</summary>
public sealed class PageRules
{
    private const string Loopback = "127.0.0.1";
    private readonly IReadOnlyList<Uri> _origins;

    /// <param name="origins">https on the default port, or http on 127.0.0.1 with its port.</param>
    public PageRules(IReadOnlyList<Uri> origins)
    {
        if (origins.Count == 0 || !origins.All(o => o.UserInfo == ""
                && (Https(o) || (o.Scheme == Uri.UriSchemeHttp && o.Host == Loopback))))
            throw new ArgumentException("An origin is https on the default port, or http on 127.0.0.1.", nameof(origins));
        _origins = origins.ToList();
    }

    public bool LocalOnly => _origins.All(o => o.Scheme == Uri.UriSchemeHttp && o.Host == Loopback);

    public PageVerdict Page(Uri address, bool clicked)
    {
        if (Allowed(address)) return PageVerdict.Load;
        return Https(address) && address.UserInfo == "" && !LooksAlike(address.Host) && clicked
            ? PageVerdict.Browser : PageVerdict.Refuse;
    }

    public bool Frame(Uri address) => LocalOnly
        ? Allowed(address)
        : address.Scheme == Uri.UriSchemeHttps || address.AbsoluteUri is "about:blank" or "about:srcdoc";

    /// <summary>
    /// Whether a navigation is the pilot's own click. The browser counts the program's navigations and scripted clicks as
    /// the user's too, so real input, a window in front and no press of the program's on this page are asked for as well.
    /// </summary>
    public static bool ByThePilot(bool userInitiated, bool redirected, bool own, bool inFront, bool recentInput, bool actedSinceLoad) =>
        userInitiated && !redirected && !own && inFront && recentInput && !actedSinceLoad;

    private bool Allowed(Uri address) => address.IsAbsoluteUri && address.UserInfo == ""
        && _origins.Any(o => o.Scheme == address.Scheme && o.Host == address.Host && o.Port == address.Port);

    private static bool Https(Uri address) => address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps && address.IsDefaultPort;

    /// <summary>A name made to be taken for an allowed one: it is not even handed to the browser.</summary>
    private bool LooksAlike(string host) => host.EndsWith('.') || _origins.Any(o => host.StartsWith(o.Host + ".", StringComparison.OrdinalIgnoreCase));
}
