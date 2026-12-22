using WayPoint.App;
using WayPoint.Core.Lock;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Plugins;
using WayPoint.Plugins.RealFlights;

namespace WayPoint.Tests;

/// <summary>The two sources of real flights as the program puts them together, over a stand-in for the network or for the answers.</summary>
internal static class RealSources
{
    public const string Credit = AdsbLolPlugin.Credit;

    public static RealAnswerRules Rules { get; } = new([BuiltIn.KeyedFlights, BuiltIn.FreeFlights]);

    private static PluginRegistry Plugins() => PluginRegistry.Start([() => new Fr24Plugin(), () => new AdsbLolPlugin()], _ => { });

    public static KeyedPluginSource Keyed(IRealAsk ask, Action<string>? log = null, PluginRegistry? plugins = null) => new(BuiltIn.KeyedFlights, plugins ?? Plugins(), ask, log);
    public static FreePluginSource Free(IRealAsk ask, Action<string>? log = null, PluginRegistry? plugins = null) => new(BuiltIn.FreeFlights, plugins ?? Plugins(), ask, log);

    public static KeyedPluginSource Keyed(HttpClient http, TimeProvider? clock = null, Action<string>? log = null) => Keyed(new RealHttp(http, "1", clock, log), log);
    public static FreePluginSource Free(HttpClient http, TimeProvider? clock = null, Action<string>? log = null) => Free(new RealHttp(http, "1", clock, log), log);

    /// <summary>The usage question, or without a key the route, at a site with another limit.</summary>
    public static Task<RealRead<string>> Asked(HttpMessageHandler server, Func<PluginSite, PluginSite> site, SecretKey? key, Action<string>? log = null)
    {
        var plugin = key is null ? BuiltIn.FreeFlights : BuiltIn.KeyedFlights;
        var asked = key is null ? new AdsbLolPlugin().AskRoute("WPT101", null, null) : new Fr24Plugin().AskUsage();
        Assert.True(asked.Is(out var question));
        return new RealHttp(new HttpClient(server), "1", log: log).AskAsync(plugin with { Sites = [site(plugin.Sites[0])] }, question, key, $"{plugin.Name} {(key is null ? "route" : "usage")}", default);
    }

    public static ISecretSlot Slot(string folder, IProtector protector, Action<string> log) =>
        new SecretSlots(folder, SavedSettings.SecretFiles, protector, log).For(BuiltIn.KeyedFlights)!;
}
