using System.Collections.Immutable;
using System.Text.Json.Serialization;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

public enum PluginGroup { Networks, Apps, Aircraft }

public enum PluginState
{
    On,
    Off,
    /// <summary>Not found on this PC.</summary>
    NotFound,
    /// <summary>An account field or a key is empty.</summary>
    NotSetUp,
    SignInNeeded,
    Failed,
    /// <summary>A file of the pilot's that did not pass its checks.</summary>
    NotUsed,
}

/// <summary>A declared setting with its value. What its kind has no use for is left out.</summary>
/// <param name="Value">For a secret "set" or "not set", and never the secret.</param>
/// <param name="Session">A sign-in's state: checking, signedIn, signedOut or cantTell.</param>
/// <param name="Save">Where the value is saved; for a sign-in, the press.</param>
/// <param name="CanChange">Whether the page that asked may change it from where it is.</param>
public sealed record CatalogueSetting(string Key, SettingKind Kind, string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Help,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Ending,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Min,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Max,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<SettingChoice>? Choices,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Session,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Words,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Link,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CatalogueRoute? Save,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CatalogueRoute? Remove,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CanChange);

/// <summary>A route of today's, with the names its body takes.</summary>
public sealed record CatalogueRoute(string Route,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Field,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableDictionary<string, string>? With);

/// <summary>One plugin as the page gets it. All of it is text the page draws as text.</summary>
/// <param name="Reason">Why it failed or is not used, in plain words; else null.</param>
public sealed record CataloguePlugin(string Id, string Name, PluginGroup? Group, string? Icon, string? Tint, string? Benefit, PluginState State, string? Reason)
{
    /// <summary>The plugin's own version, as it says it; left out where it says none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Version { get; init; }

    /// <summary>The version of the program itself, as its file says it; left out when it is not found or says none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ProgramVersion { get; init; }

    /// <summary>Whether the pilot uses this program; left out where there is no such tick.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Ticked { get; init; }

    /// <summary>While it is off: what the pilot goes without, in one line. Left out while it is on.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WhenOff { get; init; }

    /// <summary>True for a file of the pilot's own; left out for all that is built in.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Yours { get; init; }

    /// <summary>True while a switch of the pilot's keeps it out, also where the state says something worse; left out while it is on.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsOff { get; init; }

    /// <summary>What switches it on and off, where the page that asked may do that; else left out.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CatalogueRoute? Use { get; init; }

    /// <summary>Left out when it has none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CatalogueSetting>? Settings { get; init; }
}

/// <summary>What <c>GET /api/plugins</c> answers: how each plugin is shown, how it stands and what is set, and nothing of what it may do or reach.</summary>
public sealed record PluginCatalogue(IReadOnlyList<CataloguePlugin> Plugins)
{
    /// <summary>Only for a page that asked for it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CataloguePage? Page { get; init; }

    /// <param name="facts">Null where nothing is known but the plugins: then there are no settings.</param>
    /// <param name="mayUse">Whether the page that asked may use this route. Without it nothing may be changed.</param>
    /// <param name="own">The pilot's own aircraft profiles, each with whether it is in use.</param>
    /// <param name="switches">With the switch of each plugin that is no program.</param>
    public static PluginCatalogue Of(PluginRegistry registry, IPluginFacts? facts = null, Func<string, bool>? mayUse = null, IEnumerable<(OwnProfile File, bool On)>? own = null,
        bool switches = false) =>
        new([.. registry.All.Select(p => One(p, facts, mayUse ?? (_ => false), switches)), .. (own ?? []).Select(o => Yours(o.File, o.On, mayUse?.Invoke(SettingsRoute) == true))]);

    /// <summary>The one route for what a plugin can have set and has no route of its own for.</summary>
    public const string SettingsRoute = "/api/plugins/{id}/settings";

    /// <summary>The key of the switch that says whether a plugin is used.</summary>
    public const string UseKey = "use";

    private static CataloguePlugin Yours(OwnProfile file, bool on, bool maySwitch)
    {
        if (file.Profile is not { } profile)
            return new(file.Id, file.Name, PluginGroup.Aircraft, "plane", "slate", null, PluginState.NotUsed, $"{char.ToUpperInvariant(file.Refused![0])}{file.Refused[1..]}.") { Yours = true };
        var shown = AircraftCheck.ManifestOf(profile);
        var says = shown.Settings.Select(s => new CatalogueSetting(s.Key, s.Kind, s.Label, null, null, null, null, null, null, null, s.Words, null, null, null, null)).ToList();
        return new(shown.Id, shown.Name, PluginGroup.Aircraft, shown.Icon, shown.Tint, shown.Benefit, on ? PluginState.On : PluginState.Off, null)
        {
            Yours = true, Settings = says.Count > 0 ? says : null, IsOff = on ? null : true,
            // The file as it was shown goes along: what is switched on is what the pilot saw.
            Use = maySwitch ? new(SettingsRoute.Replace("{id}", shown.Id), "value", ImmutableDictionary<string, string>.Empty.Add("key", UseKey).Add("version", profile.Own!)) : null,
        };
    }

    private static CataloguePlugin One(PluginEntry plugin, IPluginFacts? facts, Func<string, bool> mayUse, bool switches)
    {
        var (m, trouble) = (plugin.Manifest, plugin.Trouble);
        var program = m is { Kind: PluginKind.App } ? facts?.Program(m.Id) : null;
        var settings = m is null || facts is null ? [] : m.Settings.Select(s => Shown(m, s, facts, mayUse)).OfType<CatalogueSetting>().ToList();
        var (off, needs) = (plugin.Off, plugin.Needs);
        var state = trouble is not null ? PluginState.Failed : program is { Found: false } ? PluginState.NotFound : off is not null ? PluginState.Off : StateOf(program, settings);
        // A program is switched by its tick, and one that has failed can be switched off too.
        var use = switches && m is { Kind: not PluginKind.App } && facts?.Version is { } version && mayUse(SettingsRoute)
            ? new CatalogueRoute(SettingsRoute.Replace("{id}", m.Id), "value", ImmutableDictionary<string, string>.Empty.Add("key", UseKey).Add("version", version)) : null;
        return new(plugin.Id, plugin.Name, m is null ? null : GroupOf(m.Kind), m?.Icon, m?.Tint, m?.Benefit,
            state, trouble ?? (state == PluginState.Off ? needs : null))
        {
            Use = use, WhenOff = off is not null || program is { Ticked: false } ? plugin.WhenOff : null, IsOff = off is not null || program is { Ticked: false } ? true : null,
            Ticked = program?.Ticked, Settings = settings.Count > 0 ? settings : null,
            Version = VersionText.Of(m?.Version), ProgramVersion = program is { Found: true } ? VersionText.Of(program.Version) : null,
        };
    }

    /// <summary>From the worst down, so that "on" is said only of what works.</summary>
    private static PluginState StateOf(ProgramFacts? program, IReadOnlyList<CatalogueSetting> settings) =>
        program is { Found: false } ? PluginState.NotFound
        : program is { Ticked: false } ? PluginState.Off
        : settings.Any(s => (s.Kind == SettingKind.Account && s.Value is null) || (s.Kind == SettingKind.Secret && s.Value is NotSet)) ? PluginState.NotSetUp
        : settings.Any(s => s.Session == "signedOut") ? PluginState.SignInNeeded
        : PluginState.On;

    private const string Set = "set", NotSet = "not set";

    /// <summary>Null for one that is no saved value a plugin may have.</summary>
    private static CatalogueSetting? Shown(PluginManifest m, PluginSetting s, IPluginFacts facts, Func<string, bool> mayUse)
    {
        var saved = s.Saved is not null ? facts.Saved(m, s) : null;
        if (s.Saved is not null && saved is null) return null;
        var save = s.Kind switch { SettingKind.Info => null, SettingKind.SignIn => facts.SignIn(s.Site!), _ => saved!.Save };
        var secret = s.Kind == SettingKind.Secret;
        return new(s.Key, s.Kind, s.Label, s.Help, secret ? (saved!.Value is null ? NotSet : Set) : saved?.Value, secret && s.ShowsEnding && saved!.Ending is { Length: 4 } ending ? ending : null,
            s.Min, s.Max, s.Choices.Count > 0 ? s.Choices : null, s.Site is { } site ? facts.Session(site) : null, s.Words, s.Link,
            Route(save), secret && saved!.Value is not null ? Route(saved.Remove) : null, s.Kind == SettingKind.Info ? null : save is not null && mayUse(save.Route));
        CatalogueRoute? Route(SettingRoute? r) => r is null ? null : new(r.Route.Replace("{site}", s.Site).Replace("{id}", m.Id), r.Field, r.With);
    }

    /// <summary>The kind decides it; a plugin has no say.</summary>
    public static PluginGroup GroupOf(PluginKind kind) => kind switch
    {
        PluginKind.App => PluginGroup.Apps,
        PluginKind.Aircraft => PluginGroup.Aircraft,
        _ => PluginGroup.Networks,
    };
}
