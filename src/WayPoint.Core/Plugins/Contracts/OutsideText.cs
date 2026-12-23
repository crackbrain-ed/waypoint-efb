using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>For a site that writes its texts as a page. A plugin has no other way to read one, as it may not use <c>System.Net</c>.</summary>
public static partial class OutsideText
{
    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    /// <summary>One line without its control and format characters, such as one that turns the writing round, and no longer than this.</summary>
    public static string Cut(string value, int longest)
    {
        var clean = new string([.. value.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format)]);
        return clean.Length <= longest ? clean : clean[..longest];
    }

    /// <summary>The words alone: without the tags, and each sign as it is read.</summary>
    public static string Plain(string html) => WebUtility.HtmlDecode(Tags().Replace(html, " ")).Trim();
}
