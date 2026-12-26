using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Outside;
using WayPoint.Core.Replay;

namespace WayPoint.Tests;

/// <summary>
/// The outside world of a pinned flight: the program's own HTTP clients ask it, and it answers from the invented fixtures.
/// Nothing leaves the PC. The callsign of the fixtures reads WPT101 here.
/// </summary>
internal sealed class PinnedWeb(TimeProvider clock) : HttpMessageHandler
{
    public const string Member = "9000001";
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
    private readonly List<string> _asked = [], _sent = [];

    /// <summary>The pilot, or the airline, has made the plan.</summary>
    public bool Made { get; set; }

    /// <summary>For a flight on which wayPoint files and connects itself: whether that step was made. Null for the script's own times.</summary>
    public Func<string, bool>? Reached { get; set; }

    /// <summary>What the services of invented plugins answer; null for an address that is none of theirs.</summary>
    public Func<HttpRequestMessage, string?>? Guests { get; init; }

    /// <summary>While it is not done, no service has answered yet: for a step that is only there as long as a read runs.</summary>
    public Task Held { get; set; } = Task.CompletedTask;

    /// <summary>Every call in order: the service it is counted under, and the address without what is the pilot's.</summary>
    public IReadOnlyList<string> Asked { get { lock (_asked) return _asked.ToList(); } }

    /// <summary>The same calls with nothing left out: address, headers and body.</summary>
    public IReadOnlyList<string> Sent { get { lock (_asked) return _sent.ToList(); } }

    public HttpClient Client(OutsideCalls calls) => new(new OutsideHandler(calls, new NoWait(clock), this));

    public static string Read(params string[] path) => File.ReadAllText(Path.Combine([Fixtures, .. path]))
        .Replace("XAMPLE1", "WPT101").Replace("\"XMP\"", "\"WPT\"").Replace("\"123\"", "\"101\"");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var to = request.RequestUri!;
        var id = System.Web.HttpUtility.ParseQueryString(to.Query)["static_id"];
        var said = $"{OutsideLimits.Of(to)}: {request.Method} {to.Host}{to.PathAndQuery.Replace(Member, "{member}")}";
        if (id is not null) said = said.Replace(id, "{plan}");
        var whole = $"{request}\n{request.Content?.ReadAsStringAsync(ct).GetAwaiter().GetResult()}";
        lock (_asked)
        {
            _asked.Add(said.Replace("example-pilot", "{pilot}"));
            _sent.Add(whole);
        }
        await Held.WaitAsync(ct);
        var body = Guests?.Invoke(request) ?? Answer(to, id);
        return new HttpResponseMessage(body is null ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
        {
            Content = new StringContent(body ?? "{}", Encoding.UTF8, "application/json"),
        };
    }

    private string? Answer(Uri to, string? plan) => (to.Host, to.AbsolutePath) switch
    {
        ("www.simbrief.com", _) when plan is not null => Made ? Read("simbrief", "matching.json").Replace("{static_id}", plan) : null,
        ("www.simbrief.com", _) => Made ? Read("simbrief", "vamsys.json").Replace("{static_id}", "") : Read("simbrief", "older.json"),
        ("status.vatsim.net", _) => """{"data":{"v3":["https://data.vatsim.net/v3/vatsim-data.json"]}}""",
        ("data.vatsim.net", var path) => Vatsim(path.Contains("atis") ? "atis" : "feed"),
        ("api.vatsim.net", _) => Vatsim("filings"),
        ("api.adsb.lol", "/api/0/routeset") => $"[{Read("adsblol", "route", "XAMPLE1.json")}]",
        ("api.adsb.lol", _) => Read("adsblol", "live", "XAMPLE1.json"),
        ("aviationweather.gov", "/api/data/taf") => Read("forecast", "taf.json"),
        ("aviationweather.gov", "/api/data/isigmet") => Read("forecast", "isigmet.json"),
        ("aviationweather.gov", _) => "[]",
        _ => throw new InvalidOperationException($"The example flight asks no such address: {to.Host}"),
    };

    /// <summary>The fixtures' script, in seconds of the example flight; the feed carries the flight's own time.</summary>
    private string Vatsim(string what)
    {
        var now = clock.GetUtcNow();
        var line = File.ReadLines(Path.Combine(Fixtures, "vatsim", "script.jsonl")).Where(l => l.Trim().Length > 0)
            .Select(l => JsonNode.Parse(l)!).Last(l => Reached is { } reached && l["step"] is { } step ? reached(step.GetValue<string>())
                : l["at"]!.GetValue<double>() <= (now - Support.Example().StartUtc).TotalSeconds);
        var body = Read("vatsim", line[what]!.GetValue<string>());
        if (what != "feed") return body;
        var feed = JsonNode.Parse(body)!;
        feed["general"]!["update_timestamp"] = now.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
        return feed.ToJsonString();
    }

    /// <summary>The flight's time, on which a wait is over at once: the limiter's gap is a time that no replay has.</summary>
    private sealed class NoWait(TimeProvider clock) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
        public override long GetTimestamp() => clock.GetTimestamp();
        public override long TimestampFrequency => clock.TimestampFrequency;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, dueTime == Timeout.InfiniteTimeSpan ? dueTime : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }
}
