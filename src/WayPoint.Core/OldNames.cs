using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WayPoint.Core;

/// <summary>
/// The names from before there were plugins that a flight file, a settings file or a page of an earlier wayPoint still holds. They
/// can't change; the code goes by the role of each. The only place of the core that has them; those the program itself answers with or takes at
/// its start are in ProgramNames of the plugins. The test of the products' words
/// (ProductWordTests) knows each one, with its reason.
/// </summary>
public static class OldNames
{
    // The settings file. Some of them are in the answers to the page too.
    public const string Planner = "simBrief", PlannerSkipped = "simBriefSkipped", Network = "vatsim", NetworkSkipped = "vatsimSkipped",
        PlanInBrowser = "simBriefInBrowser", HandleTracker = "handlePegasus", CreditCeiling = "fr24Ceiling", OffNetwork = "offVatsim";

    // The flight file. The asks are in the page's answers and addresses too.
    public const string StartWeather = "startActiveSky", StartClient = "startVpilot", StartTracker = "startPegasusApp",
        TrackerRefresh = "refreshPegasus", TrackerStart = "startPegasus", TrackerComplete = "completePegasus",
        TrackerPressed = "pegasusPressed", Client = "vPilot";

    // The answers to the page.
    public const string PlannerSaved = "simbrief", AircraftProfile = "simBriefProfile", Tracker = "pegasus",
        Loader = "any2Gsx", OtherInLoader = "any2GsxOther", NetworkRequired = "vatsimRequired";

    // A fact of the report, which a report that was kept holds by its id.
    public const string TrackerLook = "pegasusLook";

    // What a page asks to have opened in the PC's browser, and where the sources of the sectors' outlines are.
    public const string NetworkEvent = "vatsim-event", SectorSources = "https://github.com/vatsimnetwork/";

    /// <summary>The name a value is saved and answered with: the one it was given, or its own.</summary>
    public static string Of<T>(T value) where T : struct, Enum => Names<T>.Of.TryGetValue(value, out var name) ? name : Camel(value.ToString());

    /// <summary>The value with this name, in any case. Null when none has it.</summary>
    public static T? Read<T>(string? name) where T : struct, Enum =>
        Names<T>.Of.Where(n => n.Value.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(n => (T?)n.Key).FirstOrDefault();

    /// <summary>The name a property has in a file or an answer.</summary>
    public static string Of(PropertyInfo property) => property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? Camel(property.Name);

    private static string Camel(string name) => JsonNamingPolicy.CamelCase.ConvertName(name);

    private static class Names<T> where T : struct, Enum
    {
        public static readonly Dictionary<T, string> Of = Enum.GetValues<T>().Distinct().ToDictionary(v => v,
            v => typeof(T).GetField(v.ToString())!.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? Camel(v.ToString()));
    }
}
