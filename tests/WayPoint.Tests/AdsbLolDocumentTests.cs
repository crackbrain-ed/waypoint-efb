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

    [Fact]
    public async Task The_client_reads_an_empty_list_as_got_nothing()
    {
        var source = new HttpAdsbLolSource(new HttpClient(new Answers(HttpStatusCode.OK, "[]")), "1");
        var read = Assert.IsType<RealRead<RealRoute?>.Got>(await source.RouteAsync("WPT101", null, null, default));
        Assert.Null(read.Value);
    }

    // --- N4.4, X31: the log line
    [Fact]
    public async Task A_refused_route_call_is_logged_by_its_status_alone()
    {
        List<string> log = [];
        var source = new HttpAdsbLolSource(new HttpClient(new Answers((HttpStatusCode)422, "{\"error\":\"WPT101\"}")), "1", log: log.Add);
        Assert.Equal(RealReason.BadAnswer, Assert.IsType<RealRead<RealRoute?>.NoAnswer>(await source.RouteAsync("WPT101", 1.5, 2.5, default)).Why);
        Assert.Equal(["adsb.lol route: status 422"], log);
    }

    [Fact]
    public async Task An_answer_that_cannot_be_read_is_logged_as_not_read()
    {
        List<string> log = [];
        var source = new HttpAdsbLolSource(new HttpClient(new Answers(HttpStatusCode.OK, "Service unavailable")), "1", log: log.Add);
        Assert.Equal(RealReason.BadAnswer, Assert.IsType<RealRead<RealRoute?>.NoAnswer>(await source.RouteAsync("WPT101", null, null, default)).Why);
        Assert.Equal(["adsb.lol route: answer not read"], log);

        log.Clear();
        var big = new HttpAdsbLolSource(new HttpClient(new Answers(HttpStatusCode.OK, "[" + new string(' ', 200) + "]")), "1", log: log.Add) { MaxBytes = 100 };
        Assert.IsType<RealRead<RealRoute?>.NoAnswer>(await big.RouteAsync("WPT101", null, null, default));
        Assert.Equal(["adsb.lol route: answer not read"], log);
    }

    [Fact]
    public async Task An_answered_call_logs_nothing()
    {
        List<string> log = [];
        var source = new HttpAdsbLolSource(new HttpClient(new Answers(HttpStatusCode.OK, "[]")), "1", log: log.Add);
        await source.RouteAsync("WPT101", null, null, default);
        Assert.Empty(log);
    }

    [Fact]
    public async Task The_log_line_holds_neither_the_key_nor_an_address_nor_the_callsign()
    {
        List<string> log = [];
        var key = Fr24Key.Parse(Token)!;
        var source = new HttpFr24Source(new HttpClient(new Answers(HttpStatusCode.InternalServerError, "echo " + Token + " https://example.invalid")), "1", log: log.Add);
        await source.UsageAsync(key, default);
        await source.LightAsync(key, "XEXA", "XEXB", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1), 10, default);
        await source.FullAsync(key, "abc1", default);
        await source.TrackAsync(key, "abc1", default);
        var adsb = new HttpAdsbLolSource(new HttpClient(new Answers(HttpStatusCode.InternalServerError, "WPT101")), "1", log: log.Add);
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
        Assert.Equal(("none", AdsbLol.Attribution), (found.Record.Outcome, found.Attribution));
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
        var adsb = new HttpAdsbLolSource(new HttpClient(new Answers((HttpStatusCode)429, "")), "1", _clock, log.Add);
        var free = new RealWorldCalls(new ScriptedFr24(), adsb, new MemoryKeys(null), real, () => 2000, _clock, log.Add);
        Assert.Equal("rateLimited", (await new TwinFinder(free, real, _clock).FindAsync(Ask(), default)).Record.Why);
        Assert.Single(log, line => line.Contains("429") || line.Contains("RateLimited"));
        Assert.DoesNotContain(log, line => line.Contains("429"));

        log.Clear();
        var fr24 = new HttpFr24Source(new HttpClient(new Answers((HttpStatusCode)429, "")), "1", _clock, log.Add);
        var paid = new RealWorldCalls(fr24, new ScriptedAdsb(), new MemoryKeys(Fr24Key.Parse(Token)), real, () => 2000, _clock, log.Add);
        Assert.Equal("rateLimited", (await new TwinFinder(paid, real, _clock).FindAsync(Ask() with { FlightId = "f2" }, default)).Record.Why);
        Assert.Single(log, line => line.Contains("429") || line.Contains("RateLimited"));
    }

    [Fact]
    public async Task Other_statuses_are_still_logged_with_their_number()
    {
        List<string> log = [];
        var real = new DirectRealStore(_store);
        var adsb = new HttpAdsbLolSource(new HttpClient(new Answers((HttpStatusCode)503, "")), "1", _clock, log.Add);
        var free = new RealWorldCalls(new ScriptedFr24(), adsb, new MemoryKeys(null), real, () => 2000, _clock, log.Add);
        await new TwinFinder(free, real, _clock).FindAsync(Ask(), default);
        Assert.Contains("adsb.lol route: status 503", log);
    }
}
