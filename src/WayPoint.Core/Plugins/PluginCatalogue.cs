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
/// <param name="Reason">Why it failed, in plain words; null while it has not.</param>
public sealed record CataloguePlugin(string Id, string Name, PluginGroup? Group, string? Icon, string? Tint, string? Benefit, PluginState State, string? Reason)
{
    /// <summary>Whether the pilot uses this program; left out where there is no such tick.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Ticked { get; init; }

    /// <summary>Left out when it has none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CatalogueSetting>? Settings { get; init; }
}

/// <summary>What <c>GET /api/plugins</c> answers: how each plugin is shown, how it stands and what is set, and nothing of what it may do or reach.</summary>
public sealed record PluginCatalogue(IReadOnlyList<CataloguePlugin> Plugins)
{
    /// <param name="facts">Null where nothing is known but the plugins: then there are no settings.</param>
    /// <param name="mayUse">Whether the page that asked may use this route. Without it nothing may be changed.</param>
    public static PluginCatalogue Of(PluginRegistry registry, IPluginFacts? facts = null, Func<string, bool>? mayUse = null) =>
        // The aircraft are not shown yet: their group comes with their profiles.
        new(registry.All.Where(p => p.Manifest?.Kind != PluginKind.Aircraft).Select(p => One(p, facts, mayUse ?? (_ => false))).ToList());

    private static CataloguePlugin One(PluginEntry plugin, IPluginFacts? facts, Func<string, bool> mayUse)
    {
        var (m, trouble) = (plugin.Manifest, plugin.Trouble);
        var program = m is { Kind: PluginKind.App } ? facts?.Program(m.Id) : null;
        var settings = m is null || facts is null ? [] : m.Settings.Select(s => Shown(s, facts, mayUse)).OfType<CatalogueSetting>().ToList();
        return new(plugin.Id, plugin.Name, m is null ? null : GroupOf(m.Kind), m?.Icon, m?.Tint, m?.Benefit,
            trouble is null ? StateOf(program, settings) : PluginState.Failed, trouble)
        {
            Ticked = program?.Ticked, Settings = settings.Count > 0 ? settings : null,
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
    private static CatalogueSetting? Shown(PluginSetting s, IPluginFacts facts, Func<string, bool> mayUse)
    {
        var saved = s.Saved is { } name ? facts.Saved(name) : null;
        if (s.Saved is not null && saved is null) return null;
        var save = s.Kind switch { SettingKind.Info => null, SettingKind.SignIn => facts.SignIn(s.Site!), _ => saved!.Save };
        var secret = s.Kind == SettingKind.Secret;
        return new(s.Key, s.Kind, s.Label, s.Help, secret ? (saved!.Value is null ? NotSet : Set) : saved?.Value, secret && s.ShowsEnding && saved!.Ending is { Length: 4 } ending ? ending : null,
            s.Min, s.Max, s.Choices.Count > 0 ? s.Choices : null, s.Site is { } site ? facts.Session(site) : null, s.Words, s.Link,
            Route(save), secret && saved!.Value is not null ? Route(saved.Remove) : null, s.Kind == SettingKind.Info ? null : save is not null && mayUse(save.Route));
        CatalogueRoute? Route(SettingRoute? r) => r is null ? null : new(r.Route.Replace("{site}", s.Site), r.Field, r.With);
    }

    /// <summary>The kind decides it; a plugin has no say.</summary>
    public static PluginGroup GroupOf(PluginKind kind) => kind switch
    {
        PluginKind.App => PluginGroup.Apps,
        PluginKind.Aircraft => PluginGroup.Aircraft,
        _ => PluginGroup.Networks,
    };
}
