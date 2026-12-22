using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>What a manifest must be before anything of its plugin is used.</summary>
public static partial class ManifestCheck
{
    public const int LongestName = 40, LongestBenefit = 120, MostClaims = 100;

    /// <summary>The tool icons of the design system's set. A test holds this list to it.</summary>
    public static IReadOnlySet<string> Icons { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "app", "briefcase", "cloud", "eye", "fuel", "gauge", "globe", "hangar", "headset", "keyboard", "map", "plane", "pulse", "radio-tower",
        "record", "route", "sim", "ticket", "truck",
    };

    /// <summary>The design system's tints.</summary>
    public static IReadOnlySet<string> Tints { get; } = new HashSet<string>(StringComparer.Ordinal)
        { "azure", "copper", "cyan", "indigo", "olive", "plum", "rose", "sand", "slate", "teal" };

    [GeneratedRegex(@"^[a-z][A-Za-z0-9-]{1,31}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdShape();

    [GeneratedRegex(@"^[0-9]{1,4}(\.[0-9]{1,4}){1,3}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionShape();

    [GeneratedRegex(@"^(?=.{4,253}\z)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]([a-z0-9-]{0,61}[a-z0-9])\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostShape();

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_. -]{0,62}[A-Za-z0-9_]\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProcessShape();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyShape();

    [GeneratedRegex(@"^/api(/[a-z0-9-]+|/\{[a-z]+\})+\z", RegexOptions.CultureInvariant)]
    private static partial Regex RouteShape();

    [GeneratedRegex(@"\{[a-z]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteValue();

    public static bool IsId(string? id) => id is not null && IdShape().IsMatch(id);

    public static bool IsName(string? name) => IsLine(name, LongestName);

    /// <summary>One line of plain text: nothing that is not seen, or that turns the text round.</summary>
    private static bool IsLine(string? text, int longest) =>
        text is { Length: > 0 } && text.Length <= longest && text.Trim().Length == text.Length
        && !text.EnumerateRunes().Any(r => r == System.Text.Rune.ReplacementChar || System.Text.Rune.GetUnicodeCategory(r)
            is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned);

    /// <summary>A claim is written in one way only, so the same thing can't be claimed twice under two spellings.</summary>
    private static bool IsClaim(PluginClaim? claim) => claim is { Name: { } name } && claim.Kind switch
    {
        ClaimKind.Host => HostShape().IsMatch(name),
        ClaimKind.Process => ProcessShape().IsMatch(name) && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase),
        ClaimKind.Variable or ClaimKind.SessionSite or ClaimKind.SecretSlot => KeyShape().IsMatch(name),
        ClaimKind.Route => RouteShape().IsMatch(name),
        _ => false,
    };

    /// <summary>What two claims are compared by. A route's values have names that say nothing.</summary>
    internal static (ClaimKind Kind, string Name) KeyOf(PluginClaim claim) =>
        (claim.Kind, (claim.Kind == ClaimKind.Route ? RouteValue().Replace(claim.Name, "{}") : claim.Name).ToUpperInvariant());

    /// <summary>Why the manifest is refused, in words that hold nothing of it; null when it is in order.</summary>
    public static string? Refuse(PluginManifest? manifest)
    {
        if (manifest is null) return "it has no manifest";
        if (!IsId(manifest.Id)) return "its id is not valid";
        if (!IsName(manifest.Name)) return "its name is not valid";
        if (!Enum.IsDefined(manifest.Kind)) return "its kind is not known";
        if (manifest.Version is null || !VersionShape().IsMatch(manifest.Version)) return "its version is not valid";
        if (manifest.Contract != PluginManifest.CurrentContract) return "it was made for another wayPoint";
        if (manifest.Icon is null || !Icons.Contains(manifest.Icon)) return "its icon is not known";
        if (manifest.Tint is null || !Tints.Contains(manifest.Tint)) return "its tint is not known";
        if (!IsLine(manifest.Benefit, LongestBenefit)) return "its line of benefit is not valid";
        if (manifest.Capabilities is not { } asked || asked.Any(c => !Capability.All.Contains(c))) return "it asks for something wayPoint does not have";
        if (asked.Distinct(StringComparer.Ordinal).Count() != asked.Count) return "it asks for something twice";
        if (asked.Except(Capability.For(manifest.Kind)).Any()) return "it asks for something its kind may not have";
        if (manifest.Claims is not { Count: <= MostClaims } claims || !claims.All(IsClaim)) return "it claims something that is not valid";
        return claims.Select(KeyOf).Distinct().Count() == claims.Count ? null : "it claims something twice";
    }
}
