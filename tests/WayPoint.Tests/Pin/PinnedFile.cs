using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WayPoint.Tests;

/// <summary>
/// The pinned answers of <c>tests/fixtures/pin</c>: what the program said before its parts moved into plugins. A test makes the
/// answer anew and compares it as JSON: the order of keys is free, the order of lists counts. WAYPOINT_WRITE_PIN=1 writes the
/// files anew, and the tests that wrote one fail, so no green run has renewed a pin. WAYPOINT_UPDATE_FIXTURES does nothing here.
/// </summary>
internal static class PinnedFile
{
    public const string Switch = "WAYPOINT_WRITE_PIN";
    private const int Told = 25, Width = 170;

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Not by the compiler's path of this file: a Release build writes the repository as /_/.</summary>
    public static string Folder { get; } = Path.Combine(BuildOutputTests.Root(), "tests", "fixtures", "pin");

    public static bool Writes(Func<string, string?> environment) => environment(Switch) == "1";

    public static void Check(string name, JsonNode now, int width = Width) => Check(name, now, Folder, Writes(Environment.GetEnvironmentVariable), width);

    public static void Check(string name, JsonNode now, string folder, bool write, int width = Width)
    {
        var path = Path.Combine(folder, name + ".json");
        if (write)
        {
            File.WriteAllText(path, Text(now, width: width) + "\n");
            Assert.Fail($"{name}.json was written anew, because {Switch} is set. Look at its diff, then run without it.");
        }
        Assert.True(File.Exists(path), $"tests/fixtures/pin/{name}.json is missing.");
        var differ = Differences(JsonNode.Parse(File.ReadAllText(path)), JsonNode.Parse(now.ToJsonString(Json)));
        Assert.True(differ.Count == 0, $"""
            tests/fixtures/pin/{name}.json: {differ.Count} {(differ.Count == 1 ? "value differs" : "values differ")} from what the program says now.
            {string.Join("\n", differ.Take(Told))}{(differ.Count > Told ? $"\n… and {differ.Count - Told} more" : "")}
            """);
    }

    /// <summary>One line per value that differs: its path, what is pinned and what it is now.</summary>
    public static List<string> Differences(JsonNode? pinned, JsonNode? now, string path = "$")
    {
        if (pinned is JsonObject a && now is JsonObject b)
            return a.Select(p => p.Key).Union(b.Select(p => p.Key)).SelectMany(key =>
            {
                var at = $"{path}.{key}";
                return !b.ContainsKey(key) ? [$"{at}: pinned {Said(a[key])}, now left out"]
                    : !a.ContainsKey(key) ? [$"{at}: not pinned, now {Said(b[key])}"]
                    : Differences(a[key], b[key], at);
            }).ToList();
        if (pinned is JsonArray x && now is JsonArray y)
            return Enumerable.Range(0, Math.Max(x.Count, y.Count)).SelectMany(i =>
            {
                var at = $"{path}[{i}]";
                return i >= y.Count ? [$"{at}: pinned {Said(x[i])}, now left out"]
                    : i >= x.Count ? [$"{at}: not pinned, now {Said(y[i])}"]
                    : Differences(x[i], y[i], at);
            }).ToList();
        return Said(pinned, whole: true) == Said(now, whole: true) ? [] : [$"{path}: pinned {Said(pinned)}, now {Said(now)}"];
    }

    private static string Said(JsonNode? value, bool whole = false)
    {
        var text = value?.ToJsonString(Json) ?? "null";
        return whole || text.Length <= 300 ? text : text[..300] + "…";
    }

    /// <summary>Indented, but whatever fits on one line stays on one, and a long list of plain values fills its lines.</summary>
    public static string Text(JsonNode? node, int depth = 0, int width = Width)
    {
        var line = node?.ToJsonString(Json) ?? "null";
        if (depth > 0 && line.Length + 2 * depth <= width || node is not (JsonObject or JsonArray)) return line;
        var (inner, outer) = (new string(' ', 2 * depth + 2), new string(' ', 2 * depth));
        var parts = node is JsonObject o
            ? o.Select(p => $"{inner}{JsonSerializer.Serialize(p.Key, Json)}: {Text(p.Value, depth + 1, width)}")
            : ((JsonArray)node).Select(v => inner + Text(v, depth + 1, width));
        if (node is JsonArray list && list.All(v => v is null or JsonValue && Said(v, whole: true).Length <= 12)) parts = Filled(list, inner);
        var (open, close) = node is JsonObject ? ('{', '}') : ('[', ']');
        return new StringBuilder().Append(open).Append('\n').AppendJoin(",\n", parts).Append('\n').Append(outer).Append(close).ToString();
    }

    private static IEnumerable<string> Filled(JsonArray values, string inner)
    {
        var line = inner;
        foreach (var value in values.Select(v => Said(v, whole: true)))
        {
            if (line.Length + value.Length > Width)
            {
                yield return line;
                line = inner;
            }
            line += line == inner ? value : "," + value;
        }
        yield return line;
    }

    /// <summary>A value as the program's own pages get it.</summary>
    public static JsonNode Of(object? value) => JsonSerializer.SerializeToNode(value, WayPoint.Core.Session.Snapshot.Json)!;
}
