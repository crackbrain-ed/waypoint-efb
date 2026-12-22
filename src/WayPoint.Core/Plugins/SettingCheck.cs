using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Plugins;

/// <summary>Whether a value may be saved for a declared setting. The core asks, whatever the page let through.</summary>
public static class SettingCheck
{
    /// <param name="value">What was sent: a bool, a whole number or a text.</param>
    public static bool Fits(PluginManifest manifest, PluginSetting setting, object? value) => setting.Kind switch
    {
        SettingKind.Switch => value is bool,
        SettingKind.Number => value is int n && n >= setting.Min && n <= setting.Max,
        SettingKind.Choice => value is string s && setting.Choices.Any(c => c.Value == s),
        SettingKind.Account or SettingKind.Secret => value is string s && setting.Shapes.Any(shape => IsOf(shape, s.Trim(), manifest)),
        _ => false,
    };

    /// <summary>The id has the form this network declares for its own.</summary>
    public static bool IsMember(PluginManifest? network, MemberId id) =>
        network?.Settings.Any(s => s is { Kind: SettingKind.Account, Saved: not null } && Fits(network, s, id.Value)) == true;

    private static bool IsOf(ValueShape shape, string text, PluginManifest manifest) => text.Length >= shape.From && text.Length <= shape.To && shape.Kind switch
    {
        ShapeKind.Digits => text.All(char.IsAsciiDigit),
        ShapeKind.Word => text.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'),
        ShapeKind.Text => !text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)),
        ShapeKind.Token => !text.Any(char.IsWhiteSpace),
        ShapeKind.Address => AirlineSite.Parse(text) is not null,
        ShapeKind.HostAddress => AirlineSite.Parse(text) is { } site
            && manifest.Claims.Any(c => c.Kind == ClaimKind.Host && c.Name.Equals(site.Host, StringComparison.OrdinalIgnoreCase)),
        _ => false,
    };
}
