using WayPoint.App;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Plugins.SimBrief;

namespace WayPoint.Tests.Plugins;

/// <summary>The built-in SimBrief plugin as the core reads it, over a stand-in of the outside.</summary>
internal static class SimBriefPlugged
{
    private static readonly Lock OneAtATime = new();
    private static readonly PluginPlans Alone = PluginPlans.Of(Registry(PluginOutside.Nothing));

    public static PluginRegistry Registry(PluginOutside outside) =>
        PluginRegistry.Start([() => new SimBriefPlugin()], _ => { }, Services.HostParts(new FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null), outside, PluginPages.Nothing));

    /// <summary>With nothing outside: for a flight that has only its kept plan to read.</summary>
    public static PluginRegistry Quiet => Registry(PluginOutside.Nothing);

    /// <summary>The same with the flight tracker beside it.</summary>
    public static PluginRegistry QuietWithTracker => PluginRegistry.Start([() => new SimBriefPlugin(), () => new WayPoint.Plugins.Pegasus.PegasusPlugin()], _ => { },
        Services.HostParts(new FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null), PluginOutside.Nothing, PluginPages.Nothing));

    public static PluginPlans Over(PluginOutside outside) => PluginPlans.Of(Registry(outside));

    /// <param name="http">As <see cref="PluginOutside.Through"/> takes it.</param>
    public static PluginPlans Over(HttpClient http, string version = "1", OutsideSites? sites = null) =>
        Over(PluginOutside.Through(http, sites ?? OutsideLimits.Sites, version));

    /// <summary>The declared sites, but nothing of this plugin is waited for longer than this.</summary>
    public static OutsideSites Within(TimeSpan wait)
    {
        var plugin = new SimBriefPlugin().Manifest;
        return new([plugin with { Sites = [.. plugin.Sites.Select(s => s with { LongestWait = wait })] }]);
    }

    /// <summary>What stands for the site on a fake run, with the plugin that asks it.</summary>
    public static FixturePlans Played(Func<string?> staticId, Func<(string Number, DateTimeOffset At)?>? booked = null, Func<string?>? bookedFlight = null)
    {
        var plans = new FixturePlans(WayPoint.Tests.Plans.Folder, staticId, booked: booked, bookedFlight: bookedFlight, airlineScript: "script-vamsys.json");
        plans.Plans = Over(PluginOutside.Nothing.With("simbrief", plans));
        return plans;
    }

    /// <summary>The types SimBrief plans for.</summary>
    public static AircraftTypes Types => Alone.Types;

    /// <summary>What the core has of this airframe list; null is no answer.</summary>
    public static Task<ProfilesRead> Listed(string? text) => Over(PluginOutside.Nothing.With("simbrief", new Says(text))).ReadAsync(default);

    private sealed class Says(string? text) : IOutsideClient
    {
        public Task<Answer<string>> GetAsync(string address, CancellationToken ct) => Task.FromResult(text is null ? Answer.CantTell<string>("no answer") : Answer.Of(text));
    }

    /// <summary>This document as the core has it; null when it is no plan.</summary>
    public static PlanSummary? Parsed(string raw) { lock (OneAtATime) return Alone.KeptAsync(raw).GetAwaiter().GetResult().Plan; }

    public static PlanSummary Plan(string raw) => Parsed(raw) ?? throw new InvalidOperationException("not a plan");
}
