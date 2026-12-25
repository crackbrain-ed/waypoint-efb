using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What only one plugin may hold: a second claim on the same name is refused.</summary>
public enum ClaimKind
{
    /// <summary>A host as in an address, in lower case. Also held by declaring a site or a sign-in.</summary>
    Host,
    /// <summary>A program's process name, without ".exe". Also held by declaring the program.</summary>
    Process,
    /// <summary>The key of a sim variable, "plugin.key" for one a plugin declares.</summary>
    Variable,
    /// <summary>The key of a site the pilot signs in at.</summary>
    SessionSite,
    /// <summary>The key of a secret.</summary>
    SecretSlot,
    /// <summary>A path of wayPoint's own server. Also held by declaring the route.</summary>
    Route,
    /// <summary>One of the pilot's saved values. A plugin holds it by declaring a setting, never by a claim of its own.</summary>
    SavedValue,
    /// <summary>A field of a flight written down for a replay. Held by declaring a variable, in the same way.</summary>
    FixtureField,
    /// <summary>The key of an outside site, and the pages at the address the pilot gave. Held by declaring the site, in the same way.</summary>
    OutsideSite,
    /// <summary>The name of a companion's pipe or file. Held by declaring it, in the same way.</summary>
    Companion,
    /// <summary>The file of a report's reminder. Held by declaring it, in the same way.</summary>
    ReportFile,
}

public sealed record PluginClaim(ClaimKind Kind, string Name);

public enum RouteMethod { Get, Post }

/// <summary>A path of wayPoint's own server. wayPoint runs what is behind it, and puts its own guards before it: a plugin can ask for one more, never for one less.</summary>
/// <param name="Key">What is behind it, by the name wayPoint knows it by.</param>
/// <param name="Path">Such as /api/flights/{id}/example. One path is one route.</param>
public sealed record PluginRoute(string Key, RouteMethod Method, string Path)
{
    /// <summary>For this PC only, with the line another device is told; null for every device that is signed in.</summary>
    public string? OnThePc { get; init; }
}

/// <summary>What a plugin says of itself. The core checks it before anything of the plugin is used.</summary>
/// <param name="Id">The id the pilot's settings hold.</param>
/// <param name="Version">The plugin's own version, such as 1.0.13.</param>
/// <param name="Contract">The version of these contracts it was made for: <see cref="CurrentContract"/>.</param>
/// <param name="Icon">A name of the design system's set.</param>
/// <param name="Tint">The colour of its tile, by name.</param>
/// <param name="Benefit">One line: what it gives the pilot.</param>
public sealed record PluginManifest(string Id, string Name, PluginKind Kind, string Version, int Contract, string Icon, string Tint, string Benefit)
{
    public const int CurrentContract = 1;

    /// <summary>One line: what the pilot goes without while it is switched off. Null for the general one of its kind. No switch is declared: every plugin has one.</summary>
    public string? WhenOff { get; init; }

    public ImmutableList<string> Capabilities { get; init; } = [];
    public ImmutableList<PluginClaim> Claims { get; init; } = [];
    public ImmutableList<PluginSetting> Settings { get; init; } = [];
    public ImmutableList<PluginVariable> Variables { get; init; } = [];

    /// <summary>For <see cref="Capability.OutsideHttp"/>, and for <see cref="Capability.PageWindow"/> where no call is made: the sites it asks or opens.</summary>
    public ImmutableList<PluginSite> Sites { get; init; } = [];

    /// <summary>Where its links lead: they open in the pilot's own browser, and wayPoint asks nothing there. No other plugin can have one of them.</summary>
    public ImmutableList<string> LinkHosts { get; init; } = [];

    /// <summary>
    /// For a flying network: how the address of a pilot's own flight on its map begins. The core puts the pilot's id behind it and
    /// opens it in the pilot's own browser; wayPoint asks nothing there. No other plugin can have its host.
    /// </summary>
    public string? MapStart { get; init; }

    /// <summary>For <see cref="Capability.PageWindow"/>: where the pilot signs in; null when nobody does.</summary>
    public PluginSignIn? SignIn { get; init; }

    /// <summary>For <see cref="Capability.MakePlan"/>: the page a plan is made on; null when there is none.</summary>
    public PluginPlanning? Planning { get; init; }

    /// <summary>For <see cref="Capability.File"/> of a flying network: where a plan is filed; null when nowhere.</summary>
    public PluginFiling? Filing { get; init; }

    /// <summary>For an airline whose lists are at the address the pilot gave; null for one that is asked in another way.</summary>
    public PluginAirline? Airline { get; init; }

    /// <summary>The paths of wayPoint's own server that are for this plugin.</summary>
    public ImmutableList<PluginRoute> Routes { get; init; } = [];

    /// <summary>For a source of real flights, which can't be without it: how long its answers are kept.</summary>
    public AnswersKept? Keeps { get; init; }

    /// <summary>For <see cref="Capability.LoopbackGet"/>; null reads nothing there.</summary>
    public LoopbackAccess? Loopback { get; init; }

    /// <summary>For <see cref="Capability.InstallRead"/>: the plugin's own program; null when it has none.</summary>
    public ProgramAccess? Program { get; init; }

    /// <summary>The buttons in the window of <see cref="Program"/>; null when the plugin looks at no window.</summary>
    public OwnWindow? Window { get; init; }

    /// <summary>
    /// For a flight tracker: the name of the small file in which the core keeps the reminder of a report not seen as sent. It
    /// ends in "-report.json".
    /// </summary>
    public string? ReportFile { get; init; }

    /// <summary>
    /// The files of the data folder that hold what the pilot chose for this plugin, each called after it: its id, a dash, one word and
    /// ".json". "Reset settings" takes them away, also when the plugin itself can't be used.
    /// </summary>
    public ImmutableList<string> SetupFiles { get; init; } = [];

    /// <summary>For <see cref="Capability.PipeOwn"/>; null when it has no companion to talk to.</summary>
    public OwnPipe? Pipe { get; init; }

    /// <summary>For <see cref="Capability.PluginFile"/>; null puts nothing beside the program.</summary>
    public OwnFile? File { get; init; }

    /// <summary>What the page says under "Where do I find it?"; null when there is nothing to find.</summary>
    public PluginHelp? Help { get; init; }

    /// <summary>For an aircraft: what its variables mean and which aircraft it is for. Its variables are the manifest's.</summary>
    public AircraftProfile? Profile { get; init; }
}
