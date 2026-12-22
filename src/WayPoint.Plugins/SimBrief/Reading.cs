using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.SimBrief;

/// <summary>
/// GETs of the pilot's plans and of the public airframe list. SimBrief asks that its plans are fetched only in response to a user
/// action and never polled for a new one (https://forum.navigraph.com/raw/5297): the core reads on a press only. The pilot's name
/// is in no reason given.
/// </summary>
public sealed partial class SimBriefPlugin : IPlanSource
{
    /// <summary>The list is long.</summary>
    private static readonly TimeSpan ListWait = TimeSpan.FromSeconds(30);

    private IPluginHost _host = null!;

    public void Start(IPluginHost host) => _host = host;

    /// <summary>It keeps wayPoint's static_id. The codes are SimBrief's own, of its public list; no add-on, maker or type is named in the program.</summary>
    public PlanSourceFacts Facts { get; } = new()
    {
        Making = DoneBy.Page, Tags = true,
        Types = [.. BuiltInFile.Text(typeof(SimBriefPlugin), "SimBrief/types.txt").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)],
    };

    public Task<Answer<PlanFound>> LatestAsync(string pilot, CancellationToken ct) => LookAsync(pilot, null, ct);

    /// <summary>
    /// SimBrief's answer for an id it does not know is not recorded: a 400 that is not about the user is taken as not found, and so
    /// is a plan that does not carry the id.
    /// </summary>
    public Task<Answer<PlanFound>> TaggedAsync(string pilot, string tag, CancellationToken ct) => LookAsync(pilot, tag, ct);

    private async Task<Answer<PlanFound>> LookAsync(string pilot, string? tag, CancellationToken ct)
    {
        var client = _host.Get<IOutsideClient>();
        var answer = await client.ReplyAsync(FetchAddress.Of(pilot, client.CalledAs, tag), ct);
        if (!answer.Is(out var reply)) return answer.As<PlanFound>();
        if (reply.Refused)
            return reply.Text.Contains("Unknown UserID", StringComparison.Ordinal) ? Answer.Of(new PlanFound(null, PilotKnown: false))
                : tag is null ? Answer.Unreadable<PlanFound>() : Answer.Of(new PlanFound(null));
        if (SimBriefDocument.Parse(reply.Text) is not { } plan) return Answer.Unreadable<PlanFound>();
        return Answer.Of(new PlanFound(tag is null || plan.Tag == tag ? plan : null));
    }

    public Task<Answer<SourcePlan>> KeptAsync(string document, CancellationToken ct) =>
        Task.FromResult(SimBriefDocument.Parse(document) is { } plan ? Answer.Of(plan) : Answer.Unreadable<SourcePlan>());

    public async Task<Answer<ImmutableList<PlanAirframe>>> AirframesAsync(CancellationToken ct)
    {
        var answer = await _host.Get<IOutsideClient>().ReplyAsync("https://www.simbrief.com/api/inputs.airframes.json", ct, ListWait);
        return !answer.Is(out var reply) ? answer.As<ImmutableList<PlanAirframe>>()
            : !reply.Refused && AirframeList.Parse(reply.Text) is { } all ? Answer.Of(all) : Answer.Unreadable<ImmutableList<PlanAirframe>>();
    }
}

public static partial class FetchAddress
{
    [GeneratedRegex(@"^[0-9]{1,7}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PilotId();

    /// <param name="pilot">A Pilot ID is up to seven digits; anything else is a username.</param>
    /// <param name="tag">Asks for the plan generated with this id; without it, for the latest plan.</param>
    public static string Of(string pilot, string client, string? tag = null) =>
        "https://www.simbrief.com/api/xml.fetcher.php?"
        + (PilotId().IsMatch(pilot) ? "userid=" : "username=") + Uri.EscapeDataString(pilot)
        + (tag is null ? "" : "&static_id=" + Uri.EscapeDataString(tag))
        + "&json=v2&client=" + Uri.EscapeDataString(client);
}

/// <summary>SimBrief's public airframe list. No add-on, maker or type is named here: all of it is SimBrief's.</summary>
public static partial class AirframeList
{
    [GeneratedRegex(@"\b(X-?Plane|P3D|Prepar3D|FSX|FS9)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherSim();

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,40}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Id();

    /// <summary>The airframes of the list that fit MSFS or name no sim; null when it is not SimBrief's list.</summary>
    public static ImmutableList<PlanAirframe>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            List<PlanAirframe> found = [];
            var types = 0;
            foreach (var type in doc.RootElement.EnumerateObject())
            {
                if (type.Value.ValueKind != JsonValueKind.Object || Text(type.Value, "aircraft_id") is not { } aircraft
                    || !type.Value.TryGetProperty("airframes", out var airframes) || airframes.ValueKind != JsonValueKind.Array) continue;
                types++;
                foreach (var a in airframes.EnumerateArray())
                {
                    if (a.ValueKind != JsonValueKind.Object || Text(a, "airframe_internal_id") is not { } id || !Id().IsMatch(id)
                        // SimBrief's own default: that is the plain type.
                        || id == aircraft) continue;
                    var name = Text(a, "airframe_comments") ?? Text(a, "airframe_name");
                    if (name is null || (OtherSim().IsMatch(name) && !name.Contains("MSFS", StringComparison.OrdinalIgnoreCase))) continue;
                    found.Add(new(id, name.Length > PlanLimits.LongestAirframe ? name[..PlanLimits.LongestAirframe].TrimEnd() : name, aircraft, Text(a, "airframe_icao")));
                    if (found.Count == PlanLimits.MostAirframes) return [.. found];
                }
            }
            return types == 0 ? null : [.. found];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static string? Text(JsonElement of, string name) =>
        of.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()?.Trim() is { Length: > 0 } text ? text : null;
}
