using WayPoint.Plugins.RealFlights;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plugins;
using System.Net;
using System.Text;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

/// <summary>The real flight line (plan 1.0.11, N4): an empty answer, outside JSON as data, the log line, the credit.</summary>
public sealed class AdsbLolDocumentTests : IDisposable
{
    private const string Token = "tok-abcdefghijklmnop-WXYZ";
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures", "adsblol");

    private sealed class Answers(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    // --- N4.1, X32: the reader
    [Fact]
    public void An_empty_list_is_no_real_flight_not_an_unread_answer()
    {
        var empty = File.ReadAllText(Path.Combine(Fixtures, "route", "WPT101.json"));
        var route = AdsbLolDocument.Route(empty, "WPT101");
        Assert.NotNull(route);
        Assert.Equal(("WPT101", null, null), (route.Callsign, route.Origin, route.Destination));
    }

    [Theory]
    [InlineData("[]", true)]
    [InlineData("{}", true)]
    [InlineData("[{}]", true)]
    [InlineData("""[{"airport_codes":"unknown"}]""", true)]
    [InlineData("""{"airport_codes":42,"plausible":"yes"}""", true)]
    [InlineData("""[1,2,3]""", false)]
    [InlineData("""[null]""", false)]
    [InlineData("\"text\"", false)]
    [InlineData("null", false)]
    [InlineData("42", false)]
    [InlineData("Service unavailable", false)]
    [InlineData("<html><body>error</body></html>", false)]
    [InlineData("", false)]
    [InlineData("[{\"airport_codes\":\"XEXA-XEXB\"", false)]
    public void Every_shape_gives_no_route_or_unread_and_never_throws(string json, bool readable)
    {
        var route = AdsbLolDocument.Route(json, "WPT101");
        if (readable) Assert.Null(Assert.IsType<RealRoute>(route).Origin);
        else Assert.Null(route);
    }

    [Fact]
    public void A_list_of_ten_thousand_rows_reads_the_first_and_deep_nesting_is_unread()
    {
        var rows = "[" + string.Join(",", Enumerable.Repeat("""{"callsign":"WPT101","airport_codes":"XEXA-XEXB","plausible":true}""", 10_000)) + "]";
        Assert.Equal(("XEXA", "XEXB"), AdsbLolDocument.Route(rows, "WPT101") is { } r ? (r.Origin, r.Destination) : default);
        var junk = "[" + string.Join(",", Enumerable.Range(0, 10_000).Select(i => $"\"row {i}\"")) + "]";
        Assert.Null(AdsbLolDocument.Route(junk, "WPT101"));
        Assert.Null(AdsbLolDocument.Route(new string('[', 5000) + new string(']', 5000), "WPT101"));
    }

    private sealed class InTurn(params string[] bodies) : HttpMessageHandler
    {
        private int _at;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(bodies[_at++], Encoding.UTF8, "application/json") });
    }

    /// <summary>A track that can't be read is the answer's fault: the plugin goes on, however often it comes.</summary>
    [Fact]
    public async Task Three_broken_tracks_are_not_read_and_the_next_good_one_is()
    {
        var good = File.ReadAllText(Path.Combine(Fixtures, "trace", "4b1815.json"));
        string[] broken = ["""{"timestamp":"soon","trace":[]}""", """{"timestamp":1e300,"trace":[[0,1,2,3,4]]}""", """{"timestamp":{},"trace":[[0,1,2,3,4]]}"""];
        List<string> log = [];
        var plugins = Registries.Start([() => new AdsbLolPlugin()], _ => { });
        // As far apart as a look-up asks, on a clock of its own.
        var clock = new ManualClock();
        var source = RealSources.Free(new RealHttp(new HttpClient(new InTurn([.. broken, good])), "1", clock, log.Add), log.Add, plugins);
        foreach (var _ in broken)
        {
            Assert.Equal(RealReason.BadAnswer, Assert.IsType<RealRead<IReadOnlyList<RealTrackPoint>>.NoAnswer>(await source.RecentTraceAsync("abc123", default)).Why);
            clock.Advance(TimeSpan.FromMinutes(1));
        }
        Assert.NotEmpty(Assert.IsType<RealRead<IReadOnlyList<RealTrackPoint>>.Got>(await source.RecentTraceAsync("abc123", default)).Value);
        Assert.Equal(Enumerable.Repeat("adsb.lol trace: answer not read", 3), log);
        Assert.Null(plugins.All.Single().Trouble);
        var count = Assert.Single(plugins.All.Single().Counts).Value;
        Assert.True(count.Calls >= 4);
        Assert.Equal(0, count.Failures);
    }

    [Theory]
    [InlineData("[[1e300,1,2,3,4],[60,1,2,300,200]]")]
    [InlineData("[[-1e12,1,2,3,4],[60,1,2,300,200]]")]
    [InlineData("[[60,1,2,300,200],[\"x\",1,2,3,4],[0,null,2,3,4],7]")]
    public void A_row_with_no_time_is_left_out_and_the_others_stay(string rows) =>
        Assert.Equal([new RealTrackPoint(DateTimeOffset.FromUnixTimeSeconds(1768039980), 1, 2, 300, 200)], AdsbLolDocument.Trace($$"""{"timestamp":1768039920,"trace":{{rows}}}""")!);

    [Fact]
    public async Task The_client_reads_an_empty_list_as_got_nothing()
    {
        var source = RealSources.Free(new HttpClient(new Answers(HttpStatusCode.OK, "[]")));
        var read = Assert.IsType<RealRead<RealRoute?>.Got>(await source.RouteAsync("WPT101", null, null, default));
        Assert.Null(read.Value);
    }

    // --- N4.4, X31: the log line
    [Fact]
    public async Task A_refused_route_call_is_logged_by_its_status_alone()
    {
        List<string> log = [];
        var source = RealSources.Free(new HttpClient(new Answers((HttpStatusCode)422, "{\"error\":\"WPT101\"}")), log: log.Add);
        Assert.Equal(RealReason.BadAnswer, Assert.IsType<RealRead<RealRoute?>.NoAnswer>(await source.RouteAsync("WPT101", 1.5, 2.5, default)).Why);
        Assert.Equal(["adsb.lol route: status 422"], log);
    }

    [Fact]
    public async Task An_answer_that_cannot_be_read_is_logged_as_not_read()
    {
        List<string> log = [];
        var source = RealSources.Free(new HttpClient(new Answers(HttpStatusCode.OK, "Service unavailable")), log: log.Add);
        Assert.Equal(RealReason.BadAnswer, Assert.IsType<RealRead<RealRoute?>.NoAnswer>(await source.RouteAsync("WPT101", null, null, default)).Why);
        Assert.Equal(["adsb.lol route: answer not read"], log);

        log.Clear();
        var big = new Answers(HttpStatusCode.OK, "[" + new string(' ', 200) + "]");
        Assert.IsType<RealRead<string>.NoAnswer>(await RealSources.Asked(big, s => s with { LongestAnswer = 100 }, null, log.Add));
        Assert.Equal(["adsb.lol route: answer not read"], log);
    }

    [Fact]
    public async Task An_answered_call_logs_nothing()
    {
        List<string> log = [];
        var source = RealSources.Free(new HttpClient(new Answers(HttpStatusCode.OK, "[]")), log: log.Add);
        await source.RouteAsync("WPT101", null, null, default);
        Assert.Empty(log);
    }

    [Fact]
    public async Task The_log_line_holds_neither_the_key_nor_an_address_nor_the_callsign()
    {
        List<string> log = [];
        var key = SecretKey.Parse(Token)!;
        var source = RealSources.Keyed(new HttpClient(new Answers(HttpStatusCode.InternalServerError, "echo " + Token + " https://example.invalid")), log: log.Add);
        await source.UsageAsync(key, default);
        await source.LightAsync(key, "XEXA", "XEXB", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1), 10, default);
        await source.FullAsync(key, "abc1", default);
        await source.TrackAsync(key, "abc1", default);
        var adsb = RealSources.Free(new HttpClient(new Answers(HttpStatusCode.InternalServerError, "WPT101")), log: log.Add);
        await adsb.RouteAsync("WPT101", 1.5, 2.5, default);
        await adsb.LiveAsync("WPT101", default);
        await adsb.RecentTraceAsync("abc123", default);
        Assert.Equal(["Flightradar24 usage: status 500", "Flightradar24 light: status 500", "Flightradar24 full: status 500", "Flightradar24 track: status 500",
            "adsb.lol route: status 500", "adsb.lol live: status 500", "adsb.lol trace: status 500"], log);
        Assert.All(log, line =>
        {
            Assert.DoesNotContain(Token, line);
            Assert.DoesNotContain("WXYZ", line);
            Assert.DoesNotContain("Bearer", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("http", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("WPT101", line);
            Assert.DoesNotContain("XEXA", line);
        });
    }

    // --- N4.5, X33: no credit for a look-up that failed
    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly FlightStore _store;

    public AdsbLolDocumentTests() => _store = FlightStore.Open(_folder.Db);

    public void Dispose() { _store.Dispose(); _folder.Dispose(); }

    private TwinFinder Finder(ScriptedAdsb adsb)
    {
        var real = new DirectRealStore(_store);
        return new TwinFinder(new RealWorldCalls(new ScriptedFr24(), adsb, new MemoryKeys(null), real, () => 2000, _clock, _ => { }), real, _clock);
    }

    private static TwinAsk Ask() => new("f1", "XEXA", "XEXB", new DateTimeOffset(2026, 1, 10, 10, 0, 0, TimeSpan.Zero), "WPT101", null, null);

    [Theory]
    [InlineData(RealReason.BadAnswer)]
    [InlineData(RealReason.Unreachable)]
    [InlineData(RealReason.Timeout)]
    [InlineData(RealReason.RateLimited)]
    public async Task A_failed_adsblol_look_up_carries_no_credit(RealReason fail)
    {
        var found = await Finder(new ScriptedAdsb { Fail = fail }).FindAsync(Ask(), default);
        Assert.Equal("cantTell", found.Record.Outcome);
        Assert.Null(found.Attribution);
    }

    [Fact]
    public async Task No_real_flight_from_adsblol_keeps_the_credit()
    {
        var found = await Finder(new ScriptedAdsb { Route = null }).FindAsync(Ask(), default);
        Assert.Equal(("none", RealSources.Credit), (found.Record.Outcome, found.Attribution));
    }

    [Fact]
    public async Task A_route_the_store_would_not_keep_carries_no_credit()
    {
        var adsb = new ScriptedAdsb { Route = new RealRoute("WPT101", "XEXA", "XEXB") };
        var calls = new RealWorldCalls(new ScriptedFr24(), adsb, new MemoryKeys(null), new DirectRealStore(_store), () => 2000, _clock, _ => { });
        var found = await new TwinFinder(calls, new FlakyStore(new DirectRealStore(_store)) { Closed = true }, _clock).FindAsync(Ask(), default);
        Assert.Equal(("cantTell", "storeUnavailable", (string?)null), (found.Record.Outcome, found.Record.Why, found.Attribution));
    }

    // --- a 429 is logged once per look-up run
    [Fact]
    public async Task A_429_is_logged_once_in_a_look_up_run()
    {
        List<string> log = [];
        var real = new DirectRealStore(_store);
        var adsb = RealSources.Free(new HttpClient(new Answers((HttpStatusCode)429, "")), _clock, log.Add);
        var free = new RealWorldCalls(new ScriptedFr24(), adsb, new MemoryKeys(null), real, () => 2000, _clock, log.Add);
        Assert.Equal("rateLimited", (await new TwinFinder(free, real, _clock).FindAsync(Ask(), default)).Record.Why);
        Assert.Single(log, line => line.Contains("429") || line.Contains("RateLimited"));
        Assert.DoesNotContain(log, line => line.Contains("429"));

        log.Clear();
        var fr24 = RealSources.Keyed(new HttpClient(new Answers((HttpStatusCode)429, "")), _clock, log.Add);
        var paid = new RealWorldCalls(fr24, new ScriptedAdsb(), new MemoryKeys(SecretKey.Parse(Token)), real, () => 2000, _clock, log.Add);
        Assert.Equal("rateLimited", (await new TwinFinder(paid, real, _clock).FindAsync(Ask() with { FlightId = "f2" }, default)).Record.Why);
        Assert.Single(log, line => line.Contains("429") || line.Contains("RateLimited"));
    }

    [Fact]
    public async Task Other_statuses_are_still_logged_with_their_number()
    {
        List<string> log = [];
        var real = new DirectRealStore(_store);
        var adsb = RealSources.Free(new HttpClient(new Answers((HttpStatusCode)503, "")), _clock, log.Add);
        var free = new RealWorldCalls(new ScriptedFr24(), adsb, new MemoryKeys(null), real, () => 2000, _clock, log.Add);
        await new TwinFinder(free, real, _clock).FindAsync(Ask(), default);
        Assert.Contains("adsb.lol route: status 503", log);
    }
}
