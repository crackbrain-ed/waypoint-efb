using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>The closed set of fields the page can draw. The kind also decides how the core checks a value.</summary>
public enum SettingKind
{
    Switch,
    /// <summary>A whole number from <see cref="PluginSetting.Min"/> to <see cref="PluginSetting.Max"/>.</summary>
    Number,
    /// <summary>One of <see cref="PluginSetting.Choices"/>.</summary>
    Choice,
    /// <summary>Who the pilot is at a service: a text of one of <see cref="PluginSetting.Shapes"/>.</summary>
    Account,
    /// <summary>As an account, but no page ever gets it back: only whether it is set.</summary>
    Secret,
    /// <summary>Whether the pilot is signed in at <see cref="PluginSetting.Site"/>, and the press that signs in.</summary>
    SignIn,
    /// <summary>Words, with a link to where the thing is changed. It takes no value.</summary>
    Info,
}

/// <summary>The closed set of checks for a text the pilot types. Spaces around it never count.</summary>
public enum ShapeKind
{
    /// <summary>Digits only.</summary>
    Digits,
    /// <summary>Letters, digits, "_" and "-".</summary>
    Word,
    /// <summary>Any characters that are seen, and no space inside.</summary>
    Text,
    /// <summary>No space inside, and nothing more: a key is judged by the service it is for.</summary>
    Token,
    /// <summary>The https address of a site with a name; "https://" may be left out.</summary>
    Address,
    /// <summary>As <see cref="Address"/>, and on a host the plugin claims.</summary>
    HostAddress,
}

/// <param name="From">The fewest characters.</param>
/// <param name="To">The most characters.</param>
public sealed record ValueShape(ShapeKind Kind, int From, int To);

public sealed record SettingChoice(string Value, string Label);

/// <summary>One field of a plugin's row, as data. The core keeps the value, checks it and shows it.</summary>
/// <param name="Key">The setting's name within the plugin.</param>
/// <param name="Label">What the page writes beside it.</param>
public sealed record PluginSetting(string Key, SettingKind Kind, string Label)
{
    public string? Help { get; init; }
    /// <summary>The saved value it is. Only one plugin can have it.</summary>
    public string? Saved { get; init; }
    public int? Min { get; init; }
    public int? Max { get; init; }
    public ImmutableList<SettingChoice> Choices { get; init; } = [];
    /// <summary>A text passes when it is of one of them.</summary>
    public ImmutableList<ValueShape> Shapes { get; init; } = [];
    /// <summary>
    /// For a <see cref="SettingKind.Secret"/> alone: the page shows its last four characters. Only for the one key whose
    /// ending the page showed before there were plugins; every other secret is "set" and nothing more.
    /// </summary>
    public bool ShowsEnding { get; init; }
    /// <summary>The key of the site to sign in at. Only one plugin can have it.</summary>
    public string? Site { get; init; }
    /// <summary>What an <see cref="SettingKind.Info"/> says, where it is no saved value.</summary>
    public string? Words { get; init; }
    /// <summary>Where an <see cref="SettingKind.Info"/> leads: "flows", or "plugins/" and a plugin's id. Only an aircraft's leads nowhere.</summary>
    public string? Link { get; init; }
}
