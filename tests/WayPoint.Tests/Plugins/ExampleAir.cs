using System.Collections.Immutable;
using System.Globalization;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// An invented airline that is like vAMSYS in nothing but its role: it answers calls with lines, a key stands in place of a page the
/// pilot signs in to, an account has one airline, and it books nothing, moves nobody and has no tracker.
/// </summary>
internal sealed class ExampleAir : IPlugin, IAirline
{
    public const string Host = "ops.example-air.example", Links = "www.example-air.example";
    /// <summary>How each of the three invented services begins an answer that says why there is none. The plugin hands its words on.</summary>
    public const string Sorry = "sorry|";
    private IPluginHost _host = null!;

    public PluginManifest Manifest { get; } = new("exampleair", "Example Air", PluginKind.Network, "1.0.0", PluginManifest.CurrentContract, "ticket", "teal", "An example.")
    {
        Capabilities = [Capability.OutsideHttp, Capability.Secret],
        Sites = [new("ExampleOps", "Example Air", TimeSpan.FromSeconds(1), 30, 100, "read Example Air", "read") { Hosts = [Host] }],
        LinkHosts = [Links],
        Settings = [new("key", SettingKind.Secret, "Example Air key") { Saved = "exampleAirKey", Shapes = [new(ShapeKind.Token, 16, 64)] }],
    };

    /// <summary>The pilot makes the plan.</summary>
    public AirlineFacts Facts { get; } = new();

    public void Start(IPluginHost host) => _host = host;

    public Task<Answer<string>> PlaceAsync(CancellationToken ct) => Ask("place", lines => lines.Single()[0], ct);

    public Task<Answer<ImmutableList<AirlineFlight>>> FlightsAsync(string from, CancellationToken ct) => Ask($"flights/{from}", lines => lines
        .Select(l => new AirlineFlight(l[0], l[1], l[2], [.. l[3].Split('+')], Time(l[4]))).ToImmutableList(), ct);

    public Task<Answer<ImmutableList<AirlineAircraft>>> AircraftAsync(AirlineFlight flight, CancellationToken ct) => Ask($"aircraft/{flight.Callsign}", lines => lines
        .Select(l => new AirlineAircraft(l[0], l[1], l[2] == "taken")).ToImmutableList(), ct);

    public Task<Answer<ImmutableList<ServiceEvent>>> EventsAsync(CancellationToken ct) => Ask("events", lines => lines
        .Select(l => new ServiceEvent(l[1], Time(l[2]), Time(l[3]), [.. l[4].Split('+')]) { Id = int.Parse(l[0], CultureInfo.InvariantCulture), Network = l[5], Link = l[6] })
        .ToImmutableList(), ct);

    private async Task<Answer<T>> Ask<T>(string what, Func<List<string[]>, T> read, CancellationToken ct) where T : notnull
    {
        var answer = await _host.Get<IOutsideClient>().GetWithKeyAsync($"https://{Host}/{what}", ct);
        if (!answer.Is(out var text)) return answer.As<T>();
        if (text.StartsWith(Sorry)) return Answer.CantTell<T>(text[Sorry.Length..]);
        try { return Answer.Of(read(text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split('|')).ToList())); }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or InvalidOperationException) { return Answer.Unreadable<T>(); }
    }

    private static DateTimeOffset? Time(string text) =>
        text == "" ? null : DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
