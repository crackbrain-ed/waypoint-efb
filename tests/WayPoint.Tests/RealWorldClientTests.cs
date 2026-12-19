using System.Net;
using System.Net.Http.Headers;
using WayPoint.Core.RealWorld;

namespace WayPoint.Tests;

public sealed class RealWorldClientTests
{
    private const string Token = "tok-abcdefghijklmnop-WXYZ";
    private static readonly Fr24Key Key = Fr24Key.Parse(Token)!;
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Asked { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add((request, request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
            return await answer(request, ct);
        }
    }

    private static Handler Says(HttpStatusCode status, string body = "{\"data\":[]}", Action<HttpResponseMessage>? with = null) => new((_, _) =>
    {
        var r = new HttpResponseMessage(status) { Content = new StringContent(body) };
        with?.Invoke(r);
        return Task.FromResult(r);
    });

    private const string Light = """{"data":[{"fr24_id":"abc1","flight":"XX972","callsign":"XXA972","type":"A320","reg":"XA-XXX","orig_icao":"XEXA","dest_icao":"XEXB","datetime_takeoff":"2026-12-18T06:41:00","datetime_landed":"2026-12-18T08:10:00"},{"flight":"NOID","orig_icao":"XEXA","dest_icao":"XEXB"}]}""";

    // --- parsers
    [Fact]
    public void Usage_sums_credits() => Assert.Equal(60, Fr24Document.Usage("""{"data":[{"endpoint":"a","credits":20},{"endpoint":"b","credits":40}]}""", Now)!.CreditsLast30Days);

    [Fact]
    public void Light_reads_both_icao_spellings_and_skips_a_flight_without_an_id()
    {
        var one = Assert.Single(Fr24Document.Summaries(Light)!);
        Assert.Equal(("abc1", "XEXA", "XEXB"), (one.Fr24Id, one.Origin, one.Destination));
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 6, 41, 0, TimeSpan.Zero), one.TakeOff);
        var spelled = Fr24Document.Summaries("""{"data":[{"fr24_id":"x","origin_icao":"AAAA","destination_icao":"BBBB"}]}""")!;
        Assert.Equal("BBBB", Assert.Single(spelled).Destination);
    }

    [Fact]
    public void Full_reads_runways_distance_and_time()
    {
        var f = Assert.Single(Fr24Document.Summaries("""{"data":[{"fr24_id":"x","orig_icao":"AAAA","dest_icao":"BBBB","runway_takeoff":"27R","runway_landed":"09","actual_distance":926.0,"flight_time":3600}]}""")!);
        Assert.Equal(("27R", "09", 926.0, 3600.0), (f.RunwayTakeOff, f.RunwayLanded, f.DistanceKm, f.FlightTimeSeconds));
    }

    [Fact]
    public void Track_reads_points_and_bad_json_is_null()
    {
        var p = Assert.Single(Fr24Document.Track("""{"data":[{"fr24_id":"x","tracks":[{"timestamp":"2026-12-18T06:41:00Z","lat":1.5,"lon":2.5,"alt":3000,"gspeed":200}]}]}""")!);
        Assert.Equal((1.5, 2.5, 3000, 200), (p.Lat, p.Lon, p.AltitudeFt, p.GroundSpeedKt));
        Assert.Null(Fr24Document.Track("nonsense"));
        Assert.Null(Fr24Document.Summaries("{}"));
    }

    [Fact]
    public void Adsblol_route_live_and_trace_read()
    {
        Assert.Equal(("XEXA", "XEXB"), (AdsbLolDocument.Route("""{"airport_codes":"XEXA-XEXB","plausible":true}""", "XXA972")!.Origin, "XEXB"));
        Assert.Null(AdsbLolDocument.Route("""{"airport_codes":"XEXA-XEXB","plausible":false}""", "XXA972")!.Origin);
        Assert.True(AdsbLolDocument.TryLive("""{"ac":[{"hex":"ABC123","t":"A320","flight":"XXA972 "}]}""", out var live));
        Assert.Equal(("abc123", "A320", "XXA972"), (live!.Hex, live.Type, live.Callsign));
        Assert.True(AdsbLolDocument.TryLive("""{"ac":[]}""", out var none));
        Assert.Null(none);
        Assert.False(AdsbLolDocument.TryLive("x", out _));
        var t = AdsbLolDocument.Trace("""{"timestamp":1000,"trace":[[0,1,2,"ground",0],[10.5,1,2,5000,200]]}""")!;
        Assert.Equal((0, 5000), (t[0].AltitudeFt, t[1].AltitudeFt));
        Assert.Equal(10.5, (t[1].At - t[0].At).TotalSeconds);
    }

    // --- Flightradar24 client
    [Fact]
    public async Task Fr24_sends_bearer_version_and_the_light_query()
    {
        var h = Says(HttpStatusCode.OK, Light);
        var read = await new HttpFr24Source(new HttpClient(h), "1").LightAsync(Key, "XEXA", "XEXB", Now.AddDays(-1), Now, 10, default);
        Assert.IsType<RealRead<IReadOnlyList<RealFlightSummary>>.Got>(read);
        var r = Assert.Single(h.Asked).Request;
        Assert.Equal(("Bearer", "v1"), (r.Headers.Authorization!.Scheme, r.Headers.GetValues("Accept-Version").Single()));
        Assert.Equal("fr24api.flightradar24.com", r.RequestUri!.Host);
        Assert.Contains("routes=XEXA-XEXB", r.RequestUri.Query);
        Assert.Contains("limit=10", r.RequestUri.Query);
        Assert.StartsWith("/api/flight-summary/light", r.RequestUri.AbsolutePath);
    }

    [Fact]
    public async Task Fr24_full_and_track_ask_by_id()
    {
        var h = Says(HttpStatusCode.OK);
        var s = new HttpFr24Source(new HttpClient(h), "1");
        await s.FullAsync(Key, "abc1", default);
        await s.TrackAsync(Key, "abc1", default);
        Assert.Equal(["/api/flight-summary/full?flight_ids=abc1", "/api/flight-tracks?flight_id=abc1"], h.Asked.Select(a => a.Request.RequestUri!.PathAndQuery));
    }

    [Theory]
    [InlineData(401, RealReason.BadKey)]
    [InlineData(403, RealReason.BadKey)]
    [InlineData(402, RealReason.NoCredits)]
    [InlineData(500, RealReason.BadAnswer)]
    public async Task Fr24_maps_statuses(int status, RealReason why)
    {
        var read = await new HttpFr24Source(new HttpClient(Says((HttpStatusCode)status)), "1").UsageAsync(Key, default);
        Assert.Equal(why, Assert.IsType<RealRead<Fr24Usage>.NoAnswer>(read).Why);
    }

    [Fact]
    public async Task Fr24_429_reads_retry_after_in_seconds_and_as_a_date()
    {
        var seconds = Says((HttpStatusCode)429, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(42)));
        var no = (RealRead<Fr24Usage>.NoAnswer)await new HttpFr24Source(new HttpClient(seconds), "1").UsageAsync(Key, default);
        Assert.Equal((RealReason.RateLimited, TimeSpan.FromSeconds(42)), (no.Why, no.RetryAfter!.Value));
        var clock = new ManualClock();
        var date = Says((HttpStatusCode)429, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(clock.GetUtcNow().AddSeconds(90)));
        no = (RealRead<Fr24Usage>.NoAnswer)await new HttpFr24Source(new HttpClient(date), "1", clock).UsageAsync(Key, default);
        Assert.Equal(90, no.RetryAfter!.Value.TotalSeconds);
        var none = Says((HttpStatusCode)429);
        Assert.Null(((RealRead<Fr24Usage>.NoAnswer)await new HttpFr24Source(new HttpClient(none), "1").UsageAsync(Key, default)).RetryAfter);
    }

    [Fact]
    public async Task Fr24_timeout_unreachable_and_oversize()
    {
        var slow = new Handler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new(); });
        Assert.Equal(RealReason.Timeout, ((RealRead<Fr24Usage>.NoAnswer)await new HttpFr24Source(new HttpClient(slow), "1") { Timeout = TimeSpan.FromMilliseconds(50) }.UsageAsync(Key, default)).Why);
        var down = new Handler((_, _) => throw new HttpRequestException("secret-" + Token));
        var no = (RealRead<Fr24Usage>.NoAnswer)await new HttpFr24Source(new HttpClient(down), "1").UsageAsync(Key, default);
        Assert.Equal(RealReason.Unreachable, no.Why);
        Assert.DoesNotContain(Token, no.ToString());
        var big = await new HttpFr24Source(new HttpClient(Says(HttpStatusCode.OK, new string('x', 100))), "1") { MaxBytes = 10 }.UsageAsync(Key, default);
        Assert.Equal(RealReason.BadAnswer, ((RealRead<Fr24Usage>.NoAnswer)big).Why);
    }

    // --- adsb.lol client
    [Fact]
    public async Task Adsblol_routeset_posts_and_live_and_trace_ask_by_path()
    {
        var h = new Handler((r, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(r.Method == HttpMethod.Post ? """{"airport_codes":"XEXA-XEXB"}""" : r.RequestUri!.AbsolutePath.Contains("traces") ? """{"timestamp":1,"trace":[]}""" : """{"ac":[]}"""),
        }));
        var s = new HttpAdsbLolSource(new HttpClient(h), "1");
        var route = (RealRead<RealRoute?>.Got)await s.RouteAsync("XXA972", 1.5, 2.5, default);
        Assert.Equal("XEXB", route.Value!.Destination);
        Assert.Contains("\"callsign\":\"XXA972\"", h.Asked[0].Body);
        Assert.Contains("\"lng\":2.5", h.Asked[0].Body);
        Assert.Null(((RealRead<AdsbLive?>.Got)await s.LiveAsync("XXA972", default)).Value);
        Assert.IsType<RealRead<IReadOnlyList<RealTrackPoint>>.Got>(await s.RecentTraceAsync("abc123", default));
        // A generic client name and the program's version: nothing of the pilot.
        Assert.All(h.Asked, a => Assert.Equal(("wayPoint", "1"), (a.Request.Headers.UserAgent.Single().Product!.Name, a.Request.Headers.UserAgent.Single().Product!.Version)));
        Assert.All(h.Asked, a => Assert.Single(a.Request.Headers.UserAgent));
        Assert.Equal("api.adsb.lol", h.Asked[0].Request.RequestUri!.Host);
    }

    [Fact]
    public async Task Adsblol_429_reads_retry_after_and_403_is_a_bad_answer()
    {
        var limited = Says((HttpStatusCode)429, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(7)));
        var no = (RealRead<AdsbLive?>.NoAnswer)await new HttpAdsbLolSource(new HttpClient(limited), "1").LiveAsync("X", default);
        Assert.Equal((RealReason.RateLimited, 7.0), (no.Why, no.RetryAfter!.Value.TotalSeconds));
        no = (RealRead<AdsbLive?>.NoAnswer)await new HttpAdsbLolSource(new HttpClient(Says(HttpStatusCode.Forbidden)), "1").LiveAsync("X", default);
        Assert.Equal(RealReason.BadAnswer, no.Why);
    }

    [Fact]
    public async Task No_answer_carries_the_key()
    {
        var statuses = new[] { HttpStatusCode.Unauthorized, HttpStatusCode.PaymentRequired, (HttpStatusCode)429, HttpStatusCode.InternalServerError };
        foreach (var status in statuses)
        {
            var h = Says(status, "echo " + Token);
            var source = new HttpFr24Source(new HttpClient(h), "1");
            var said = new List<object>
            {
                await source.UsageAsync(Key, default), await source.LightAsync(Key, "XEXA", "XEXB", Now.AddDays(-1), Now, 10, default),
                await source.FullAsync(Key, "abc1", default), await source.TrackAsync(Key, "abc1", default),
            };
            Assert.All(said, a => Assert.DoesNotContain(Token, a.ToString()));
            // The token travels in one header, never in an address.
            Assert.All(h.Asked, a => Assert.DoesNotContain(Token, a.Request.RequestUri!.ToString()));
        }
        Assert.DoesNotContain(Token, Key.ToString());
    }

    [Fact]
    public async Task The_fixture_sources_answer_from_their_folders_and_refuse_an_invalid_key()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "fixtures");
        var fr24 = new FixtureFr24Source(Path.Combine(folder, "fr24"));
        var from = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var light = (RealRead<IReadOnlyList<RealFlightSummary>>.Got)await fr24.LightAsync(Key, "XEXA", "XEXB", from, from.AddDays(1), 10, default);
        Assert.Equal(["XA101", "XA103"], light.Value.Select(f => f.Flight));
        Assert.Empty(((RealRead<IReadOnlyList<RealFlightSummary>>.Got)await fr24.LightAsync(Key, "XEXA", "XEXB", from.AddDays(-5), from.AddDays(-4), 10, default)).Value);
        Assert.Empty(((RealRead<IReadOnlyList<RealFlightSummary>>.Got)await fr24.LightAsync(Key, "XEXC", "XEXD", from, from.AddDays(1), 10, default)).Value);
        var full = (RealRead<RealFlightSummary?>.Got)await fr24.FullAsync(Key, "fx24a001", default);
        Assert.Equal(("16", "34"), (full.Value!.RunwayTakeOff, full.Value.RunwayLanded));
        Assert.Equal(39, ((RealRead<IReadOnlyList<RealTrackPoint>>.Got)await fr24.TrackAsync(Key, "fx24a001", default)).Value.Count);
        Assert.Equal(23, ((RealRead<Fr24Usage>.Got)await fr24.UsageAsync(Key, default)).Value.CreditsLast30Days);
        var bad = Fr24Key.Parse("invalid-abcdefghijklmnop")!;
        Assert.Equal(RealReason.BadKey, ((RealRead<Fr24Usage>.NoAnswer)await fr24.UsageAsync(bad, default)).Why);

        var adsb = new FixtureAdsbLolSource(Path.Combine(folder, "adsblol"));
        var route = (RealRead<RealRoute?>.Got)await adsb.RouteAsync("XAMPLE1", null, null, default);
        Assert.Equal(("XEXA", "XEXB"), (route.Value!.Origin, route.Value.Destination));
        Assert.Null(((RealRead<RealRoute?>.Got)await adsb.RouteAsync("NOSUCH", null, null, default)).Value);
        var live = (RealRead<AdsbLive?>.Got)await adsb.LiveAsync("XAMPLE1", default);
        Assert.Equal(("4b1815", "XTWN"), (live.Value!.Hex, live.Value.Type));
        var trace = (RealRead<IReadOnlyList<RealTrackPoint>>.Got)await adsb.RecentTraceAsync("4b1815", default);
        Assert.Equal((39, 0), (trace.Value.Count, trace.Value[0].AltitudeFt));
    }
}
