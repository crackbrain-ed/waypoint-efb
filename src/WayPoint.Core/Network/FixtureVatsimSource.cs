using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>
/// Serves invented answers from a folder on a script in seconds since Start: {"at", "feed", "atis", "filings",
/// "answer"} per line, a value being a file name and "answer" "timeout" or "403". The latest line at or before the
/// time applies.
/// </summary>
public sealed class FixtureVatsimSource(
    string folder, TimeProvider clock, string script = "script.jsonl", string history = "normal", TimeProvider? delays = null)
    : IVatsimSource, IVatsimHistorySource
{
    /// <summary>The invented histories: <c>history-{name}.json</c>.</summary>
    public static readonly IReadOnlyList<string> Histories = ["normal", "empty", "refused", "slow", "wrong-shape", "very-long"];

    private readonly object _gate = new();
    private readonly List<(string Kind, DateTimeOffset At)> _reads = [];
    private DateTimeOffset? _started;

    /// <summary>Every read made, for the tests.</summary>
    public IReadOnlyList<(string Kind, DateTimeOffset At)> Reads { get { lock (_gate) return _reads.ToList(); } }

    /// <summary>
    /// For a line with a step name: whether it waits for that step rather than its time, and when the step happened. It
    /// applies 5 s after.
    /// </summary>
    public Func<string, (bool Waits, DateTimeOffset? At)>? Step { get; set; }

    /// <summary>The feed's file in place of the script's, or <see cref="NoFeed"/>; null for the script's.</summary>
    public Func<string?>? FeedInstead { get; set; }
    public const string NoFeed = "timeout";

    private static readonly TimeSpan AfterStep = TimeSpan.FromSeconds(5);

    /// <summary>A Start was taken: the script begins again.</summary>
    public void Started(DateTimeOffset at) { lock (_gate) _started = at; }

    public Task<VatsimRead<NetworkFeed>> ReadFeedAsync(CancellationToken ct) => Task.FromResult(Serve("feed", null, (text, now) =>
    {
        // Stamped with the time now, or the feed would count as frozen.
        if (JsonNode.Parse(text) is not JsonObject feed) return null;
        if (feed["general"] is not JsonObject general) feed["general"] = general = new JsonObject();
        general["update_timestamp"] = now.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
        return VatsimDocument.Feed(feed.ToJsonString());
    }));

    public Task<VatsimRead<AtisList>> ReadAtisAsync(CancellationToken ct) =>
        Task.FromResult(Serve("atis", "[]", (text, _) => VatsimDocument.Atis(text)));

    public Task<VatsimRead<FilingList>> ReadFilingsAsync(VatsimId id, CancellationToken ct) =>
        Task.FromResult(Serve("filings", "[]", (text, _) => VatsimDocument.Filings(text)));

    public Task<VatsimRead<HistoryFilings>> ReadHistoryFilingsAsync(VatsimId id, CancellationToken ct) => Past(
        "history-filings", null, root => VatsimDocument.HistoryFilings(root["flightplans"]!.ToJsonString()), ct);

    public Task<VatsimRead<MemberStats>> ReadStatsAsync(VatsimId id, CancellationToken ct) => Past(
        "stats", null, root => VatsimDocument.Stats(root["stats"]!.ToJsonString()), ct);

    public Task<VatsimRead<HistoryPage>> ReadHistoryAsync(VatsimId id, int offset, int limit, CancellationToken ct) => Past(
        "history", offset, root => VatsimDocument.HistoryPage(Page(root, offset, limit).ToJsonString()), ct);

    private async Task<VatsimRead<T>> Past<T>(string kind, int? offset, Func<JsonNode, T?> parse, CancellationToken ct) where T : class
    {
        DateTimeOffset now;
        lock (_gate) _reads.Add((kind, now = clock.GetUtcNow()));
        try
        {
            var root = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(folder, $"history-{history}.json"), ct))!;
            if (root["delaySeconds"] is { } delay)
                await Task.Delay(TimeSpan.FromSeconds(delay.GetValue<double>()), delays ?? TimeProvider.System, ct);
            if (root["answer"] is { } answer && (root["fromOffset"] is not { } from || offset >= from.GetValue<int>()))
                return new VatsimRead<T>.NoAnswer(answer.GetValue<string>() == "403" ? NoAnswerReason.Refused : NoAnswerReason.Timeout);
            return parse(root) is { } value
                ? new VatsimRead<T>.Got(value, now) : new VatsimRead<T>.NoAnswer(NoAnswerReason.BadAnswer);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException
            or NullReferenceException or FormatException)
        {
            return new VatsimRead<T>.NoAnswer(NoAnswerReason.BadAnswer);
        }
    }

    /// <summary>The page asked for; a body without a list is served as it is.</summary>
    private static JsonNode Page(JsonNode root, int offset, int limit)
    {
        var body = root["history"]!;
        if (body is not JsonObject whole || whole["items"] is not JsonArray items) return body;
        var times = root["times"]?.GetValue<int>() ?? 1;
        var count = root["times"] is null ? whole["count"]?.GetValue<int>() ?? items.Count : items.Count * times;
        var page = new JsonArray();
        for (var i = offset; i < Math.Min(offset + limit, items.Count * times); i++)
        {
            var entry = items[i % items.Count]!.DeepClone();
            if (i / items.Count is > 0 and var back)
            {
                entry["id"] = $"{entry["id"]}-{back}";
                foreach (var name in new[] { "start", "end" })
                    if (entry[name] is { } at)
                        entry[name] = DateTimeOffset.Parse(at.GetValue<string>(), CultureInfo.InvariantCulture)
                            .AddDays(-back).ToString("o", CultureInfo.InvariantCulture);
            }
            page.Add(entry);
        }
        return new JsonObject { ["items"] = page, ["count"] = count };
    }

    /// <summary>The filing made by wayPoint's press carries the press's time: the script's own may be older than the plan.</summary>
    private static string Stamped(string kind, string body, DateTimeOffset at)
    {
        var (list, name) = kind switch { "filings" => ((string?)null, "filed"), "feed" => ("prefiles", "last_updated"), _ => (null, null) };
        if (name is null) return body;
        var root = JsonNode.Parse(body);
        if ((list is null ? root : root?[list]) is not JsonArray entries) return body;
        foreach (var entry in entries.OfType<JsonObject>()) entry[name] = at.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
        return root!.ToJsonString();
    }

    private VatsimRead<T> Serve<T>(string kind, string? absent, Func<string, DateTimeOffset, T?> parse) where T : class
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            _reads.Add((kind, now));
            var elapsed = _started is { } started ? (now - started).TotalSeconds : 0;
            try
            {
                JsonElement? line = null;
                var filedAt = 0d;
                foreach (var text in File.ReadLines(Path.Combine(folder, script)).Where(l => !string.IsNullOrWhiteSpace(l)))
                {
                    using var doc = JsonDocument.Parse(text);
                    var root = doc.RootElement;
                    var due = root.GetProperty("at").GetDouble() <= elapsed;
                    if (root.TryGetProperty("step", out var named) && named.GetString() == "filed") filedAt = root.GetProperty("at").GetDouble();
                    if (root.TryGetProperty("step", out var step) && Step?.Invoke(step.GetString()!) is { Waits: true } waited)
                        due = waited.At is { } happened && happened >= (_started ?? DateTimeOffset.MinValue) && now >= happened + AfterStep;
                    if (due) line = root.Clone();
                }
                if (line is { } at && at.TryGetProperty("answer", out var answer))
                    return new VatsimRead<T>.NoAnswer(answer.GetString() == "403" ? NoAnswerReason.Refused : NoAnswerReason.Timeout);
                var instead = kind == "feed" ? FeedInstead?.Invoke() : null;
                if (instead == NoFeed) return new VatsimRead<T>.NoAnswer(NoAnswerReason.Timeout);
                var body = instead is not null ? File.ReadAllText(Path.Combine(folder, instead))
                    : line is { } held && held.TryGetProperty(kind, out var file) ? File.ReadAllText(Path.Combine(folder, file.GetString()!)) : absent;
                if (body is null) return new VatsimRead<T>.NoAnswer(NoAnswerReason.Unreachable);
                // Never earlier than the script's own time: the invented plans are dated into the replay, after a quick press.
                if (Step?.Invoke("filed") is { Waits: true, At: { } pressed })
                {
                    var own = (_started ?? pressed).AddSeconds(filedAt);
                    body = Stamped(kind, body, pressed > own ? pressed : own);
                }
                return parse(body, now) is { } value
                    ? new VatsimRead<T>.Got(value, now) : new VatsimRead<T>.NoAnswer(NoAnswerReason.BadAnswer);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return new VatsimRead<T>.NoAnswer(NoAnswerReason.BadAnswer);
            }
        }
    }
}
