using System.Text.Json;
using System.Text.Json.Serialization;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Plugins;

/// <summary>What an aircraft profile must be before anything of it is used, and the manifest made of it.</summary>
public static class AircraftCheck
{
    public const int LargestFile = 64 * 1024, MostTypes = 15, MostEntries = 20, LongestFlapName = 12, LongestTitle = 80, LongestModel = 40, MostSources = 80;

    // Names as in the profile's description, each once, and all that must be there.
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Strict) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 8 };
    private static readonly JsonSerializerOptions Unknowing = new(Strict) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip };

    private const string NotWritten = "it is not written as a profile is";

    /// <param name="own">It is the pilot's own file, which may hold less than one built in.</param>
    /// <returns>The profile, or why it is refused in words that hold nothing of it.</returns>
    public static (AircraftProfile? Profile, string? Refused) Read(ReadOnlySpan<byte> file, bool own = false)
    {
        if (file.Length > LargestFile) return (null, "it is too large");
        if (file.StartsWith("\uFEFF"u8)) file = file[3..];
        AircraftProfile? profile;
        try { profile = JsonSerializer.Deserialize<AircraftProfile>(file, Strict); }
        catch (JsonException)
        {
            // Which of the two it was, said for the one who wrote it.
            try { JsonSerializer.Deserialize<AircraftProfile>(file, Unknowing); }
            catch (JsonException) { return (null, NotWritten); }
            return (null, "it has a field wayPoint doesn't know");
        }
        if (own && Reserved(file) is { } field) return (null, $"it has {field}, which only wayPoint's own profiles may have");
        return Refuse(profile) is { } why ? (null, why) : (profile, null);
    }

    /// <summary>A field that reaches past the pilot's one aircraft, or is for wayPoint's own notes: refused also where it says nothing.</summary>
    private static string? Reserved(ReadOnlySpan<byte> file)
    {
        using var read = JsonDocument.Parse(file.ToArray());
        var profile = read.RootElement;
        static bool Has(JsonElement at, string field) => at.ValueKind == JsonValueKind.Object && at.TryGetProperty(field, out _);
        return Has(profile, "match") && Has(profile.GetProperty("match"), "atcModelEquals") ? "atcModelEquals"
            : Has(profile, "notDriven") ? "notDriven"
            : Has(profile, "noteChanges") ? "noteChanges"
            : Has(profile, "readings") && profile.GetProperty("readings") is { ValueKind: JsonValueKind.Object } readings
                && readings.EnumerateObject().Any(r => Has(r.Value, "onEveryAircraft")) ? "onEveryAircraft"
            : null;
    }

    /// <summary>Null when it is in order.</summary>
    public static string? Refuse(AircraftProfile? p)
    {
        if (p is not { Match: { IcaoTypes: { } types, TitleContains: { } titles, AtcModelEquals: { } models }, FlapNames: { } flaps, Variables: { } variables,
                Readings: { } readings, NotDriven: { } still, Sources: { } sources }) return NotWritten;
        if (!ManifestCheck.MayHave(p.Id)) return "its id is not valid";
        if (!ManifestCheck.IsName(p.Name)) return "its name is not valid";
        if (p.Contract != PluginManifest.CurrentContract) return "it was made for another wayPoint";
        if (types.Count > MostTypes || titles.Count > MostEntries || models.Count > MostEntries || flaps.Count > MostEntries || variables.Count > ManifestCheck.MostVariables
            || still.Count > MostEntries || sources.Count > MostSources) return "it has too many entries";
        // As the core reads a type, and no other way.
        if (types.IsEmpty || types.Any(t => t is null || AircraftText.AircraftType(t).Value != t) || types.Distinct().Count() != types.Count) return "one of its types is not valid";
        if (titles.Any(t => !ManifestCheck.IsLine(t, LongestTitle))) return "one of its titles is not valid";
        // A text the core reads as a type stays that type: no profile can say it is another.
        if (models.Any(m => !ManifestCheck.IsLine(m.Key, LongestModel) || AircraftText.AircraftType(m.Key).Value is not null || !types.Contains(m.Value))) return "one of its model texts is not valid";
        if (flaps.Any(f => !ManifestCheck.IsLine(f, LongestFlapName))) return "one of its flap names is not valid";
        if (variables.Any(v => !ManifestCheck.IsVariable(v) || v.FixtureField is not null) || ManifestCheck.Twice(variables.Select(v => v.Key))) return "one of its variables is not valid";
        if (readings.Any(r => !IsReading(r.Key, r.Value, variables))) return "one of its readings is not valid";
        if (still.Any(n => !SimVariables.All.Any(v => v.Name == n))) return "it names a variable of the sim wayPoint doesn't read";
        return sources.Any(s => !ManifestCheck.IsLine(s.Key, LongestTitle) || !ManifestCheck.IsLine(s.Value, ManifestCheck.LongestHelp)) ? "one of its sources is not valid" : null;
    }

    private static bool IsReading(string name, AircraftReading? r, IReadOnlyList<PluginVariable> variables) => r is not null && AircraftReading.Known.Contains(name)
        && variables.FirstOrDefault(v => v.Key == r.From) is { } from && r.OnWhen != 0 && r.OnWhen >= from.Min && r.OnWhen <= from.Max
        && (!r.OnEveryAircraft || (name == AircraftReading.ParkingBrake && !r.ZeroCountsAfterOne));

    private static readonly IReadOnlyDictionary<string, string> Words = new Dictionary<string, string>
    {
        [AircraftReading.ParkingBrake] = "parking brake from the aircraft's own switch", [AircraftReading.Autopilot] = "autopilot from the aircraft's own switch",
    };

    /// <summary>How the pilot sees it and what it has read. Only for a profile that is in order.</summary>
    public static PluginManifest ManifestOf(AircraftProfile p)
    {
        List<string> reads = [.. p.FlapNames.IsEmpty ? [] : (string[])["flap names"], .. AircraftReading.Known.Where(p.Readings.ContainsKey).Select(r => Words[r])];
        List<PluginSetting> says = reads.Count == 0 ? [] : [new("reads", SettingKind.Info, "Reads") { Words = $"{string.Join("; ", reads)}." }];
        // The sim is told what to read when it connects, and not again.
        if (p is { Own: not null, Variables.IsEmpty: false })
            says.Add(new("counts", SettingKind.Info, "Once switched on")
                { Words = $"{(p.FlapNames.IsEmpty ? "it counts" : "the flap names count at once, the rest")} from the next start of the sim. No automatic step goes by it." });
        return new(p.Id, p.Name, PluginKind.Aircraft, "1.0.14", p.Contract, "plane", "slate", $"Types: {string.Join(", ", p.Match.IcaoTypes)}")
        {
            Variables = p.Variables, Profile = p,
            Settings = [.. says],
        };
    }
}
