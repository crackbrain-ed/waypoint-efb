using System.Text.Json;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>Reads what a page script returned. Strict: one value of a wrong type, and nothing of the answer counts.</summary>
public static class PageJson
{
    public static T? Read<T>(string json, Func<JsonElement, T?> read) where T : class
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? read(doc.RootElement) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    public static bool? Bool(this JsonElement root, string name) => root.TryGetProperty(name, out var v)
        && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    public static int? Whole(this JsonElement root, string name) => root.TryGetProperty(name, out var v)
        && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    public static string? Text(this JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>The page the window began with, whatever values stand behind it.</summary>
    public static bool AtStart(this SeenPage page) =>
        new Uri(page.Address).GetLeftPart(UriPartial.Path) == new Uri(page.Start).GetLeftPart(UriPartial.Path);
}
