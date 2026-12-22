using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Recording;

/// <summary>
/// An airport cut out of a plan the logbook keeps, by the names that the documents saved there so far have. A document of
/// another shape gives none.
/// </summary>
public static class SavedAirport
{
    public static PlanAirport? Read(string? json)
    {
        if (json is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var node = doc.RootElement;
            // The alternates are a list or one object: the first counts.
            if (node.ValueKind == JsonValueKind.Array) node = node.GetArrayLength() > 0 ? node[0] : default;
            return Text(node, "icao_code") is { } icao
                ? new(icao, PlanLimits.Within(Number(node, "pos_lat"), -90, 90), PlanLimits.Within(Number(node, "pos_long"), -180, 180)) { Name = Text(node, "name") } : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException) { return null; }
    }

    private static string? Text(JsonElement node, string name) => node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var v) ? v switch
    {
        { ValueKind: JsonValueKind.String } when v.GetString() is { Length: > 0 } text => text,
        { ValueKind: JsonValueKind.Number } => v.GetRawText(),
        _ => null,
    } : null;

    private static double? Number(JsonElement node, string name) =>
        double.TryParse(Text(node, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
}
