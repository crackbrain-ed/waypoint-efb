using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>
/// Stands for a flying network's sites on a fake run: what its plugin asks is answered from a folder, and nothing goes out. The
/// folder's addresses.json says what the last step of each address is. The feed, the ATIS list and the filings follow a script in
/// seconds since Start: {"at", "feed", "atis", "filings", "answer"} per line, a value being a file name and "answer" "timeout" or
/// "403". The latest line at or before the time applies.
/// </summary>
public sealed class FixtureNetwork(
    string folder, TimeProvider clock, string script = "script.jsonl", string history = "normal", TimeProvider? delays = null) : IOutsideClient
{
    /// <summary>The invented histories: <c>history-{name}.json</c>.</summary>
    public static readonly IReadOnlyList<string> Histories = ["normal", "empty", "refused", "slow", "wrong-shape", "very-long"];

    private readonly object _gate = new();
    private readonly List<(string Kind, DateTimeOffset At)> _reads = [];
    private readonly AsyncLocal<bool> _past = new();
    private DateTimeOffset? _started;

    /// <summary>Every read made, for the tests. Where the feed is, is not one.</summary>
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

    private static Answer<string> No(NoAnswerReason why, OutsideHold? held = null) => Answer.Missed<string>("the invented answer", new(why, held));

    public async Task<Answer<string>> GetAsync(string address, CancellationToken ct)
    {
        try
        {
            var to = new Uri(address);
            var kind = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(folder, "addresses.json"), ct))![to.Segments[^1]]?.GetValue<string>();
            return kind switch
            {
                "status" => Answer.Of(await File.ReadAllTextAsync(Path.Combine(folder, "status.json"), ct)),
                "feed" => Serve("feed", null),
                "atis" => Serve("atis", "[]"),
                "filings" when _past.Value => await Past("history-filings", null, root => root["flightplans"]!, ct),
                "filings" => Serve("filings", "[]"),
                "stats" => await Past("stats", null, root => root["stats"]!, ct),
                "history" => await Pages(System.Web.HttpUtility.ParseQueryString(to.Query), ct),
                "events" => Answer.Of(await File.ReadAllTextAsync(Path.Combine(folder, "events.json"), ct)),
                _ => No(NoAnswerReason.Unreachable),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return No(NoAnswerReason.Unreachable); }
        catch (JsonException) { return No(NoAnswerReason.BadAnswer); }
    }

    private Task<Answer<string>> Pages(System.Collections.Specialized.NameValueCollection query, CancellationToken ct)
    {
        int Of(string name) => int.Parse(query[name]!, CultureInfo.InvariantCulture);
        var (offset, limit) = (Of("offset"), Of("limit"));
        return Past("history", offset, root => Page(root, offset, limit), ct);
    }

    /// <summary>The network as the history is read of it: the filings of the past have the address of today's.</summary>
    public INetworkHistorySource PastOf(INetworkHistorySource network) => new PastSource(this, network);

    private sealed class PastSource(FixtureNetwork of, INetworkHistorySource network) : INetworkHistorySource
    {
        public async Task<NetworkRead<HistoryFilings>> ReadHistoryFilingsAsync(MemberId id, CancellationToken ct)
        {
            of._past.Value = true;
            return await network.ReadHistoryFilingsAsync(id, ct);
        }

        public Task<NetworkRead<MemberStats>> ReadStatsAsync(MemberId id, CancellationToken ct) => network.ReadStatsAsync(id, ct);
        public Task<NetworkRead<HistoryPage>> ReadHistoryAsync(MemberId id, int offset, int limit, CancellationToken ct) => network.ReadHistoryAsync(id, offset, limit, ct);
    }

    private async Task<Answer<string>> Past(string kind, int? offset, Func<JsonNode, JsonNode> body, CancellationToken ct)
    {
        lock (_gate) _reads.Add((kind, clock.GetUtcNow()));
        try
        {
            var root = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(folder, $"history-{history}.json"), ct))!;
            if (root["delaySeconds"] is { } delay)
                await Task.Delay(TimeSpan.FromSeconds(delay.GetValue<double>()), delays ?? TimeProvider.System, ct);
            if (root["answer"] is { } answer && (root["fromOffset"] is not { } from || offset >= from.GetValue<int>()))
                return No(answer.GetValue<string>() == "403" ? NoAnswerReason.Refused : NoAnswerReason.Timeout);
            return Answer.Of(body(root).ToJsonString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException
            or NullReferenceException or FormatException)
        {
            return No(NoAnswerReason.BadAnswer);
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

    /// <summary>Stamped with the time now, or the feed would count as frozen.</summary>
    private static string? StampedNow(string text, DateTimeOffset now)
    {
        if (JsonNode.Parse(text) is not JsonObject feed) return null;
        if (feed["general"] is not JsonObject general) feed["general"] = general = new JsonObject();
        general["update_timestamp"] = now.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
        return feed.ToJsonString();
    }

    private Answer<string> Serve(string kind, string? absent)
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
                foreach (var row in File.ReadLines(Path.Combine(folder, script)).Where(l => !string.IsNullOrWhiteSpace(l)))
                {
                    using var doc = JsonDocument.Parse(row);
                    var root = doc.RootElement;
                    var due = root.GetProperty("at").GetDouble() <= elapsed;
                    if (root.TryGetProperty("step", out var named) && named.GetString() == "filed") filedAt = root.GetProperty("at").GetDouble();
                    if (root.TryGetProperty("step", out var step) && Step?.Invoke(step.GetString()!) is { Waits: true } waited)
                        due = waited.At is { } happened && happened >= (_started ?? DateTimeOffset.MinValue) && now >= happened + AfterStep;
                    if (due) line = root.Clone();
                }
                if (line is { } at && at.TryGetProperty("answer", out var answer))
                    return No(answer.GetString() == "403" ? NoAnswerReason.Refused : NoAnswerReason.Timeout);
                var instead = kind == "feed" ? FeedInstead?.Invoke() : null;
                if (instead == NoFeed) return No(NoAnswerReason.Timeout);
                var body = instead is not null ? File.ReadAllText(Path.Combine(folder, instead))
                    : line is { } held && held.TryGetProperty(kind, out var file) ? File.ReadAllText(Path.Combine(folder, file.GetString()!)) : absent;
                if (body is null) return No(NoAnswerReason.Unreachable);
                // Never earlier than the script's own time: the invented plans are dated into the replay, after a quick press.
                if (Step?.Invoke("filed") is { Waits: true, At: { } pressed })
                {
                    var own = (_started ?? pressed).AddSeconds(filedAt);
                    body = Stamped(kind, body, pressed > own ? pressed : own);
                }
                return (kind == "feed" ? StampedNow(body, now) : body) is { } text ? Answer.Of(text) : No(NoAnswerReason.BadAnswer);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return No(NoAnswerReason.BadAnswer);
            }
        }
    }
}
