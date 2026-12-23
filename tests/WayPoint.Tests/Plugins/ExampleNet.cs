using System.Collections.Immutable;
using System.Globalization;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// An invented network that is like VATSIM in nothing but its role: ids of two letters and four digits, a feed of lines made once
/// a minute and perhaps without a time, stations named the other way round, and no outlines, history, events or map.
/// </summary>
/// <param name="keeps">It hands on what it read within the minute; without that it asks outside whenever it is asked.</param>
internal class ExampleNet(string id = "examplenet", ImmutableList<PluginRoute>? routes = null, bool filings = true, string? eventsSite = null, bool keeps = true) : IPlugin, IFlyingNetwork
{
    public const string Host = "data.example-net.example";
    private IPluginHost _host = null!;
    private (DateTimeOffset Asked, string Text)? _kept;

    /// <summary>With another's id and routes it takes that network's place, until a flight chooses its own (K24).</summary>
    public PluginManifest Manifest { get; } = new(id, "Example Net", PluginKind.Network, "1.0.0", PluginManifest.CurrentContract, "globe", "teal", "An example.")
    {
        Capabilities = [Capability.OutsideHttp],
        Sites =
        [
            new("ExampleFeed", "Example Net", TimeSpan.FromSeconds(60), 70, 1000, "read Example Net", "read") { Hosts = [Host], ReadsAgain = true },
            new("ExamplePilot", "Example Net", TimeSpan.FromSeconds(1), 70, 1000, "read Example Net", "read") { Hosts = [Host], PathPart = "plans" },
        ],
        Routes = routes ?? [],
        Settings =
        [
            new("id", SettingKind.Account, "Example Net ID") { Saved = id, Shapes = [new(ShapeKind.Word, 6, 6)] },
            // With VATSIM's place it has its switch too, though it takes no plan.
            .. id == "vatsim" ? new PluginSetting[] { new("fileForMe", SettingKind.Info, "File") { Saved = "fileForMe", Use = SettingUse.File, Link = "flows" } } : [],
        ],
    };

    public FlyingNetworkFacts Facts { get; } = new() { Names = ["Example Net"], EventsSite = eventsSite };

    public void Start(IPluginHost host) => _host = host;

    public Answer<NetworkStationKind> KindOf(string station) => Answer.Of(Kind(station));

    private static NetworkStationKind Kind(string station) => station.Split(' ')[0] switch
    {
        "Tower" => NetworkStationKind.Tower, "Radar" => NetworkStationKind.Approach, "Area" => NetworkStationKind.Centre, _ => NetworkStationKind.Other,
    };

    public async Task<Answer<NetworkLook>> LookAsync(string? memberId, DateTimeOffset now, CancellationToken ct)
    {
        if (keeps && _kept is { } kept && now - kept.Asked < TimeSpan.FromSeconds(60)) return Look(kept.Text, memberId, kept.Asked);
        var answer = await _host.Get<IOutsideClient>().GetAsync($"https://{Host}/online", ct);
        if (!answer.Is(out var text)) return answer.As<NetworkLook>();
        if (text.StartsWith(ExampleAir.Sorry)) return Answer.CantTell<NetworkLook>(text[ExampleAir.Sorry.Length..]);
        _kept = (now, text);
        return Look(text, memberId, null);
    }

    private static Answer<NetworkLook> Look(string text, string? memberId, DateTimeOffset? keptFrom)
    {
        var lines = Lines(text).ToList();
        var made = lines.Where(l => l[0] == "made").Select(l => DateTimeOffset.Parse(l[1], CultureInfo.InvariantCulture)).ToList();
        if (made.Count > 1) return Answer.Unreadable<NetworkLook>();
        var pilots = lines.Where(l => l[0] == "pilot").ToList();
        var mine = pilots.Find(p => p[1] == memberId);
        return Answer.Of(new NetworkLook(made.Count == 0 ? null : made[0], mine is null ? null : new(mine[2], mine[3], mine[4], Plan(mine[2], mine[5])), null,
            [.. pilots.Where(p => p != mine).Select(p => p[2])],
            [.. lines.Where(l => l[0] == "station").Select(l => new NetworkStation(l[1], Kind(l[1]), l[1].Split(' ')[^1], l[2]))]) { KeptFrom = keptFrom });
    }

    public async Task<Answer<ImmutableList<FiledPlan>>> FiledAsync(string memberId, CancellationToken ct)
    {
        if (!filings) return Answer.NotGiven<ImmutableList<FiledPlan>>();
        var answer = await _host.Get<IOutsideClient>().GetAsync($"https://{Host}/plans/{memberId}", ct);
        return !answer.Is(out var text) ? answer.As<ImmutableList<FiledPlan>>()
            : Answer.Of<ImmutableList<FiledPlan>>([.. Lines(text).Select(l => Plan(l[1], l[2]) with { FiledAt = DateTimeOffset.Parse(l[3], CultureInfo.InvariantCulture) })]);
    }

    private static FiledPlan Plan(string callsign, string plan) => plan.Split('>') is var p ? new(callsign, p[0], p[1], p[2], p[3], p[4], p[5], null) : null!;

    protected static IEnumerable<string[]> Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split('|'));
}
