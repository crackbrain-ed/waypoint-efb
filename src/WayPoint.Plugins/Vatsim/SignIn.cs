using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

/// <summary>What the filing form says without any values in it: its button being there means signed in.</summary>
public sealed partial class VatsimPlugin : ISignInPage
{
    private sealed record Look(bool Ready, bool SignIn, bool Robot, int Buttons);

    public Answer<SignInLook> Judge(SeenPage page)
    {
        if (PageJson.Read(page.Json, Read) is not { } look) return Answer.CantTell<SignInLook>("the page's answer has another shape");
        // A challenge (Cloudflare's, before VATSIM's own page) needs the pilot: it is a sign-in to be done, in the window.
        return Answer.Of(new SignInLook(!look.Ready ? null
            : look.SignIn || look.Robot || page.SignInStep || new Uri(page.Address).Host == SignInHost ? false
            : page.AtStart() && look.Buttons > 0 ? true : null));
    }

    private static Look? Read(JsonElement root) =>
        root.Bool("ready") is { } ready && root.Bool("signIn") is { } signIn && root.Bool("robot") is { } robot && root.Whole("buttons") is >= 0 and var buttons
            ? new(ready, signIn, robot, buttons) : null;
}
