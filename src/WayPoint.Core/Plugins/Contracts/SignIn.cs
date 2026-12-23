using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// For <see cref="Capability.PageWindow"/>: the site the pilot signs in at, in a window of wayPoint's own. It is data: the core
/// opens the window on the declared hosts alone, sends it one look and nothing else, and asks <see cref="ISignInPage"/> what
/// the look says.
/// </summary>
/// <param name="Site">The key its state is shown under. Only one plugin can have it.</param>
/// <param name="Title">What the window is for. The core adds that it is wayPoint's.</param>
/// <param name="Host">Where it starts: a host of the plugin's own pages. Null: at the address the pilot gave, for the plugin that has <see cref="SiteUse.PilotsPages"/>.</param>
/// <param name="Path">The page it starts at, the one that tells whether the pilot is signed in.</param>
/// <param name="Script">
/// The name of the look's file, without ".js", in the plugin's own folder. It is built into the program: the body of a
/// JavaScript function that reads the page, presses nothing and returns what it saw. <c>signIn()</c> and <c>robot()</c> are there for it.
/// </param>
public sealed record PluginSignIn(string Site, string Title, string? Host, string Path, string Script)
{
    /// <summary>Where its sign-in leads besides its own pages. No other plugin can have one of them.</summary>
    public ImmutableList<string> Hosts { get; init; } = [];

    /// <summary>Nothing but signing in is done on those hosts: every page there is a step of it.</summary>
    public bool HostsAreSteps { get; init; }

    /// <summary>
    /// Whose email and password the pilot signs in with there, for the notice in a window that a provider's sign-in refuses. Null where the
    /// site is at the pilot's own address: then it is the name of that site, or the airline's.
    /// </summary>
    public string? Account { get; init; }

    /// <summary>The pilot can open the window by a press of its own.</summary>
    public bool ByPress { get; init; }
}

/// <param name="Address">Its scheme, host and path. That there was more, such as a code, is not told.</param>
/// <param name="Start">Where the window began.</param>
/// <param name="SignInStep">The address is a step of signing in: a second factor, a forgotten password.</param>
/// <param name="Json">What the look returned, as the page said it: nothing in it is to be trusted.</param>
public sealed record SeenPage(string Address, string Start, bool SignInStep, string Json);

/// <param name="Value">What the site knows it by.</param>
public sealed record PageOption(string Value, string Text);

/// <param name="SignedIn">Null when the page says nothing of it.</param>
public sealed record SignInLook(bool? SignedIn)
{
    /// <summary>Signed in, and the page has not shown all it can yet: the window stays a few seconds for it.</summary>
    public bool MoreToCome { get; init; }
    /// <summary>The pilot's own airframes, where the page lists them.</summary>
    public ImmutableList<PageOption> Airframes { get; init; } = [];
}

/// <summary>What a look at the page of <see cref="PluginManifest.SignIn"/> says.</summary>
public interface ISignInPage : IContract
{
    /// <summary>A pure function of what it is given. An answer of the page with a wrong shape is "can't tell".</summary>
    Answer<SignInLook> Judge(SeenPage page);
}
