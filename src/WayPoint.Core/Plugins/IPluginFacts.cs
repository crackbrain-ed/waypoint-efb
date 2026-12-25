using System.Collections.Immutable;

namespace WayPoint.Core.Plugins;

/// <summary>What wayPoint knows already of a plugin's program, its saved values and its sign-in. Nothing is looked up or measured for it.</summary>
public interface IPluginFacts
{
    /// <summary>The program with this id; null when it is none wayPoint looks for.</summary>
    ProgramFacts? Program(string id);

    /// <summary>The saved value a setting is; null when the plugin may not have the value of this name.</summary>
    SavedSetting? Saved(Contracts.PluginManifest plugin, Contracts.PluginSetting setting);

    /// <summary>checking, signedIn, signedOut or cantTell; null when nothing is known.</summary>
    string? Session(string site);

    /// <summary>The press that shows the site's own page to sign in at; null when wayPoint has none.</summary>
    SettingRoute? SignIn(string site);

    /// <summary>The settings as they are shown, which a switch sends back; null where nothing can be switched.</summary>
    string? Version => null;
}

public sealed record ProgramFacts(bool Found, bool Ticked)
{
    /// <summary>The program's own version, as it was read when the program was last looked for.</summary>
    public string? Version { get; init; }
}

/// <param name="Route">The route's pattern, as the server has it.</param>
/// <param name="Field">The field of the body that takes the value; null for a press without one.</param>
public sealed record SettingRoute(string Route, string? Field = null)
{
    /// <summary>What else the body holds.</summary>
    public ImmutableDictionary<string, string>? With { get; init; }
}

/// <param name="Value">A bool, a whole number or a text; null while it is not set. For a secret anything but the secret.</param>
/// <param name="Save">The route that saves it today.</param>
public sealed record SavedSetting(object? Value, SettingRoute Save)
{
    /// <summary>The last four of a secret. Shown only where the setting is declared with <see cref="Contracts.PluginSetting.ShowsEnding"/>.</summary>
    public string? Ending { get; init; }
    public SettingRoute? Remove { get; init; }
}
