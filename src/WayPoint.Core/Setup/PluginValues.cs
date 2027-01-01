using System.Reflection;
using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Setup;

/// <summary>A value of the settings file that is a plugin's, under the name it has always had there.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OfPluginAttribute : Attribute;

/// <summary>
/// The values the settings file keeps for plugins, by the names they are declared with. A name from before there were plugins has a
/// place of its own in the file; any other begins with its plugin's id, so none is wayPoint's own or another plugin's.
/// </summary>
public static class PluginNames
{
    private static readonly IReadOnlyDictionary<string, PropertyInfo> Places = typeof(SetupSettings).GetProperties()
        .Where(p => p.GetCustomAttribute<OfPluginAttribute>() is not null).ToDictionary(OldNames.Of, StringComparer.Ordinal);

    /// <summary>wayPoint's own names, whatever a plugin is called.</summary>
    private static readonly HashSet<string> Own = typeof(SetupSettings).GetProperties().Select(OldNames.Of).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names from before there were plugins.</summary>
    public static IReadOnlyCollection<string> FromBefore => [.. Places.Keys];

    /// <summary>The switches among them.</summary>
    internal static IEnumerable<string> Switches => Places.Where(p => p.Value.PropertyType == typeof(bool)).Select(p => p.Key);

    /// <summary>Whether this plugin may save under this name.</summary>
    // To be settled before plugins load from folders: any plugin may take an old name, and only the order they load in keeps two of them apart.
    public static bool May(PluginManifest plugin, string name) =>
        Places.ContainsKey(name) || (name.StartsWith(plugin.Id, StringComparison.OrdinalIgnoreCase) && !Own.Contains(name));

    /// <summary>A bool, a whole number or a text; null when none is saved, or it is of no such kind.</summary>
    internal static object? Of(SetupSettings s, string name)
    {
        if (Places.TryGetValue(name, out var place))
            return place.GetValue(s) switch { PlannerId id => id.Value, MemberId id => id.Value, AirlineSite site => site.Address, var value => value };
        if (s.OfPlugins is not { } all || !all.TryGetValue(name, out var kept)) return null;
        return kept.ValueKind switch
        {
            JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => kept.GetString(),
            JsonValueKind.Number when kept.TryGetInt32(out var number) => number, _ => null,
        };
    }

    /// <summary>The settings with this value; an account is then no longer skipped. Null when its place takes no such value.</summary>
    internal static SetupSettings? With(SetupSettings s, string name, object? value)
    {
        if (!Places.TryGetValue(name, out var place))
        {
            var all = (s.OfPlugins ?? new Dictionary<string, JsonElement>()).Where(v => v.Key != name).ToDictionary(v => v.Key, v => v.Value);
            if (value is not null) all[name] = JsonSerializer.SerializeToElement(value);
            return s with { OfPlugins = all.Count > 0 ? all : null };
        }
        var type = place.PropertyType;
        var kept = value is not string text ? value : type == typeof(PlannerId) ? PlannerId.Parse(text) : type == typeof(MemberId) ? MemberId.Parse(text)
            : type == typeof(AirlineSite) ? AirlineSite.Parse(text) : null;
        if (kept is null ? value is not null || type.IsValueType : !type.IsInstanceOfType(kept)) return null;
        var next = s with { };
        Write(next, place, kept);
        if (Skipped(place) is { } skipped) Write(next, skipped, false);
        return next;
    }

    /// <summary>Nothing is saved for this account any more, and the pilot is not asked for it again.</summary>
    internal static SetupSettings Skip(SetupSettings s, string name)
    {
        if (With(s, name, null) is not { } next) return s;
        if (Places.TryGetValue(name, out var place) && Skipped(place) is { } skipped) Write(next, skipped, true);
        return next;
    }

    private static void Write(SetupSettings settings, PropertyInfo place, object? value) => place.SetMethod!.Invoke(settings, [value]);

    private static PropertyInfo? Skipped(PropertyInfo place) => typeof(SetupSettings).GetProperty(place.Name + "Skipped");
}

/// <summary>What is saved of one plugin, by what it declares. Of a plugin that is not here nothing is known, and nothing of it is on.</summary>
/// <param name="used">False while a switch of the pilot's keeps the whole plugin out: what is saved is as ever, and nothing of it is on.</param>
public sealed class PluginValues(SetupSettings settings, PluginManifest? plugin, bool used = true)
{
    /// <summary>The value of one of its settings; null when none is saved, or it may not have one of this name.</summary>
    public object? Of(PluginSetting setting) =>
        plugin is not null && setting.Saved is { } name && PluginNames.May(plugin, name) ? PluginNames.Of(settings, name) : null;

    /// <summary>
    /// The switch that lets wayPoint do this. Off as long as the one it stands under is off, when nothing or no switch's value is
    /// saved, and when the plugin has no such switch.
    /// </summary>
    public bool On(SettingUse use) => used && plugin?.Settings.FirstOrDefault(s => s.Use == use) is { } setting && Of(setting) is true && MayBeOn(setting);

    /// <summary>When the client is disconnected after a flight. Zero: at the stand, also while nothing is saved. Null: never by itself.</summary>
    public TimeSpan? DisconnectAfter => plugin?.Settings.FirstOrDefault(s => s.Use == SettingUse.DisconnectAfter) is not { } setting || Of(setting) is not string value ? TimeSpan.Zero
        : value == "never" ? null : value.StartsWith("after", StringComparison.Ordinal) && int.TryParse(value.AsSpan(5), out var minutes) ? TimeSpan.FromMinutes(minutes) : TimeSpan.Zero;

    /// <summary>The value as the page shows it: a switch is off until it is saved, and off while the one it stands under is.</summary>
    public object? Shown(PluginSetting setting) => Of(setting) is var value && setting.Kind is SettingKind.Switch or SettingKind.Info ? value is true && MayBeOn(setting) : value ?? setting.Default;

    /// <summary>The switch it stands under is on; true for one that stands under none.</summary>
    internal bool MayBeOn(PluginSetting setting) =>
        setting.Under is not { } under || (plugin?.Settings.FirstOrDefault(s => s.Key == under) is { } above && Of(above) is true);

    private PluginSetting? Asked => plugin?.Settings.FirstOrDefault(s => s.Kind == SettingKind.Account);

    /// <summary>Who the pilot is there; null when none is saved, or it asks for none.</summary>
    public string? Account => Asked is { } asked ? Of(asked) as string : null;

    /// <summary>The pilot's id at a planner. One that asks for none is read without.</summary>
    public PlannerId? Pilot => plugin is null ? null : Asked is null ? PlannerId.None : PlannerId.Parse(Account ?? "");

    /// <summary>The pilot's id on a network.</summary>
    public MemberId? Member => MemberId.Parse(Account);

    /// <summary>Where the pilot's airline is: the address the pilot saved, or the first host it declares for its links when it asks for no address.</summary>
    public AirlineSite? Site => Asked is null ? plugin is { LinkHosts: [var host, ..] } ? AirlineSite.Parse(host) : null : AirlineSite.Parse(Account);

    /// <summary>
    /// wayPoint may read an airline by itself: the switch that lets it book there is on. An airline that has no pages and no such switch
    /// is asked by calls, as it was made to be.
    /// </summary>
    public bool MayRead => used && plugin?.Settings.Any(s => s.Use == SettingUse.Book) == true ? On(SettingUse.Book) : used && plugin is { Airline: null };

    /// <summary>It asks who the pilot is, and that is not saved.</summary>
    public bool Lacks => Asked is not null && Account is null;

    /// <summary>The settings with this value of one of its settings; null when the plugin may not have it saved.</summary>
    public SetupSettings? With(PluginSetting setting, object? value)
    {
        if (plugin is null || setting.Saved is not { } name || !PluginNames.May(plugin, name)
            || !(setting.Kind == SettingKind.Info ? value is bool : SettingCheck.Fits(plugin, setting, value))) return null;
        return PluginNames.With(settings, name, value is true ? MayBeOn(setting) : value is string text ? text.Trim() : value);
    }

    /// <summary>The settings without its account.</summary>
    public SetupSettings Skip() =>
        Asked is { Saved: { } name } && PluginNames.May(plugin!, name) ? PluginNames.Skip(settings, name) : settings;
}

public static class PluginValuesOf
{
    public static PluginValues Of(this SetupSettings settings, PluginManifest? plugin) => new(settings, plugin);
}
