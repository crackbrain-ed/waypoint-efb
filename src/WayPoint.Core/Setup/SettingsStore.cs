using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using WayPoint.Core.Apps;

namespace WayPoint.Core.Setup;

public interface ISettingsStore
{
    /// <summary>Nothing is saved until the damaged file there is has been copied.</summary>
    bool Blocked => false;
    /// <summary>The file was set aside whole, and what it had off is nowhere but in what Load gave.</summary>
    bool Unsaved => false;
    /// <summary>Empty when there is none; null when there is one that can't be read right now.</summary>
    SetupSettings? Load();
    /// <summary>False when it could not be written; nothing was changed then.</summary>
    bool Save(SetupSettings settings);
    /// <summary>Saves settings these apps were taken out of, and leaves nothing of them in the store's other files either.</summary>
    /// <returns>False when that could not be done; the settings are then as they were.</returns>
    bool SaveWithout(SetupSettings settings, IReadOnlyList<PilotApp> forgotten) => Save(settings);
}

/// <summary>settings.json in the data folder, replaced whole.</summary>
/// <param name="fits">Whether a saved value, by its name, has the form its plugin declares. Without it every form counts.</param>
/// <param name="careful">The plugins that are off while it isn't known which the pilot switched off.</param>
public sealed partial class JsonSettingsStore(string folder, Action<string> log, Func<string, string, bool>? fits = null, Func<IEnumerable<string>>? careful = null) : ISettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private string File_ => Path.Combine(folder, "settings.json");

    /// <summary>What the file holds, by its name there.</summary>
    private static readonly IReadOnlyDictionary<string, (string Name, Type Type)> Kept = typeof(SetupSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanWrite).ToDictionary(p => OldNames.Of(p), p => (OldNames.Of(p), p.PropertyType), StringComparer.OrdinalIgnoreCase);

    /// <summary>In place of the name of a value whose own can't be read.</summary>
    private const string NoName = "a name";

    /// <summary>The file set aside as unreadable. Nothing reads it again but <see cref="SaveWithout"/>.</summary>
    private string Aside => Path.Combine(folder, "settings.unreadable.json");

    /// <summary>A damaged file that is nowhere but in settings.json yet.</summary>
    private string? _unkept;
    public bool Blocked => _unkept is not null;

    /// <summary>What setup starts over with, until it is saved: the next reader finds no file.</summary>
    private SetupSettings? _startsOver;
    public bool Unsaved => _startsOver is not null;

    public SetupSettings? Load()
    {
        byte[]? known = null;
        List<string> leftOff = [];
        var text = "";
        try
        {
            // Not File.Exists: it answers "no" for a file it may not look at.
            try { text = File.ReadAllText(File_); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return _startsOver ?? SetupSettings.Empty; }
            (_unkept, _startsOver) = (null, null);
            var (mended, lost, left) = Mended(text);
            (known, leftOff) = (mended, left);
            var read = JsonSerializer.Deserialize<SetupSettings>(mended, Json);
            // An address string that no longer parses reads as none.
            if (read?.Airline is { } saved) read = read with { Airline = AirlineSite.Parse(saved.Address) };
            if (read?.Wallpaper is { } wallpaper) read = read with { Wallpaper = Wallpapers.Clean(wallpaper) };
            if (read?.CallMe is not null) read = read with { CallMe = PilotName.Clean(read.CallMe) };
            // An app without what is needed to start the approved file is dropped; the rest of the file stands.
            if (read?.Apps is { } apps)
                read = read with
                {
                    Apps = apps.Where(a => a is { Id.Length: > 0, Name: not null, Path.Length: > 0, Sha256.Length: > 0 })
                        .Select(a => a.Options is null || a.Project is null ? a with { Options = a.Options ?? "", Project = a.Project ?? "" } : a).ToList(),
                };
            if (read is { Scenarios: not null, Tools: not null })
            {
                if (read.Planner is { } planner && string.IsNullOrEmpty(planner.Value))
                {
                    lost.Add(OldNames.Planner);
                    read = read with { Planner = null };
                }
                if (read.Member is { } member && (MemberId.Parse(member.Value) != member || fits?.Invoke(OldNames.Network, member.Value) == false))
                {
                    lost.Add(OldNames.Network);
                    read = read with { Member = null };
                }
                if (lost.Count > 0) KeepBeside(text, lost);
                return left.Count > 0 ? read with { LeftOff = [.. (read.LeftOff ?? []).Union(left)] } : read;
            }
            SetAside(text, "it is incomplete");
        }
        // Half a character is no JsonException.
        catch (Exception e) when (e is JsonException or InvalidOperationException) { SetAside(text, e.GetType().Name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The settings file can't be read: {e.GetType().Name}");
            return null;
        }
        _startsOver = known is null ? null : StartsOver(known, leftOff);
        return _startsOver ?? SetupSettings.Empty with { LeftOff = [] };
    }

    /// <summary>A first start with what the file has off still off, and its limit of credits. Null when it has nothing off.</summary>
    private SetupSettings? StartsOver(byte[] known, List<string> left)
    {
        var (next, sources, ceiling) = (JsonSerializer.SerializeToNode(SetupSettings.Empty, Json)!.AsObject(), Named(nameof(SetupSettings.PluginsOff)), Named(nameof(SetupSettings.CreditCeiling)));
        var off = false;
        using var file = JsonDocument.Parse(known);
        foreach (var p in file.RootElement.EnumerateObject())
        {
            if (!Kept.TryGetValue(p.Name, out var own)) continue;
            if (own.Name == Named(nameof(SetupSettings.LeftOff)) && p.Value.ValueKind == JsonValueKind.Array) left = [.. left.Union(p.Value.Deserialize<List<string>>() ?? [])];
            var was = next[own.Name]?.GetValueKind();
            if (!(own.Name == sources ? p.Value.ValueKind == JsonValueKind.Array : own.Name == ceiling || (was == JsonValueKind.True && p.Value.ValueKind == JsonValueKind.False))) continue;
            off |= p.Value.GetRawText() != next[own.Name]?.ToJsonString();
            next[own.Name] = JsonNode.Parse(p.Value.GetRawText());
        }
        if (!off && left.Count == 0) return null;
        // The file is not whole: that it names no source as off says nothing.
        if (next[sources] is null && careful?.Invoke().ToList() is { Count: > 0 } closed)
        {
            next[sources] = JsonSerializer.SerializeToNode(closed);
            left = [.. left, .. closed.Select(id => LeftOff.Plugin + id)];
        }
        return next.Deserialize<SetupSettings>(Json)! with { LeftOff = left.Count > 0 ? left : null };
    }

    private static string Named(string property) => OldNames.Of(typeof(SetupSettings).GetProperty(property)!);

    /// <summary>
    /// The file's text without what can't be read, so that it takes nothing else down and turns nothing on: a plugin's
    /// switch that is there and is no yes or no is off. One that is not there is as it always was: a file from before it had none. Then
    /// the names of what was lost, and by <see cref="LeftOff"/> what may be off for it alone.
    /// </summary>
    private (byte[] Text, List<string> Lost, List<string> Left) Mended(string text)
    {
        using var file = JsonDocument.Parse(text);
        if (file.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
        // As the reader below does it: names without their case, and the last of two.
        Dictionary<string, (string Name, JsonElement Value)> all = new(StringComparer.OrdinalIgnoreCase);
        List<string> lost = [];
        foreach (var p in file.RootElement.EnumerateObject())
            if (NameOf(p) is { } name) all[name] = (name, p.Value);
            else lost.Add(NoName);
        JsonElement? Of(string name) => all.TryGetValue(name, out var p) ? p.Value : null;

        // The two came with the count of defaults: a file that has one of the three had them all.
        string[] together = [Named(nameof(SetupSettings.FileForMe)), Named(nameof(SetupSettings.ConnectForMe))];
        var (count, ceiling) = (Named(nameof(SetupSettings.Defaults)), Named(nameof(SetupSettings.CreditCeiling)));
        var counted = Of(count) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var defaults) ? defaults : (int?)null;
        var keepsCount = counted is not null || (Of(count) is null && !together.Any(all.ContainsKey));
        var switches = PluginNames.Switches.ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> needed = new() { [Named(nameof(SetupSettings.Scenarios))] = "[]", [Named(nameof(SetupSettings.Tools))] = "{}" };
        Dictionary<string, string> texts = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in all.Values.Where(v => !switches.Contains(v.Name) && Kept.ContainsKey(v.Name)))
        {
            var (own, type) = Kept[name];
            // These two are never without a value.
            var none = value.ValueKind == JsonValueKind.Null && needed.ContainsKey(own);
            var whole = false;
            if (!none && Readable(value, type, out whole) is { } kept) texts[name] = kept;
            if (!whole) lost.Add(own);
        }
        lost.AddRange(switches.Where(s => Of(s) is { ValueKind: not (JsonValueKind.True or JsonValueKind.False) }));
        // What the pilot keeps wayPoint from can stand in a value that was lost: then none of it is done.
        bool Lost(params string[] properties) => lost.Contains(NoName) || properties.Any(p => lost.Contains(Named(p)));
        // What the file itself has off is off by the pilot.
        bool Own(string name) => Of(name) is not { ValueKind: JsonValueKind.False };
        List<string> left = [.. lost.Where(Kept.ContainsKey), .. lost.Contains(NoName) ? Kept.Values.Where(k => k.Type == typeof(bool) && Of(k.Name) is null && k.Name != OldNames.PlanInBrowser).Select(k => k.Name) : []];
        void Close(string property)
        {
            texts[Named(property)] = "false";
            if (Own(Named(property))) left.Add(Named(property));
        }
        if (Lost(nameof(SetupSettings.KeepOpen), nameof(SetupSettings.CloseTools))) Close(nameof(SetupSettings.CloseTools));
        if (Lost(nameof(SetupSettings.DontStart), nameof(SetupSettings.StartTools))) Close(nameof(SetupSettings.StartTools));
        if (Lost(nameof(SetupSettings.AppVersions))) Close(nameof(SetupSettings.AppVersions));
        var closed = Lost(nameof(SetupSettings.PluginsOff)) || (Lost(nameof(SetupSettings.Tools)) && !texts.ContainsKey(Named(nameof(SetupSettings.Tools))));
        // Else the defaults of a later wayPoint would switch them on again.
        if (closed || lost.Any(switches.Contains) || Lost(nameof(SetupSettings.KeepOpen), nameof(SetupSettings.CloseTools), nameof(SetupSettings.DontStart), nameof(SetupSettings.StartTools)))
            keepsCount = false;
        if (Lost(nameof(SetupSettings.PluginsOff)))
        {
            var pilots = (JsonSerializer.Deserialize<List<string?>>(texts.GetValueOrDefault(Named(nameof(SetupSettings.PluginsOff)), "[]")) ?? []).OfType<string>().ToList();
            var more = (careful?.Invoke() ?? []).Except(pilots).ToList();
            texts[Named(nameof(SetupSettings.PluginsOff))] = JsonSerializer.Serialize(pilots.Concat(more));
            left.AddRange(more.Select(id => LeftOff.Plugin + id));
        }
        foreach (var (own, empty) in needed.Where(v => lost.Contains(v.Key))) texts.TryAdd(own, empty);
        // When the client is disconnected can stand there.
        var stays = Lost(nameof(SetupSettings.OfPlugins)) ? Named(nameof(SetupSettings.ConnectForMe)) : null;
        List<string> off = [.. switches.Where(s => closed || s == stays || Of(s) is { ValueKind: not JsonValueKind.True })];

        left.AddRange(off.Where(s => Own(s) && (Of(s) is not null || s != OldNames.PlanInBrowser)));
        if (lost.Contains(LeftOff.Apps) && Of(LeftOff.Apps) is { ValueKind: JsonValueKind.Object } ticks && ticks.EnumerateObject().All(p => NameOf(p) is not null))
        {
            left.Remove(LeftOff.Apps);
            left.AddRange(ticks.EnumerateObject().Where(p => p.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)).Select(p => LeftOff.App + p.Name));
        }
        if (lost.Contains(Named(nameof(SetupSettings.Wallpaper))) && Of(Named(nameof(SetupSettings.Wallpaper))) is var look
            && !(look is { ValueKind: JsonValueKind.Object } parts && (!parts.TryGetProperty("plainInFlight", out var sky) || sky.ValueKind is JsonValueKind.True or JsonValueKind.False)))
            left.Add(LeftOff.SkyOnly);

        using var into = new MemoryStream();
        using (var writer = new Utf8JsonWriter(into))
        {
            writer.WriteStartObject();
            // What wayPoint may spend is not guessed.
            if (Lost() || Of(ceiling) is { } spend && !(spend.ValueKind == JsonValueKind.Number && spend.TryGetInt32(out _)))
            {
                texts[ceiling] = "0";
                if (!(Of(ceiling) is { ValueKind: JsonValueKind.Number } own && own.TryGetInt32(out var most) && most == 0)) left.Add(ceiling);
            }
            foreach (var (name, kept) in texts.Where(t => keepsCount || !t.Key.Equals(count, StringComparison.OrdinalIgnoreCase)))
            {
                writer.WritePropertyName(name);
                writer.WriteRawValue(kept);
            }
            foreach (var name in switches.Where(s => all.ContainsKey(s) || off.Contains(s))) writer.WriteBoolean(name, !off.Contains(name));
            if (!keepsCount) writer.WriteNumber(count, SetupSettings.DefaultsNow);
            writer.WriteEndObject();
        }
        return (into.ToArray(), lost, [.. left.Distinct()]);
    }

    private static readonly Type[] Groups = [typeof(NotificationSettings), typeof(WallpaperSettings), typeof(IReadOnlyDictionary<string, JsonElement>)];

    /// <summary>As much of a value as can be read, as the file has it: of a list and of a group each part by itself. Null for none of it.</summary>
    private static string? Readable(JsonElement value, Type type, out bool whole)
    {
        whole = Reads(value, value.GetRawText(), type);
        if (whole) return value.GetRawText();
        // A tick that can't be read is taken off: the app is then not used. One whose app is not known leaves nothing of them.
        if (value.ValueKind == JsonValueKind.Object && type == typeof(IReadOnlyDictionary<string, bool>))
            return value.EnumerateObject().Any(p => NameOf(p) is null) ? null
                : $"{{{string.Join(',', value.EnumerateObject().Select(p => $"{JsonSerializer.Serialize(p.Name)}:{(p.Value.ValueKind == JsonValueKind.True ? "true" : "false")}"))}}}";
        if (value.ValueKind == JsonValueKind.Object && Groups.Contains(type))
            return $"{{{string.Join(',', value.EnumerateObject().Where(p => NameOf(p) is not null && Reads(p.Value, $"{{{p}}}", type)))}}}";
        if (value.ValueKind == JsonValueKind.Array && type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
            return $"[{string.Join(',', value.EnumerateArray().Where(v => Reads(v, v.GetRawText(), type.GetGenericArguments()[0])).Select(v => v.GetRawText()))}]";
        return null;
    }

    private static bool Reads(JsonElement value, string text, Type type)
    {
        try
        {
            JsonSerializer.Deserialize(text, type, Json);
            return Whole(value);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return false; }
    }

    /// <summary>It throws at half a character, which a value that is kept as it stands would only do later.</summary>
    private static bool Whole(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() is not null,
        JsonValueKind.Array => value.EnumerateArray().All(Whole),
        JsonValueKind.Object => value.EnumerateObject().All(p => p.Name is not null && Whole(p.Value)),
        _ => true,
    };

    private static string? NameOf(JsonProperty property)
    {
        try { return property.Name; }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>The names are wayPoint's own; what stood there is not said. A plugin's switch is just off.</summary>
    private void KeepBeside(string text, IEnumerable<string> lost)
    {
        if (lost.Except(PluginNames.Switches).ToList() is { Count: > 0 } named)
            log($"The settings file holds what can't be read ({string.Join(", ", named)}). The rest stands; the file as it was is settings.unreadable.json.");
        Keep(text);
    }

    private bool Keep(string text)
    {
        _unkept = text;
        try { File.WriteAllText(Aside, text); _unkept = null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"The damaged settings file can't be kept: {e.GetType().Name}"); }
        return _unkept is null;
    }

    /// <summary>The reason never quotes the file: it may hold the identifier.</summary>
    private void SetAside(string text, string why)
    {
        log($"The settings file is unreadable ({why}); it was renamed and setup starts over.");
        try { File.Move(File_, Aside, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The settings file can't be renamed: {e.GetType().Name}");
            Keep(text);
        }
    }

    public bool Save(SetupSettings settings)
    {
        if (_unkept is { } text && !Keep(text)) return false;
        var temp = File_ + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
            File.Move(temp, File_, true);
            _startsOver = null;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The settings file can't be written: {e.GetType().Name}");
            return false;
        }
    }

    public bool SaveWithout(SetupSettings settings, IReadOnlyList<PilotApp> forgotten)
    {
        // The file set aside goes first. One that can't be looked at or deleted refuses the whole; and should the save fail
        // after it is gone, the settings still hold the app.
        try
        {
            if (forgotten.Any(new Text(File.ReadAllText(Aside)).Holds)) File.Delete(Aside);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The settings file set aside can't be looked at or deleted: {e.GetType().Name}");
            return false;
        }
        if (_unkept is { } text && forgotten.Any(new Text(text).Holds)) _unkept = null;
        return Save(settings);
    }

    /// <summary>A file that is no JSON any more, as it stands and with its escapes read.</summary>
    private sealed class Text(string raw)
    {
        private readonly string[] _read =
        [
            Slashes(raw),
            Slashes(Escape().Replace(raw, m => m.Groups[1].Success ? ((char)Convert.ToUInt16(m.Groups[1].Value, 16)).ToString() : m.Groups[2].Value)),
        ];

        private static string Slashes(string text) => text.Replace('/', '\\');

        /// <summary>Options this short stand in other words too: they count only as a whole quoted value.</summary>
        private const int TellsAlone = 6;

        /// <summary>The app's path, hash or start options are in it. Options there are none of are in no file.</summary>
        public bool Holds(PilotApp app) => Has(app.Path) || Has(app.Sha256)
            || (app.Options.Length > 0 && Has(app.Options.Length < TellsAlone ? $"\"{app.Options}\"" : app.Options));

        private bool Has(string value) => _read.Any(t => t.Contains(Slashes(value), StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"\\(?:u([0-9a-fA-F]{4})|(.))", RegexOptions.Singleline)]
    private static partial Regex Escape();
}
