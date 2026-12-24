using System.Globalization;
using System.Text;

namespace WayPoint.Core.Setup;

/// <summary>
/// What wayPoint calls the pilot. It stays in the settings file of this PC and is told to wayPoint's own window alone: never to a
/// device, a log, a report or a service.
/// </summary>
public static class PilotName
{
    public const int Longest = 20;
    private const string Refused = "<>&\"`";
    /// <summary>Two signs without a width that some scripts and pictures are written with.</summary>
    private const int NonJoiner = 0x200C, Joiner = 0x200D;

    /// <summary>The name as it is kept, without the space around it: empty for none, null for one that is refused.</summary>
    public static string? Parse(string typed)
    {
        var name = typed.Trim();
        int signs = 0, seen = 0;
        foreach (var sign in name.EnumerateRunes())
        {
            if (++signs > Longest || !Fits(sign)) return null;
            if (sign.Value is not (NonJoiner or Joiner)) seen++;
        }
        return signs > 0 && seen == 0 ? null : name;
    }

    /// <summary>What a settings file says, held to the same rule: a file changed by hand names nobody rather than anything else.</summary>
    public static string? Clean(string? read) => read is not null && Parse(read) is { Length: > 0 } name ? name : null;

    private static bool Fits(Rune sign) => sign != Rune.ReplacementChar && !(sign.IsAscii && Refused.Contains((char)sign.Value))
        && (sign.Value is NonJoiner or Joiner || Rune.GetUnicodeCategory(sign) is not (UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator));
}
