using System.Net;

namespace WayPoint.Core.Pages;

/// <summary>
/// Sign-in providers that refuse a browser inside another program (Google says "This browser or app may not be secure").
/// wayPoint does not get around that: the move to the provider is stopped and the window says what to do instead.
/// </summary>
public static class EmbeddedSignIn
{
    /// <summary>The provider's name when <paramref name="address"/> is one of its sign-in pages; null otherwise.</summary>
    public static string? Refuses(Uri address)
    {
        if (address.Scheme is not ("https" or "http")) return null;
        var host = address.Host.ToLowerInvariant();
        bool Is(string domain) => host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);
        if (host == "accounts.google.com" || host.StartsWith("accounts.google.", StringComparison.Ordinal)) return "Google";
        if (Is("appleid.apple.com")) return "Apple";
        if (host is "login.microsoftonline.com" or "login.live.com" or "login.microsoft.com") return "Microsoft";
        if (Is("facebook.com") && (address.AbsolutePath.StartsWith("/login", StringComparison.OrdinalIgnoreCase)
            || address.AbsolutePath.StartsWith("/dialog/oauth", StringComparison.OrdinalIgnoreCase)
            || address.AbsolutePath.Contains("/dialog/oauth", StringComparison.OrdinalIgnoreCase))) return "Facebook";
        return null;
    }

    /// <summary>Whose account the window signs in to, from its first page.</summary>
    public static string Site(Uri start)
    {
        var host = start.Host.ToLowerInvariant();
        if (host.Contains("simbrief") || host.Contains("navigraph")) return "SimBrief (Navigraph)";
        if (host.Contains("vatsim")) return "VATSIM";
        if (host.Contains("vamsys")) return "vAMSYS";
        return "airline";
    }

    /// <summary>What a pop-up the page asks for becomes.</summary>
    public enum PopupMove { Nothing, SameWindow, Browser, Notice }

    /// <summary>
    /// A pop-up or a link to a new tab: a sign-in provider that refuses this window gets the notice, a page the window may
    /// show loads in it, and a link the pilot clicked opens in the pilot's browser. Anything else does nothing.
    /// </summary>
    public static PopupMove Popup(PageRules rules, Uri address, bool clicked)
    {
        if (Refuses(address) is not null) return PopupMove.Notice;
        return rules.Page(address, clicked) switch
        {
            PageVerdict.Load => PopupMove.SameWindow,
            PageVerdict.Browser => PopupMove.Browser,
            _ => PopupMove.Nothing,
        };
    }

    /// <summary>
    /// Whether a move of the window's page that is refused shows a notice rather than nothing: a page on the screen, sent
    /// over https to another site (a sign-in method of someone else's). A hidden window says nothing; it only stays.
    /// </summary>
    public static bool Explains(Uri address, bool shown) =>
        shown && address is { IsAbsoluteUri: true, Scheme: "https" } && address.UserInfo == "" && !address.IsLoopback;

    /// <summary>Where the notice's "Use my browser instead" points: a name that never exists, taken by the window before it loads.</summary>
    public static Uri UseBrowser { get; } = new("https://use-my-browser.waypoint.invalid/");

    private const string BrowserWords = "Use my browser instead";

    private static string BrowserLink(bool offered) =>
        offered ? $"""<a class="wp-embedded-refusal__open" href="{UseBrowser.AbsoluteUri}">{BrowserWords}</a>""" : "";

    public static (string Title, string Body) Elsewhere(string site, Uri address) => (
        "This sign-in method can't run inside wayPoint.",
        $"Use your {site} email and password, or open {address.Host} in your browser.");

    /// <summary>The notice for a move to another site: Back to sign-in, or open that page in the pilot's browser.</summary>
    /// <param name="browser">The flow can go on in the pilot's browser: offered in place of that one page, which needs it from its start.</param>
    public static string ElsewherePage(string site, Uri address, bool browser = false)
    {
        var (title, body) = Elsewhere(site, address);
        return Draw(title, body, address.Host, browser ? BrowserLink(true) : $"""<a class="wp-embedded-refusal__open" href="{WebUtility.HtmlEncode(address.AbsoluteUri)}">Open in your browser</a>""");
    }

    public static (string Title, string Body) Words(string provider, string site) => (
        $"{provider} doesn't allow signing in from inside other apps.",
        $"Sign in with your {site} email and password instead. If your account was made with {provider}, use 'Forgot your password?' once to set a password; your {provider} sign-in keeps working too.");

    /// <summary>The notice drawn in the window, in the design system's dark colours; its one button goes back to the sign-in page.</summary>
    /// <param name="browser">Offers to go on in the pilot's own browser.</param>
    public static string Page(string provider, string site, bool browser = false)
    {
        var (title, body) = Words(provider, site);
        return Draw(title, body, provider, BrowserLink(browser));
    }

    private static string Draw(string title, string body, string refused, string more)
    {
        return $$"""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><title>{{WebUtility.HtmlEncode(title)}}</title><style>
            :root { color-scheme: dark; }
            body { margin: 0; min-height: 100vh; display: grid; place-items: center; background: #0b0d10; color: #e7eaee;
              font: 15px/1.5 "Segoe UI Variable Text", "Segoe UI", system-ui, sans-serif; }
            .wp-embedded-refusal { box-sizing: border-box; max-width: 480px; margin: 24px; padding: 24px; border: 1px solid #2a2f37;
              border-radius: 12px; background: #15181d; }
            .wp-embedded-refusal__title { margin: 0 0 8px; font-size: 17px; font-weight: 600; }
            p { margin: 0 0 16px; color: #aeb6c2; }
            button { min-height: 40px; padding: 0 16px; border: 0; border-radius: 8px; background: #8ab4ff; color: #0b0d10;
              font: inherit; font-weight: 600; cursor: pointer; }
            button:focus-visible, a:focus-visible { outline: 2px solid #8ab4ff; outline-offset: 2px; }
            .wp-embedded-refusal__open { display: inline-flex; align-items: center; min-height: 40px; margin-left: 8px; padding: 0 12px;
              color: #8ab4ff; font-weight: 600; text-decoration: none; }
            </style></head><body><main class="wp-embedded-refusal" role="alert" data-refused="{{WebUtility.HtmlEncode(refused)}}">
            <p class="wp-embedded-refusal__title">{{WebUtility.HtmlEncode(title)}}</p>
            <p>{{WebUtility.HtmlEncode(body)}}</p>
            <button type="button" autofocus onclick="history.back()">Back to sign-in</button>{{more}}
            </main></body></html>
            """;
    }
}
