using System.Reflection;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Setup;

/// <param name="Name">As Settings or Flows calls it, with its plugin where the name alone doesn't say whose it is.</param>
/// <param name="Section">The section of Settings it stands in, or "flows".</param>
/// <param name="Row">In Flows: which switch. Of a plugin's setting it is what it is used for.</param>
public sealed record LeftOffView(string Name, string Section,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Plugin = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Row = null);

/// <summary>What a damaged settings file has left off, by keys: the names in the file, and an id after a slash. Never a value of the file.</summary>
public static class LeftOff
{
    internal const string Plugin = "pluginsOff/", App = "tools/", Apps = "tools", SkyOnly = "wallpaper/plainInFlight", Profiles = "ownProfiles";

    /// <summary>wayPoint's own, by the words of the page.</summary>
    private static readonly IReadOnlyDictionary<string, LeftOffView> Own = new Dictionary<string, LeftOffView>
    {
        ["startTools"] = new("Start your apps", "flows", Row: "start"), ["closeTools"] = new("Close my apps when MSFS closes", "flows", Row: "close"),
        ["closeAdministrators"] = new("Also close apps that run as administrator", "flows", Row: "closeAdministrators"), ["phoneAccess"] = new("Open wayPoint on my phone or tablet", "phone"),
        ["appVersions"] = new("Tell me about newer versions of my apps", "waypoint"), ["startWithWindows"] = new("Start with Windows", "window"),
        ["keepOnTop"] = new("Keep wayPoint on top", "window"), [SkyOnly] = new("Only the sky in flight", "look"), [Profiles] = new("Your own profiles", "plugins"),
    };

    private static readonly IReadOnlyDictionary<string, PropertyInfo> Places = typeof(SetupSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .ToDictionary(p => OldNames.Of(p), StringComparer.OrdinalIgnoreCase);

    private static object? Value(SetupSettings s, string key) => key switch
    {
        SkyOnly => s.Wallpaper?.PlainInFlight == true,
        Profiles => string.Join('/', (s.OwnProfiles ?? []).Select(p => p.File)),
        _ when key.StartsWith(Plugin, StringComparison.Ordinal) => s.PluginsOff?.Contains(key[Plugin.Length..]) != true,
        _ when key.StartsWith(App, StringComparison.Ordinal) => s.Tools.GetValueOrDefault(key[App.Length..]),
        _ => (Own.ContainsKey(key) || PluginNames.FromBefore.Contains(key)) && Places[key].GetValue(s) is var value && value is bool or int ? value : null,
    };

    private static bool Off(SetupSettings s, string key) => Value(s, key) is false or 0 or string;

    private static SetupSettings With(SetupSettings s, IEnumerable<string> keys) => keys.ToList() is { Count: > 0 } left ? s with { LeftOff = left } : s with { LeftOff = null };

    /// <summary>A limit of 0 is not off by its own name: this is what it switches off, as Flows calls it.</summary>
    private const string RealFlight = "The real flight on your route";

    /// <summary>As read: what is on all the same is not left off.</summary>
    public static SetupSettings Read(SetupSettings s, ProgramList programs) => s.LeftOff is not { Count: > 0 } keys ? s
        : With(s, keys.SelectMany(k => k == Apps ? programs.All.Select(p => App + p) : [k]).Distinct().Where(k => Off(s, k)));

    /// <summary>What the pilot has switched since is answered.</summary>
    public static SetupSettings Changed(SetupSettings before, SetupSettings next) =>
        next.LeftOff is not { } keys ? next : With(next, keys.Where(k => Equals(Value(before, k), Value(next, k))));

    /// <param name="found">The programs on this PC: the switch of another stands nowhere.</param>
    public static IReadOnlyList<LeftOffView>? Of(SetupSettings s, ProgramList programs, IReadOnlyDictionary<string, bool> found)
    {
        // Nothing could be read of the file: that it was damaged is all there is to say.
        if (s.LeftOff is not { Count: > 0 } keys) return s.LeftOff is null ? null : [];
        var named = keys.Where(k => Off(s, k)).Select(k => Named(k)).OfType<LeftOffView>().ToList();
        return named.Count > 0 ? named : null;

        LeftOffView? Named(string key)
        {
            if (Own.TryGetValue(key, out var own)) return own;
            if (key.StartsWith(Plugin, StringComparison.Ordinal)) return programs.Declared(key[Plugin.Length..]) is { } p ? new(p.Name, "plugins", p.Id) : null;
            if (key.StartsWith(App, StringComparison.Ordinal))
                return key[App.Length..] is var app && found.GetValueOrDefault(app) && programs.Find(app) is { } program
                    ? app == ProgramList.Sim ? new(program.Name, "flows", Row: app) : new(programs.Declared(app)?.Name ?? program.Name, "plugins", app) : null;
            foreach (var plugin in programs.Plugins.Select(p => p.Manifest).OfType<PluginManifest>())
                if (plugin.Settings.FirstOrDefault(x => x.Saved == key && PluginNames.May(plugin, key)) is { } setting)
                    // Under a switch the pilot has off it can't be switched.
                    return setting.Under is { } under && plugin.Settings.FirstOrDefault(x => x.Key == under)?.Saved is { } above && Off(s, above) && !keys.Contains(above) ? null
                        : new(Whose(setting.Kind == SettingKind.Number ? RealFlight : setting.Label, plugin.Name), setting.Link == "flows" ? "flows" : "accounts", plugin.Id, setting is { Link: "flows", Use: { } use } ? OldNames.Of(use) : null);
            return null;
        }
        static string Whose(string name, string plugin) => name.Contains(plugin, StringComparison.Ordinal) ? name : $"{name} ({plugin})";
    }
}
