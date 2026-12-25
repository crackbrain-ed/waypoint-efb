using System.Globalization;

namespace WayPoint.Core.Plugins;

/// <summary>
/// A version as it is shown: the text its plugin or its program gives, and nothing wayPoint knows about it. It is compared with
/// no other one.
/// </summary>
public static class VersionText
{
    public const int Most = 24;

    /// <summary>
    /// One short line, up to the "+" that build data stands behind, without control characters or marks that turn the text around;
    /// null when nothing is left.
    /// </summary>
    public static string? Of(string? given)
    {
        if (given is null) return null;
        var plain = string.Concat(given.Split('+')[0].EnumerateRunes().Where(Shown).Select(r => r.ToString())).Trim();
        if (plain.Length > Most) plain = plain[..(char.IsHighSurrogate(plain[Most - 1]) ? Most - 1 : Most)].TrimEnd();
        return plain.Length > 0 ? plain : null;
    }

    /// <summary>A program's: its product version, and without one its file version, where nothing but noughts is none.</summary>
    public static string? Of(string? product, string? file) => Of(product) ?? (Of(file) is { } own && own.Any(c => c is not ('0' or '.' or ',' or ' ')) ? own : null);

    private static bool Shown(System.Text.Rune r) => r != System.Text.Rune.ReplacementChar && System.Text.Rune.GetUnicodeCategory(r) is not
        (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);
}
