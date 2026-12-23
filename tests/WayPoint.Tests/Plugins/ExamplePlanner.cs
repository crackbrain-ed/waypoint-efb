using System.Collections.Immutable;
using System.Globalization;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// An invented planner that is like SimBrief in nothing but its role: it answers with lines, keeps no tag, has several plans of a
/// pilot, and gives no types, airframes or winds, and a filing link only when its line has one.
/// </summary>
internal sealed class ExamplePlanner : IPlugin, IPlanSource
{
    public const string Host = "plans.example-planner.example";
    private IPluginHost _host = null!;

    public PluginManifest Manifest { get; } = new("exampleplanner", "Example Planner", PluginKind.Network, "1.0.0", PluginManifest.CurrentContract, "map", "teal", "An example.")
    {
        Capabilities = [Capability.OutsideHttp],
        Sites = [new("ExamplePlans", "Example Planner", TimeSpan.FromSeconds(1), 30, 100, "read Example Planner", "read") { Hosts = [Host] }],
    };

    public PlanSourceFacts Facts { get; } = new();

    public void Start(IPluginHost host) => _host = host;

    public async Task<Answer<PlanFound>> LatestAsync(string pilot, CancellationToken ct)
    {
        var all = await RecentAsync(pilot, ct);
        return all.Is(out var plans) ? Answer.Of(new PlanFound(plans.FirstOrDefault())) : all.As<PlanFound>();
    }

    public async Task<Answer<ImmutableList<SourcePlan>>> RecentAsync(string pilot, CancellationToken ct)
    {
        var answer = await _host.Get<IOutsideClient>().GetAsync($"https://{Host}/of/{Uri.EscapeDataString(pilot)}", ct);
        if (!answer.Is(out var text)) return answer.As<ImmutableList<SourcePlan>>();
        if (text.StartsWith(ExampleAir.Sorry)) return Answer.CantTell<ImmutableList<SourcePlan>>(text[ExampleAir.Sorry.Length..]);
        var plans = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Plan).ToList();
        return plans.Contains(null) ? Answer.Unreadable<ImmutableList<SourcePlan>>() : Answer.Of(plans.OfType<SourcePlan>().OrderByDescending(p => p.MadeAt).ToImmutableList());
    }

    public Task<Answer<SourcePlan>> KeptAsync(string document, CancellationToken ct) =>
        Task.FromResult(Plan(document) is { } plan ? Answer.Of(plan) : Answer.Unreadable<SourcePlan>());

    /// <summary>One line: id, made, from, to, type, registration, off blocks, and what else it says of the plan, each as "name=value".</summary>
    public static string Line(string id, DateTimeOffset made, string from = "XEXA", string to = "XEXB", string type = "XTWN", string registration = "X-EXMP", DateTimeOffset? off = null, params string[] more) =>
        string.Join('|', [FormattableString.Invariant($"{id}|{made:O}|{from}|{to}|{type}|{registration}|{off:O}"), .. more]);

    private static SourcePlan? Plan(string line)
    {
        static string? Said(string text) => text == "" ? null : text;
        if (line.Split('|') is not [var id, var made, var from, var to, var type, var registration, var off, .. var more] || Time(made) is not { } at) return null;
        var rest = more.Select(m => m.Split('=', 2)).Where(m => m.Length == 2).ToDictionary(m => m[0], m => m[1]);
        string? Of(string name) => rest.GetValueOrDefault(name);
        return new(id, null, at, new(from, -35, -25) { Name = Of("fromName") }, new(to, -35, -20.965) { Name = Of("toName") }, line)
        {
            Callsign = Of("callsign"), Airline = Of("airline"), FlightNumber = Of("number"), Alternate = Of("alternate"), Route = Of("route"),
            DepartureRunway = Of("out"), ArrivalRunway = Of("in"), Briefing = Of("briefing"), InitialAltitudeFt = double.TryParse(Of("level"), CultureInfo.InvariantCulture, out var level) ? level : null,
            FilingLinks = Of("link") is { } link ? ImmutableDictionary<string, string>.Empty.Add("examplenet", link) : ImmutableDictionary<string, string>.Empty,
            AircraftType = Said(type), Registration = Said(registration), Times = PlanTimesRaw.None with { EstOut = Time(off) },
            Fixes = [new(Of("fix") ?? "XAAAB", -35, -24, 25000, 600, null), new("XAAAC", -35, -22, 25000, 1200, null)],
        };
    }

    private static DateTimeOffset? Time(string text) => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;
}
