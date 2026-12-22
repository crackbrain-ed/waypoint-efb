using System.Text.RegularExpressions;

namespace WayPoint.Plugins.SimBrief;

/// <summary>
/// The plan's PDF on SimBrief's site. The address is made here and only the file's name is taken from the plan, letters,
/// digits, "_" and "-" with ".pdf": whatever a plan says, the link stays in that one folder.
/// </summary>
public static partial class OfpLink
{
    private const string Folder = "https://www.simbrief.com/ofp/flightplans/";

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,120}\.pdf\z", RegexOptions.CultureInvariant)]
    private static partial Regex FileName();

    public static string? Of(string? file) => file is not null && FileName().IsMatch(file) ? Folder + file : null;
}
