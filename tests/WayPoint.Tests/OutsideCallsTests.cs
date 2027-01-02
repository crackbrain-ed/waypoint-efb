using WayPoint.Tests.Plugins;
using WayPoint.Core.Plugins;
using System.Net;
using System.Text.RegularExpressions;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;

namespace WayPoint.Tests;

/// <summary>The one gate in front of every call and every page of wayPoint's own.</summary>
public sealed class OutsideCallsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();

    public void Dispose() => _folder.Dispose();

    private OutsideCalls Calls() => new(Path.Combine(_folder.Path, OutsideCalls.FileName), _clock, _ => { }, OutsideLimits.Sites);

    [Fact]
    public void An_hour_and_a_day_hold_only_so_many_and_a_restart_starts_nothing_afresh()
    {
        var limit = OutsideLimits.Of(OutsideSite.SimBrief);
        var hours = 0;
        for (var taken = 0; taken < limit.PerDay;)
        {
            // A new gate each time: the program was started again.
            var turn = Calls().Take(OutsideSite.SimBrief);
            if (turn.Until is { } until)
            {
                Assert.Equal(0, until.Minute);
                Assert.Equal(until, Calls().Until(OutsideSite.SimBrief)?.At);
                _clock.SetWall(until);
                hours++;
                continue;
            }
            taken++;
            _clock.Advance(limit.Gap);
        }
        Assert.Equal(limit.PerDay / limit.PerHour - 1, hours);
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(new DateTimeOffset(2026, 1, 11, 0, 0, 0, TimeSpan.Zero), Calls().Take(OutsideSite.SimBrief).Until);
        // One service's count is not another's.
        Assert.False(Calls().Take(OutsideSite.VatsimMember).No);
        _clock.SetWall(new DateTimeOffset(2026, 1, 11, 0, 0, 0, TimeSpan.Zero));
        Assert.False(Calls().Take(OutsideSite.SimBrief).No);
    }

    [Fact]
    public void A_short_gap_is_waited_out_and_a_long_one_is_said()
    {
        var calls = Calls();
        Assert.Equal(default, calls.Take(OutsideSite.SimBrief));
        Assert.Equal(TimeSpan.FromSeconds(2), calls.Take(OutsideSite.SimBrief).Wait);
        Assert.Equal(default, calls.Take(OutsideSite.VamsysBooking));
        Assert.Equal(_clock.GetUtcNow().AddMinutes(2), calls.Take(OutsideSite.VamsysBooking).Until);
        Assert.Equal((OutsideWhy.Gap, "wayPoint pressed Book a moment ago. It can press again at 10:02Z."),
            (calls.Until(OutsideSite.VamsysBooking)!.Why, calls.Until(OutsideSite.VamsysBooking)!.Words));
        // A press that reads again waits for nothing: the second in a row is told so.
        Assert.Null(calls.Until(OutsideSite.SimBrief));
        Assert.Equal("wayPoint read SimBrief a moment ago. It can read again at 10:01Z.", calls.Until(OutsideSite.SimBrief, pressed: true)!.Words);
    }

    /// <summary>A turn nothing was sent with is given back whole, once, and only while it is the latest. Two real presses stay 2 minutes apart.</summary>
    [Fact]
    public void An_unused_turn_is_given_back_once_and_a_used_one_never()
    {
        var calls = Calls();
        Assert.False(calls.Take(OutsideSite.VamsysBooking).No);
        calls.GiveBack(OutsideSite.VamsysBooking);
        Assert.Null(calls.Until(OutsideSite.VamsysBooking));
        // In the file too.
        Assert.False(Calls().Take(OutsideSite.VamsysBooking).No);

        var real = Calls();
        Assert.True(real.Take(OutsideSite.VamsysBooking).No);
        _clock.Advance(TimeSpan.FromMinutes(1));
        // Another program's turn, or one that was refused, is not given back.
        real.GiveBack(OutsideSite.VamsysBooking);
        Assert.Equal(_clock.GetUtcNow().AddMinutes(1), real.Until(OutsideSite.VamsysBooking)!.At);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.False(real.Take(OutsideSite.VamsysBooking).No);
        _clock.Advance(TimeSpan.FromSeconds(1));
        var today = real.Today()[OutsideSite.VamsysBooking];
        real.GiveBack(OutsideSite.VamsysBooking);
        real.GiveBack(OutsideSite.VamsysBooking);
        Assert.Equal(today - 1, real.Today()[OutsideSite.VamsysBooking]);
        // The wait since the last real press is what counts again, and the count of the day is one less.
        Assert.Null(real.Until(OutsideSite.VamsysBooking));
        Assert.False(real.Take(OutsideSite.VamsysBooking).No);
        Assert.Equal(_clock.GetUtcNow().AddMinutes(2), real.Until(OutsideSite.VamsysBooking)!.At);
    }

    public static TheoryData<string> Sites => [.. OutsideSite.All];

    [Theory]
    [MemberData(nameof(Sites))]
    public void Each_service_says_its_three_reasons_apart(string site)
    {
        var (limit, calls) = (OutsideLimits.Of(site), Calls());
        calls.Take(site);
        Assert.Equal(OutsideWhy.Gap, calls.Until(site, pressed: true)!.Why);
        Assert.Matches(@"^wayPoint [a-z]+ [a-zA-Z0-9'. ]+ a moment ago\. It can [a-z ]+ again at \d\d:\d\dZ\.$", calls.Until(site, pressed: true)!.Words);
        _clock.Advance(limit.Gap);
        var count = calls.Until(site, keep: limit.PerHour - 1)!;
        Assert.Equal(OutsideWhy.Count, count.Why);
        Assert.Matches(@"^wayPoint has [a-zA-Z0-9'. ]+ 1 times (this hour|today), which is its own limit\. It can [a-z ]+ again at (11 Jan )?\d\d:00Z\.$", count.Words);
        // The service itself: wayPoint's own count is not named, and the other way round.
        calls.Answered(site, 429, TimeSpan.FromHours(3));
        var refused = calls.Until(site)!;
        Assert.Equal(OutsideWhy.Refused, refused.Why);
        Assert.Matches($@"^{limit.Name} asked wayPoint to wait\. It {(site is OutsideSite.VatsimStatus or OutsideSite.VatsimFeed or OutsideSite.VatsimAtis ? "tries" : "can ask")} again at \d\d:\d\dZ\.$", refused.Words);
        Assert.DoesNotContain("asked wayPoint", count.Words);
    }

    [Fact]
    public void The_days_count_names_the_day_and_the_date_it_is_over()
    {
        var calls = Calls();
        for (var taken = 0; taken < 12; taken++)
        {
            if (taken == 6) _clock.Advance(TimeSpan.FromHours(1));
            calls.Take(OutsideSite.VamsysBooking);
            _clock.Advance(TimeSpan.FromMinutes(2));
        }
        Assert.Equal("wayPoint has pressed Book 12 times today, which is its own limit. It can press again at 11 Jan 00:00Z.", calls.Until(OutsideSite.VamsysBooking)!.Words);
        Assert.Equal("wayPoint has read vAMSYS 0 times this hour, which is its own limit. It can read again at 12:00Z.", calls.Until(OutsideSite.VamsysPage, keep: 60)!.Words);
    }

    private HttpClient Through(Server server, OutsideCalls calls) => new(new OutsideHandler(calls, _clock, server));

    [Fact]
    public async Task VATSIMs_data_says_whose_limit_it_is()
    {
        var calls = Calls();
        var status = HttpStatusCode.OK;
        var server = new Server(r => r.RequestUri!.Host == "status.vatsim.net" ? Says(HttpStatusCode.OK, """{"data":{"v3":["https://data.vatsim.net/v3/vatsim-data.json"]}}""") : Says(status));
        var source = Plugins.VatsimPlugged.Over(Through(server, calls), _clock, calls.Sites);
        async Task<NetworkRead<HistoryFilings>.NoAnswer> Read() =>
            Assert.IsType<NetworkRead<HistoryFilings>.NoAnswer>(await source.ReadHistoryFilingsAsync(WayPoint.Core.Setup.MemberId.Parse("9000001")!, default));
        status = HttpStatusCode.ServiceUnavailable;
        var refused = await Read();
        Assert.Equal((NoAnswerReason.Refused, "VATSIM asked wayPoint to wait. It can ask again at 10:01Z."), (refused.Why, refused.Held?.Words));
        Assert.Equal("VATSIM asked wayPoint to wait. It can ask again at 10:01Z.", (await Read()).Held?.Words);
        _clock.Advance(TimeSpan.FromMinutes(2));
        for (var i = 1; i < 300; i++)
        {
            calls.Take(OutsideSite.VatsimMember);
            _clock.Advance(TimeSpan.FromSeconds(1));
        }
        var own = await Read();
        Assert.Equal((NoAnswerReason.Refused, OutsideWhy.Count, "wayPoint has read VATSIM 300 times this hour, which is its own limit. It can read again at 11:00Z."), (own.Why, own.Held!.Why, own.Held.Words));
        Assert.Equal(1, server.Asked);
    }

    [Fact]
    public async Task Flightradar24s_answer_says_whose_limit_it_is()
    {
        var calls = Calls();
        var server = new Server(_ => Says(HttpStatusCode.TooManyRequests, after: TimeSpan.FromMinutes(7)));
        var source = RealSources.Keyed(Through(server, calls), _clock);
        var key = WayPoint.Core.Plugins.SecretKey.Parse("tok-abcdefghijklmnop-WXYZ")!;
        for (var i = 0; i < 2; i++)
        {
            var no = Assert.IsType<WayPoint.Core.RealWorld.RealRead<WayPoint.Core.RealWorld.CreditUsage>.NoAnswer>(await source.UsageAsync(key, default));
            Assert.Equal((WayPoint.Core.RealWorld.RealReason.RateLimited, "Flightradar24 asked wayPoint to wait. It can ask again at 10:07Z."), (no.Why, no.Held?.Words));
        }
        Assert.Equal(1, server.Asked);
    }

    [Theory]
    [InlineData(429)]
    [InlineData(403)]
    [InlineData(503)]
    public void Told_to_slow_down_it_stays_away_longer_each_time_until_an_answer_comes(int status)
    {
        var calls = Calls();
        foreach (var minutes in new[] { 1, 2, 4, 8, 16, 32, 60, 60 })
        {
            calls.Answered(OutsideSite.VatsimMember, status);
            Assert.Equal(_clock.GetUtcNow().AddMinutes(minutes), Calls().Take(OutsideSite.VatsimMember).Until);
            _clock.Advance(TimeSpan.FromMinutes(minutes));
            calls = Calls();
            Assert.Null(calls.Until(OutsideSite.VatsimMember));
        }
        calls.Answered(OutsideSite.VatsimMember, status, TimeSpan.FromMinutes(25));
        Assert.Equal(_clock.GetUtcNow().AddMinutes(25), calls.Until(OutsideSite.VatsimMember)?.At);
        // A robot check answers 403, and the page after it 200.
        calls.Answered(OutsideSite.VatsimMember, 200);
        Assert.Null(calls.Until(OutsideSite.VatsimMember));
        calls.Answered(OutsideSite.VatsimMember, status);
        Assert.Equal(_clock.GetUtcNow().AddMinutes(1), calls.Until(OutsideSite.VatsimMember)?.At);
    }

    [Fact]
    public void A_broken_file_and_a_clock_set_back_hold_nothing()
    {
        File.WriteAllText(Path.Combine(_folder.Path, OutsideCalls.FileName), "{");
        var calls = Calls();
        Assert.Equal(default, calls.Take(OutsideSite.VamsysBooking));
        _clock.Advance(TimeSpan.FromMinutes(3));
        calls.Answered(OutsideSite.VamsysBooking, 429, TimeSpan.FromHours(1));
        var early = new ManualClock();
        early.SetWall(_clock.GetUtcNow().AddDays(-2));
        Assert.Equal(default, new OutsideCalls(Path.Combine(_folder.Path, OutsideCalls.FileName), early, _ => { }, OutsideLimits.Sites).Take(OutsideSite.VamsysBooking));
    }

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Asked, Together, Most;
        public TaskCompletionSource? Held;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked++;
            Most = Math.Max(Most, Interlocked.Increment(ref Together));
            if (Held is { } held) await held.Task.WaitAsync(ct);
            Interlocked.Decrement(ref Together);
            return answer(request);
        }
    }

    private static HttpResponseMessage Says(HttpStatusCode status, string body = "{}", TimeSpan? after = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
        if (after is { } wait) response.Headers.RetryAfter = new(wait);
        return response;
    }

    [Fact]
    public async Task A_refused_read_asks_no_more_and_says_from_when_it_may()
    {
        var server = new Server(_ => Says(HttpStatusCode.TooManyRequests, after: TimeSpan.FromMinutes(40)));
        var source = SimBriefPlugged.Over(new HttpClient(new OutsideHandler(Calls(), _clock, server)), "test");
        var id = WayPoint.Core.Setup.PlannerId.Parse("example-pilot")!;
        Assert.Equal("No answer from SimBrief.", (await source.ReadLatestAsync(id, default)).Problem(source.Planner));
        for (var i = 0; i < 3; i++)
            Assert.Equal("SimBrief asked wayPoint to wait. It can ask again at 10:40Z.", (await source.ReadLatestAsync(id, default)).Problem(source.Planner));
        Assert.Equal(1, server.Asked);
    }

    [Fact]
    public async Task One_call_at_a_time_and_none_to_an_address_that_is_not_a_services()
    {
        var server = new Server(_ => Says(HttpStatusCode.OK)) { Held = new() };
        using var http = new HttpClient(new OutsideHandler(Calls(), TimeProvider.System, server));
        var both = new[] { http.GetAsync("https://api.vatsim.net/v2/a"), http.GetAsync("https://api.vatsim.net/v2/b") };
        await Task.Delay(100);
        Assert.Equal(1, server.Asked);
        server.Held.SetResult();
        await Task.WhenAll(both);
        Assert.Equal((2, 1), (server.Asked, server.Most));
        await Assert.ThrowsAsync<OutsideLimitException>(() => http.GetAsync("https://elsewhere.example/"));
        // The PC's own programs are not outside.
        for (var i = 0; i < 400; i++) (await http.GetAsync("http://127.0.0.1:1/status")).Dispose();
        Assert.Equal(402, server.Asked);
    }

    private const string Ops = "ExampleOps", OpsCall = "https://" + ExampleAir.Host + "/place";

    /// <summary>The invented airline with a gap of 4 seconds: one wait is waited out, two are more than the gate waits.</summary>
    private OutsideCalls OpsCalls()
    {
        var air = new ExampleAir().Manifest;
        return new(null, _clock, _ => { }, new([air with { Sites = [air.Sites[0] with { Gap = TimeSpan.FromSeconds(4) }] }]));
    }

    [Fact]
    public async Task A_call_given_up_while_it_waits_is_no_turn()
    {
        var (server, calls) = (new Server(_ => Says(HttpStatusCode.OK)), OpsCalls());
        using var http = Through(server, calls);
        (await http.GetAsync(OpsCall)).Dispose();
        using var stop = new CancellationTokenSource();
        var given = http.GetAsync(OpsCall, stop.Token);
        Assert.Equal(2, calls.Today()[Ops]);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => given);
        var next = http.GetAsync(OpsCall);
        Assert.False(next.IsCompleted, "Neither refused nor sent before the gap after the first call is over.");
        _clock.Advance(TimeSpan.FromSeconds(4));
        (await next).Dispose();
        Assert.Equal((2, 2), (server.Asked, calls.Today()[Ops]));
    }

    [Fact]
    public async Task A_call_given_up_once_it_was_sent_keeps_its_turn()
    {
        var (server, calls) = (new Server(_ => Says(HttpStatusCode.OK)) { Held = new() }, OpsCalls());
        using var http = Through(server, calls);
        using var stop = new CancellationTokenSource();
        var sent = http.GetAsync(OpsCall, stop.Token);
        Assert.Equal(1, server.Asked);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sent);
        Assert.Equal((1, TimeSpan.FromSeconds(4)), (calls.Today()[Ops], calls.Take(Ops).Wait));
    }

    /// <summary>A page at the same site takes its turn without waiting for the calls.</summary>
    [Fact]
    public async Task A_call_given_up_gives_back_no_turn_another_took_meanwhile()
    {
        var (server, calls) = (new Server(_ => Says(HttpStatusCode.OK)), OpsCalls());
        using var http = Through(server, calls);
        (await http.GetAsync(OpsCall)).Dispose();
        using var stop = new CancellationTokenSource();
        var given = http.GetAsync(OpsCall, stop.Token);
        _clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(TimeSpan.FromSeconds(5), calls.Take(Ops).Wait);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => given);
        Assert.Equal((1, 3), (server.Asked, calls.Today()[Ops]));
        Assert.Equal(_clock.GetUtcNow().AddSeconds(9), calls.Until(Ops)!.At);
    }

    [Fact]
    public async Task VATSIMs_feed_is_never_asked_faster_than_every_15_seconds()
    {
        var feed = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim", "feed-none.json"));
        var server = new Server(r => Says(HttpStatusCode.OK, r.RequestUri!.Host == "status.vatsim.net"
            ? """{"data":{"v3":["https://data.vatsim.net/v3/vatsim-data.json"]}}""" : feed));
        var source = Plugins.VatsimPlugged.Over(new HttpClient(new OutsideHandler(Calls(), _clock, server)), _clock);
        for (var second = 0; second < 60; second++)
        {
            Assert.IsType<NetworkRead<NetworkFeed>.Got>(await source.ReadFeedAsync(null, default));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }
        // The feed's address once, then the feed at 0, 15, 30 and 45.
        Assert.Equal(5, server.Asked);
    }

    /// <summary>An evening of eight hours with four flights, far more than a normal one: nothing is held back.</summary>
    [Fact]
    public void A_long_evening_meets_no_limit()
    {
        var calls = Calls();
        var counts = new Dictionary<string, int>();
        void Take(string site, int times = 1)
        {
            for (var i = 0; i < times; i++)
            {
                Assert.False(calls.Take(site).No, $"{site} after {counts.GetValueOrDefault(site)}");
                counts[site] = counts.GetValueOrDefault(site) + 1;
                // A gap that is waited out.
                if (times > 1) _clock.Advance(OutsideLimits.Of(site).Gap);
            }
        }
        for (var flight = 0; flight < 4; flight++)
        {
            // Fly: the events, SimBrief's list, a look at the latest plan, vAMSYS's flights, a fleet and 10 event pages.
            Take(OutsideSite.VatsimEvents);
            Take(OutsideSite.SimBrief, 2);
            Take(OutsideSite.VamsysPage, 13);
            // Dispatch: the pages, one press, the plan by its id and the latest, and the filing.
            Take(OutsideSite.VamsysPage, 2);
            Take(OutsideSite.VamsysBooking);
            Take(OutsideSite.SimBriefPage, 2);
            Take(OutsideSite.SimBrief, 3);
            Take(OutsideSite.VatsimPage, 2);
            for (var second = 0; second < 2 * 3600; second += 15)
            {
                Take(OutsideSite.VatsimFeed);
                Take(OutsideSite.VatsimAtis);
                // The pilot's filings every 30 seconds for a whole hour of waiting.
                if (second < 3600 && second % 30 == 0) Take(OutsideSite.VatsimMember);
                _clock.Advance(TimeSpan.FromSeconds(15));
            }
        }
        // The whole history once: its statistics, the filings and 60 pages.
        Take(OutsideSite.VatsimMember, 62);
    }

    [Fact]
    public async Task A_page_waits_for_its_turn_and_past_the_limit_none_opens()
    {
        var (calls, pages) = (Calls(), new ScriptedPages());
        var gated = new OutsidePages(pages, calls, _clock);
        var rules = new PageRules(SimBriefAddress.Origins);
        PageRequest Request(string address) => new("A page", new Uri(address), rules, "");
        var ends = new List<PageEnd>();
        gated.Open(Request("https://dispatch.simbrief.com/options/custom"), ends.Add);
        // SimBrief's planning page and the airline's site are counted apart.
        var second = gated.Open(Request("https://dispatch.simbrief.com/options/custom"), ends.Add);
        second.Front();
        second.Name("Another name");
        Assert.Single(pages.Windows);
        Assert.Null(await second.AskAsync("{}", acts: false));
        _clock.Advance(TimeSpan.FromSeconds(2));
        for (var i = 0; i < 100 && pages.Windows.Count < 2; i++) await Task.Delay(20);
        Assert.Equal(2, pages.Windows.Count);
        await Task.Delay(50);
        Assert.Equal((1, "Another name"), (pages.Window.Fronts, pages.Window.Named));
        // Closed before its turn: it never opens.
        gated.Open(Request("https://dispatch.simbrief.com/options/custom"), ends.Add).Close();
        _clock.Advance(TimeSpan.FromSeconds(10));
        await Task.Delay(50);
        Assert.Equal(2, pages.Windows.Count);
        // The site says to slow down.
        pages.Window.Request.Answered!(429);
        Assert.Equal("SimBrief asked wayPoint to wait. It can ask again at 10:02Z.", gated.Until(new("https://dispatch.simbrief.com/"))!.Words);
        Assert.Empty(ends);
        gated.Open(Request("https://dispatch.simbrief.com/options/custom"), ends.Add);
        Assert.Equal(2, pages.Windows.Count);
        // Held back, not crashed.
        Assert.Equal([PageEnd.Limited], ends);
        Assert.Null(gated.Until(new("https://airline.example/")));
    }

    [Fact]
    public async Task A_start_opened_again_takes_a_turn_and_none_is_given_past_the_limit()
    {
        var (calls, pages) = (Calls(), new ScriptedPages());
        var window = new OutsidePages(pages, calls, _clock).Open(new("A page", new("https://dispatch.simbrief.com/options/custom"), new PageRules(SimBriefAddress.Origins), ""), _ => { });
        window.Again();
        Assert.Equal(1, pages.Window.Agains);
        var counted = calls.Today()[OutsideSite.SimBriefPage];
        // The gap between two pages is waited out here too.
        var turn = pages.Window.Request.Turn!();
        Assert.Equal((false, counted + 1), (turn.IsCompleted, calls.Today()[OutsideSite.SimBriefPage]));
        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.True(await turn.WaitAsync(Support.Hung));
        // Switched off meanwhile, the site's plugin opens nothing.
        calls.MayUse = _ => false;
        Assert.False(await pages.Window.Request.Turn!().WaitAsync(Support.Hung));
        calls.MayUse = _ => true;
        pages.Window.Request.Answered!(429);
        Assert.False(await pages.Window.Request.Turn!());
        Assert.Equal(counted + 1, calls.Today()[OutsideSite.SimBriefPage]);
    }

    [Fact]
    public async Task A_press_while_the_window_waits_for_its_turn_brings_it_to_the_front_when_it_comes()
    {
        var pages = new ScriptedPages();
        using var gate = new OutsidePages(pages, Calls(), _clock);
        IPageWindow Open() => gate.Open(new("A page", new("https://dispatch.simbrief.com/options/custom"), new PageRules(SimBriefAddress.Origins), ""), _ => { });
        Open();
        Open().Again();
        Assert.Single(pages.Windows);
        _clock.Advance(TimeSpan.FromSeconds(2));
        await VPilotHostTests.Until(() => Task.FromResult(pages.Windows.Count == 2 && pages.Window.Fronts == 1));
    }

    [Theory]
    [InlineData(false, 0, 1)]
    [InlineData(true, 1, 0)]
    public async Task A_window_that_only_tells_something_comes_behind_after_its_turn_unless_the_pilot_asked_for_it(bool pressed, int fronts, int behinds)
    {
        var pages = new ScriptedPages();
        using var gate = new OutsidePages(pages, Calls(), _clock);
        IPageWindow Open() => gate.Open(new("A page", new("https://dispatch.simbrief.com/options/custom"), new PageRules(SimBriefAddress.Origins), ""), _ => { });
        Open();
        var window = Open();
        window.ShowBehind();
        if (pressed) window.Front();
        _clock.Advance(TimeSpan.FromSeconds(2));
        await VPilotHostTests.Until(() => Task.FromResult(pages.Windows.Count == 2 && pages.Window.Fronts + pages.Window.Behinds > 0));
        Assert.Equal((fronts, behinds), (pages.Window.Fronts, pages.Window.Behinds));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task An_error_page_is_opened_anew_after_the_gap_unless_the_pilot_has_left_it(bool left, int goes)
    {
        var (pages, start) = (new ScriptedPages { Down = true, Says = _ => new { } }, new Uri("https://dispatch.simbrief.com/options/custom"));
        using var gate = new OutsidePages(pages, Calls(), _clock);
        var window = gate.Open(new("A page", start, new PageRules(SimBriefAddress.Origins), ""), _ => { });
        Assert.True((await window.AskAsync("""{"do":"look"}""", acts: false))!.Down);
        window.Go(start);
        if (left)
        {
            pages.Window.Down = false;
            pages.Window.Load(start);
            Assert.NotNull((await window.AskAsync("""{"do":"look"}""", acts: false))!.Json);
        }
        Assert.Equal(0, pages.Window.Goes);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(goes, pages.Window.Goes);
    }

    private sealed class Told : IBookingJobTold
    {
        public readonly List<BookingStep> Steps = [];
        public void Step(BookingStep step) => Steps.Add(step);
        public Task<DateTimeOffset?> MayPressAsync(BookingValues read) => Task.FromResult<DateTimeOffset?>(null);
        public void NotMade(DateTimeOffset recorded, bool noPart) { }
        public void Booked(string number) { }
        public void NoWindow() { }
        public void At(string icao) { }
    }

    [Fact]
    public void A_booking_past_the_limit_opens_nothing_and_says_when_it_may()
    {
        var (calls, pages, told) = (Calls(), new ScriptedPages(), new Told());
        calls.Answered(OutsideSite.VamsysPage, 429, TimeSpan.FromMinutes(5));
        using var window = new OutsidePages(pages, calls, _clock);
        var airline = WayPoint.Core.Setup.AirlineSite.Parse("airline.example")!;
        new BookingWindow(window, _clock, VamsysPages.At).Book(new("f", BookingSite.For(airline), BookingValues.None, false, told) { ByHand = true });
        Assert.Empty(pages.Windows);
        Assert.Equal((BookingAt.Limited, "vAMSYS asked wayPoint to wait. It can ask again at 10:05Z."), (told.Steps.Single().At, told.Steps.Single().Shown));
    }

    /// <summary>No client and no page is made anywhere but behind the gate.</summary>
    [Fact]
    public void Nothing_in_the_source_goes_round_the_gate()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "WayPoint.slnx")) && !File.Exists(Path.Combine(root, "WayPoint.sln"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no root");
        var files = Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj|node_modules)[\\/]")).ToDictionary(f => Path.GetFileName(f) + "|" + f, File.ReadAllText);
        string[] Where(string pattern) => files.Where(f => Regex.IsMatch(f.Value, pattern)).Select(f => f.Key.Split('|')[0]).Order().ToArray();
        Assert.Equal(["OutsideCalls.cs"], Where(@"new HttpClient\b|HttpClientHandler|SocketsHttpHandler|WebClient\b|WebRequest\b|HttpWebRequest|ClientWebSocket|TcpClient\("));
        // The two browsers: wayPoint's own page on this PC, and the windows.
        Assert.Equal(["DesktopWindow.cs", "WebViewPageHost.cs"], Where(@"\.Navigate\(|\.Source = new Uri"));
        Assert.Equal(["Services.cs"], Where(@"new WebViewPageHost\("));
        var services = files.Single(f => f.Key.StartsWith("Services.cs|")).Value;
        Assert.DoesNotMatch(@"(Window|Checks|new)\(real\b", services);
        Assert.Equal(3, Regex.Count(services, @"Window\(gated,"));
    }
}
