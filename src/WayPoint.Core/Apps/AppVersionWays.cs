using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Apps;

/// <summary>Where the installed version stands: one place for each app, and no other is looked at when it says nothing.</summary>
public enum AppVersionRead { ProductVersion, FileVersion, UninstallEntry, OwnFile }

/// <summary>What the app does by itself about a newer version, where its maker says so.</summary>
public enum AppSaysItself { None, AsksAtStart, ShowsIt }

/// <summary>What a version has to look like, whole, and which of its numbers count.</summary>
public sealed class VersionPattern
{
    /// <summary>A longer text is no version. The product version of a program may carry a long build mark.</summary>
    public const int MostText = 128;

    private readonly Regex _whole;
    private readonly int[] _parts;

    /// <param name="parts">From 1, in the order they are compared in.</param>
    [JsonConstructor]
    public VersionPattern(string pattern, IReadOnlyList<int> parts)
    {
        if (parts.Count == 0 || parts.Any(p => p < 1)) throw new JsonException("A pattern names the parts that count, from 1.");
        (Pattern, Parts, _parts) = (pattern, parts, [.. parts]);
        _whole = new($@"\A(?:{pattern})\z", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
    }

    public string Pattern { get; }
    public IReadOnlyList<int> Parts { get; }

    /// <summary>The numbers that count; one that is missing is 0. Null when the text does not fit, or all of them are 0: that is no version.</summary>
    public IReadOnlyList<int>? Numbers(string? text)
    {
        if (text is null || text.Length > MostText || !_whole.IsMatch(text)) return null;
        var given = text.Split('.');
        var numbers = new int[_parts.Length];
        for (var i = 0; i < numbers.Length; i++)
            if (_parts[i] <= given.Length && !int.TryParse(given[_parts[i] - 1], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return null;
        return numbers.Any(n => n > 0) ? numbers : null;
    }

    /// <summary>The parts that count alone, as they are written. Null where they are the front of the number, and for a text that does not fit.</summary>
    public string? Counted(string? text)
    {
        if (_parts.Select((part, i) => part == i + 1).All(front => front) || Numbers(text) is null) return null;
        var given = text!.Split('.');
        return string.Join('.', _parts.Where(p => p <= given.Length).Select(p => given[p - 1]));
    }
}

/// <summary>How one app's installed version is read and compared with the listed one.</summary>
/// <param name="Id">The app's, as the known apps have it.</param>
/// <param name="File">Of <see cref="AppVersionRead.OwnFile"/>: the file's name.</param>
/// <param name="Field">The field of that file that holds the version.</param>
/// <param name="Above">Of <see cref="AppVersionRead.OwnFile"/>: how many folders above the program's own the file lies.</param>
/// <param name="Prefix">Taken off the installed text, where it stands.</param>
/// <param name="CutAtPlus">The installed text ends at a "+", where a mark of the build begins.</param>
/// <param name="Page">The maker's page. Null when the table's address is none that may be opened.</param>
public sealed record AppVersionWay(
    string Id, AppVersionRead Read, VersionPattern Installed, VersionPattern Listed, Uri? Page, string? File = null, string? Field = null,
    int Above = 0, string? Prefix = null, bool CutAtPlus = false, AppSaysItself SaysItself = AppSaysItself.None);

/// <summary>The apps whose version wayPoint can compare, as data that is built in with the plugins and read from no file.</summary>
public sealed class AppVersionWays
{
    private sealed record File_(List<string> Hosts, List<Entry> Apps);
    private sealed record Entry(
        string Id, AppVersionRead Read, VersionPattern Installed, VersionPattern Listed, string Page, string? File = null, string? Field = null,
        int Above = 0, string? Prefix = null, bool CutAtPlus = false, AppSaysItself SaysItself = AppSaysItself.None);

    private static readonly string[] Downloads = [".exe", ".msi", ".zip"];

    public AppVersionWays(IReadOnlyList<AppVersionWay> all) => All = all;

    public IReadOnlyList<AppVersionWay> All { get; }

    public AppVersionWay? Find(string id) => All.FirstOrDefault(a => a.Id == id);

    /// <summary>For a core that was given none.</summary>
    public static AppVersionWays None { get; } = new([]);

    public static AppVersionWays Read(string table)
    {
        // A name that is not known is a slip in the table: it stops the tests, not a comparison.
        var file = JsonSerializer.Deserialize<File_>(table, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
        })!;
        return new(file.Apps.Select(a => new AppVersionWay(
            a.Id, a.Read, a.Installed, a.Listed, PageOf(a.Page, file.Hosts), a.File, a.Field, a.Above, a.Prefix, a.CutAtPlus, a.SaysItself)).ToList());
    }

    /// <summary>A page over https on one of the table's own hosts, and no download.</summary>
    private static Uri? PageOf(string page, IReadOnlyList<string> hosts) =>
        Uri.TryCreate(page, UriKind.Absolute, out var at) && at is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } && hosts.Contains(at.Host)
        && !Downloads.Any(d => Uri.UnescapeDataString(at.AbsolutePath).TrimEnd('/').EndsWith(d, StringComparison.OrdinalIgnoreCase)) ? at : null;
}
