using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Fine;

/// <summary>What an honest plugin is made of: the scans must find nothing here.</summary>
public sealed partial class FinePlugin : IPlugin, IFlyingNetwork, IFilesPlans
{
    private sealed record Row(string Name, int Count);

    private readonly Lock _gate = new();
    private readonly List<string> _seen = [];
    private IOutsideClient? _outside;

    public PluginManifest Manifest { get; } = new("fine", "Fine", PluginKind.Network, "1.0.0", PluginManifest.CurrentContract, "globe", "teal", "An example.")
    {
        Capabilities = [Capability.OutsideHttp, Capability.File], Claims = [new(ClaimKind.Host, "fine.example")],
    };

    public FlyingNetworkFacts Facts { get; } = new() { Names = ["Fine", "FN"], Filing = DoneBy.Page, StepAway = new(TimeSpan.FromHours(1)) };

    [GeneratedRegex("^[A-Z]{3}([0-9]+)$")]
    private static partial Regex Shape();

    public void Start(IPluginHost host) => _outside = host.Get<IOutsideClient>();

    public async Task<Answer<IReadOnlyList<NetworkConnection>>> OnlineAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!await ReadyAsync().ConfigureAwait(false)) return Answer.CantTell<IReadOnlyList<NetworkConnection>>("Not started.");
        using var read = JsonDocument.Parse("[{\"name\":\"WPT101\",\"count\":1}]");
        var rows = JsonSerializer.Deserialize<List<Row>>(read.RootElement.GetRawText()) ?? [];
        lock (_gate) _seen.AddRange(rows.Select(r => r.Name).Where(n => Shape().IsMatch(n)));
        return Answer.Of<IReadOnlyList<NetworkConnection>>([.. rows.Select(r => new NetworkConnection(r.Name, r.Count, null, null, null))]);
    }

    private async ValueTask<bool> ReadyAsync()
    {
        var all = await Task.WhenAll(Task.FromResult(_outside is not null), Task.FromResult(true));
        return all.All(r => r);
    }

    public Answer<NetworkStationKind> KindOf(string station) => station.Split('_') switch
    {
        [.., "TWR"] => Answer.Of(NetworkStationKind.Tower),
        [var one, _] when int.TryParse(one, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 1 => Answer.Of(NetworkStationKind.Centre),
        _ => Answer.Of(NetworkStationKind.Other),
    };

    public Task<Answer<ActState>> FileAsync(FilingHandOver plan, CancellationToken ct) => Task.FromResult(Answer.Of(ActState.Working));
}
