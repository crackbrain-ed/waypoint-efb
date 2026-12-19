using System.Text.Json;
using System.Text.Json.Serialization;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Apps;

/// <summary>When wayPoint starts an app the pilot switched on.</summary>
public enum AppMoment { WithWayPoint, OnStart, BeforeSim, SimRuns }

/// <param name="Exe">The program's file name, only where it is known.</param>
/// <param name="Tool">Set for the five tools: they keep their own rules and are found by the detector.</param>
public sealed record KnownApp(
    string Id, string Group, string Name, IReadOnlyList<string> Names, string? Exe, AppMoment Moment, ToolId? Tool);

public sealed record KnownGroup(string Id, string Title);

/// <summary>The common simmer apps wayPoint looks for (integrations.md section 21), as data.</summary>
public sealed class KnownApps
{
    private sealed record File_(List<Group> Groups);
    private sealed record Group(string Id, string Title, List<Entry> Apps);
    private sealed record Entry(string Id, string Name, List<string> Names, AppMoment Moment, string? Exe = null, string? Tool = null);

    public KnownApps(IReadOnlyList<KnownGroup> groups, IReadOnlyList<KnownApp> apps) => (Groups, Apps) = (groups, apps);

    public IReadOnlyList<KnownGroup> Groups { get; }
    public IReadOnlyList<KnownApp> Apps { get; }

    public KnownApp? Find(string id) => Apps.FirstOrDefault(a => a.Id == id);

    public static KnownApps Shipped { get; } = Read();

    private static KnownApps Read()
    {
        using var stream = typeof(KnownApps).Assembly.GetManifestResourceStream("WayPoint.Core.Apps.known-apps.json")!;
        var file = JsonSerializer.Deserialize<File_>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        })!;
        return new(
            file.Groups.Select(g => new KnownGroup(g.Id, g.Title)).ToList(),
            file.Groups.SelectMany(g => g.Apps.Select(a => new KnownApp(
                a.Id, g.Id, a.Name, a.Names, a.Exe, a.Moment, a.Tool is null ? null : Tools.Parse(a.Tool)))).ToList());
    }
}
