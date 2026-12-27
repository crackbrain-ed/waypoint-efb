using System.Text.Json;
using System.Text.Json.Serialization;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Apps;

/// <summary>When wayPoint starts an app the pilot switched on.</summary>
public enum AppMoment { WithWayPoint, OnStart, BeforeSim, SimRuns }

/// <param name="Exe">The program's file name, only where it is known.</param>
/// <param name="Tool">The plugin that has this program: it keeps its own rules and is found by the detector.</param>
/// <param name="Example">It stands on the invented PC of the replay.</param>
/// <param name="NoVersion">What its program says of a version is not the app's own, so none is shown.</param>
public sealed record KnownApp(
    string Id, string Group, string Name, IReadOnlyList<string> Names, string? Exe, AppMoment Moment, string? Tool, bool Example = false, bool NoVersion = false);

public sealed record KnownGroup(string Id, string Title);

/// <summary>The common simmer apps wayPoint looks for (integrations.md section 21), as data that is built in with the plugins and read from no file.</summary>
public sealed class KnownApps
{
    private sealed record File_(List<Group> Groups);
    private sealed record Group(string Id, string Title, List<Entry> Apps);
    private sealed record Entry(string Id, string Name, List<string> Names, AppMoment Moment, string? Exe = null, string? Tool = null, bool Example = false, bool NoVersion = false);

    public KnownApps(IReadOnlyList<KnownGroup> groups, IReadOnlyList<KnownApp> apps) => (Groups, Apps) = (groups, apps);

    public IReadOnlyList<KnownGroup> Groups { get; }
    public IReadOnlyList<KnownApp> Apps { get; }

    public KnownApp? Find(string id) => Apps.FirstOrDefault(a => a.Id == id);

    /// <summary>For a core that was given none.</summary>
    public static KnownApps None { get; } = new([], []);

    public static KnownApps Read(string list)
    {
        var file = JsonSerializer.Deserialize<File_>(list, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        })!;
        return new(
            file.Groups.Select(g => new KnownGroup(g.Id, g.Title)).ToList(),
            file.Groups.SelectMany(g => g.Apps.Select(a => new KnownApp(
                a.Id, g.Id, a.Name, a.Names, a.Exe, a.Moment, a.Tool, a.Example, a.NoVersion))).ToList());
    }
}
