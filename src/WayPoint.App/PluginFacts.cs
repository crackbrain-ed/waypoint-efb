using System.Collections.Immutable;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>
/// The setup and the sign-ins as the plugins' settings show them. What is wayPoint's own in the settings file is not to be had here,
/// whatever a plugin declares (<see cref="PluginNames"/>).
/// </summary>
/// <param name="routes">What wayPoint does behind the plugins' own paths.</param>
internal sealed class PluginFacts(SetupService setup, Func<IReadOnlyDictionary<string, string>?> sessions, PluginRegistry plugins, IReadOnlyList<CoreRoute> routes) : IPluginFacts
{
    public SavedSetting? Saved(PluginManifest plugin, PluginSetting setting)
    {
        if (setting.Saved is not { } name || !PluginNames.May(plugin, name)) return null;
        var save = RouteOf(plugin, setting.SavedBy, routes) ?? new(PluginCatalogue.SettingsRoute, "value") { With = ImmutableDictionary<string, string>.Empty.Add("key", setting.Key) };
        if (setting.Kind != SettingKind.Secret) return new(setup.Settings.Of(plugin).Shown(setting), save);
        // The key itself never comes this way: only that there is one.
        if (!setting.ShowsEnding) return new(setup.HasKey(plugin) ? true : null, save) { Remove = RouteOf(plugin, setting.RemovedBy, routes) ?? (setup.HasKey(plugin) ? save with { Field = null } : null) };
        // Of the one that shows it, its last four too.
        var account = setup.RealWorld?.Invoke();
        return new(account is { HasKey: true } ? true : null, save) { Remove = RouteOf(plugin, setting.RemovedBy, routes), Ending = account is { HasKey: true } ? account.Last4 : null };
    }

    /// <summary>The plugin's own path of this key with what its body takes; null when wayPoint has nothing behind it.</summary>
    internal static SettingRoute? RouteOf(PluginManifest plugin, string? key, IReadOnlyList<CoreRoute> routes) =>
        key is not null && plugin.Routes.Find(r => r.Key == key) is { } route && routes.FirstOrDefault(r => r.Plugin == plugin.Id && r.Key == key && r.Method == route.Method) is { } core
            ? new(route.Path, core.Field) { With = core.With } : null;

    public ProgramFacts? Program(string id) => setup.Programs.Has(id)
        ? new(setup.Found.GetValueOrDefault(id), setup.Settings.Tools.GetValueOrDefault(id)) { Version = setup.VersionOf(id) } : null;

    public string? Version => setup.Version;

    public string? Session(string site) => sessions()?.GetValueOrDefault(site);

    /// <summary>A planner is signed in to in the window its plan is made in: it has no press of its own.</summary>
    public SettingRoute? SignIn(string site) => plugins.SignedInByPress(site) is not null ? new("/api/sessions/{site}/sign-in") : null;
}
