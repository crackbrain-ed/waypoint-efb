using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Plugins.Vatsim;

namespace WayPoint.Tests.Plugins;

/// <summary>The built-in VATSIM plugin as the core reads it, over a stand-in of the outside.</summary>
internal static class VatsimPlugged
{
    public const string Status = """{"data":{"v3":["https://data.vatsim.net/v3/vatsim-data.json"]}}""";
    private static readonly MemberId Id = new(NetFacts.Cid);

    public static PluginNetwork Over(PluginOutside outside, TimeProvider? clock = null) => PluginNetwork.Of(
        Registries.Start([() => new VatsimPlugin()], _ => { }, Services.HostParts(new FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null), outside, PluginPages.Nothing)),
        clock ?? TimeProvider.System)("vatsim")!;

    /// <param name="http">As <see cref="PluginOutside.Through"/> takes it.</param>
    public static PluginNetwork Over(HttpClient http, TimeProvider? clock = null, OutsideSites? sites = null) =>
        Over(PluginOutside.Through(http, sites ?? OutsideLimits.Sites, "1.2"), clock);

    /// <summary>The declared sites, but nothing of this plugin is waited for longer than this.</summary>
    public static OutsideSites Within(TimeSpan wait)
    {
        var plugin = new VatsimPlugin().Manifest;
        return new([plugin with { Sites = [.. plugin.Sites.Select(s => s with { LongestWait = wait })] }]);
    }

    public static PluginNetwork Over(Func<Uri, string> says) => Over(PluginOutside.Nothing.With("vatsim", new Says(says)));

    private sealed class Says(Func<Uri, string> says) : IOutsideClient
    {
        public Task<Answer<string>> GetAsync(string address, CancellationToken ct) => Task.FromResult(Answer.Of(says(new(address))));
    }

    private static T Read<T>(string text, Func<PluginNetwork, Task<NetworkRead<T>>> ask) where T : class =>
        Assert.IsType<NetworkRead<T>.Got>(ask(Over(a => a.Host == "status.vatsim.net" ? Status : text)).GetAwaiter().GetResult()).Value;

    /// <summary>These documents as the core has them, for the invented pilot.</summary>
    public static NetworkFeed Feed(string text) => Read(text, n => n.ReadFeedAsync(Id, default));
    public static FilingList Filings(string text) => Read(text, n => n.ReadFilingsAsync(Id, default));
    public static AtisList Atis(string text) => new(VatsimDocument.Atis(text)!);

    /// <summary>These stations online, each with its place.</summary>
    public static NetworkFeed Online(DateTimeOffset at, NetworkPilot? pilot, params IEnumerable<string> stations)
    {
        var on = stations.Select(c => VatsimDocument.Station(c, "134.350", 6)).ToList();
        return new(at, pilot is null ? [] : [pilot], on, []) { Areas = Sectors.Shipped().Areas, Atc = [.. on.Select(s => Station.Of(s, Sectors.Shipped().Place(s), true)).OfType<Station>()] };
    }
}
