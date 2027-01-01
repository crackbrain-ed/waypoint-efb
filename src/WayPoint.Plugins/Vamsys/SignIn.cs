using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vamsys;

/// <summary>What a page of the airline's site says. Signed in is what only a pilot who is signed in gets to see there.</summary>
public sealed partial class VamsysPlugin : ISignInPage
{
    private const string Routes = "/phoenix/flight-center/routes", Dispatch = "/phoenix/flight-center/dispatch/", Choice = "/select";
    private const int LongestPath = 500;

    [GeneratedRegex(@"^/phoenix/flight-center/booking/[A-Za-z0-9-]{1,32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Booking();

    private sealed record Look(bool Ready, bool SignIn, bool Robot, string Path, bool AdditionalBooking, bool ListRead, bool Form, MustRead? Notices);

    public Answer<SignInLook> Judge(SeenPage page)
    {
        if (PageJson.Read(page.Json, Read) is not { } look) return Answer.CantTell<SignInLook>("the page's answer has another shape");
        return Answer.Of(new SignInLook(SignedIn(look, page)));
    }

    private static bool? SignedIn(Look look, SeenPage page)
    {
        if (!look.Ready) return null;
        if (look.Robot || page.SignInStep) return false;
        var path = new Uri(page.Address).AbsolutePath;
        if (look.Path != path) return null;
        if (path.Length > 1 && path.EndsWith('/')) path = path[..^1];
        // vAMSYS shows the choice page only to a pilot who is signed in: whatever its look says, it never says signed out.
        if (path == Choice) return null;
        if (look.SignIn) return false;
        // Notices are shown to a pilot who is signed in, and to no other.
        var signedIn = look.Notices is { Said: true } or { Listed: true } || look.AdditionalBooking || (path == Routes && look.ListRead) || (IsDispatch(path) && look.Form) || Booking().IsMatch(path);
        return signedIn ? true : null;
    }

    private static bool IsDispatch(string path) => path.StartsWith(Dispatch, StringComparison.Ordinal)
        && path[Dispatch.Length..].Split('/') is [{ Length: > 0 }, { Length: > 0 }];

    private static Look? Read(JsonElement root)
    {
        if (root.Bool("ready") is not { } ready || root.Bool("signIn") is not { } signIn || root.Bool("robot") is not { } robot || root.Text("path") is not { } path
            || root.Bool("additionalBooking") is not { } additional || root.Bool("listRead") is not { } listRead
            || Shown(root, "from") is not { } from || Shown(root, "aircraft") is not { } aircraft) return null;
        // The same cut as every text of a page gets; a longer path is no page of the site.
        return new(ready, signIn, robot, path.Length > LongestPath ? "" : path, additional, listRead, from || aircraft, Notices(root));
    }

    /// <summary>Whether the form shows this field; what stands in it is not looked at. Null for neither a text nor null.</summary>
    private static bool? Shown(JsonElement root, string name) => !root.TryGetProperty(name, out var v) ? null
        : v.ValueKind switch { JsonValueKind.String => true, JsonValueKind.Null => false, _ => null };
}
