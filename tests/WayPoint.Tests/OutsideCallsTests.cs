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

    private OutsideCalls Calls() => new(Path.Combine(_folder.Path, OutsideCalls.FileName), _clock, _ => { });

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
                Assert.Equal(until, Calls().Until(OutsideSite.SimBrief));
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
        Assert.Equal("wayPoint has asked vAMSYS as often as it may for now. Try again at 10:02Z.",
            OutsideCalls.Words(OutsideSite.VamsysBooking, calls.Until(OutsideSite.VamsysBooking)!.Value));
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
        Assert.Equal(_clock.GetUtcNow().AddMinutes(25), calls.Until(OutsideSite.VatsimMember));
        // A robot check answers 403, and the page after it 200.
        calls.Answered(OutsideSite.VatsimMember, 200);
        Assert.Null(calls.Until(OutsideSite.VatsimMember));
        calls.Answered(OutsideSite.VatsimMember, status);
        Assert.Equal(_clock.GetUtcNow().AddMinutes(1), calls.Until(OutsideSite.VatsimMember));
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
        Assert.Equal(default, new OutsideCalls(Path.Combine(_folder.Path, OutsideCalls.FileName), early, _ => { }).Take(OutsideSite.VamsysBooking));
    }

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Asked, Together, Most;
        public TaskCompletionSource? Held;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked++;
            Most = Math.Max(Most, Interlocked.Increment(ref Together));
            if (Held is { } held) await held.Task;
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
        var source = new SimBriefHttpSource(new HttpClient(new OutsideHandler(Calls(), _clock, server)), "test");
        var id = WayPoint.Core.Setup.SimBriefIdentity.Parse("example-pilot")!;
        Assert.Equal(SimBriefRead.NoAnswer.Message, (await source.ReadLatestAsync(id, default)).Problem);
        for (var i = 0; i < 3; i++)
            Assert.Equal("wayPoint has asked SimBrief as often as it may for now. Try again at 10:40Z.", (await source.ReadLatestAsync(id, default)).Problem);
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

    [Fact]
    public async Task VATSIMs_feed_is_never_asked_faster_than_every_15_seconds()
    {
        var feed = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim", "feed-none.json"));
        var server = new Server(r => Says(HttpStatusCode.OK, r.RequestUri!.Host == "status.vatsim.net"
            ? """{"data":{"v3":["https://data.vatsim.net/v3/vatsim-data.json"]}}""" : feed));
        var source = new HttpVatsimSource(new HttpClient(new OutsideHandler(Calls(), _clock, server)), "1.0.0", _clock);
        for (var second = 0; second < 60; second++)
        {
            Assert.IsType<VatsimRead<NetworkFeed>.Got>(await source.ReadFeedAsync(default));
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
        var counts = new Dictionary<OutsideSite, int>();
        void Take(OutsideSite site, int times = 1)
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
        var rules = PlanSite.SimBrief.Rules;
        PageRequest Request(string address) => new("A page", new Uri(address), rules, "");
        var ends = new List<PageEnd>();
        gated.Open(Request("https://dispatch.simbrief.com/options/custom"), ends.Add);
        // SimBrief's planning page and the airline's site are counted apart.
        var second = gated.Open(Request("https://dispatch.simbrief.com/options/custom"), ends.Add);
        second.Front();
        Assert.Single(pages.Windows);
        Assert.Null(await second.AskAsync("{}", acts: false));
        _clock.Advance(TimeSpan.FromSeconds(2));
        for (var i = 0; i < 100 && pages.Windows.Count < 2; i++) await Task.Delay(20);
        Assert.Equal(2, pages.Windows.Count);
        await Task.Delay(50);
        Assert.Equal(1, pages.Window.Fronts);
        // Closed before its turn: it never opens.
        gated.Open(Request("https://dispatch.simbrief.com/options/custom"), ends.Add).Close();
        _clock.Advance(TimeSpan.FromSeconds(10));
        await Task.Delay(50);
        Assert.Equal(2, pages.Windows.Count);
        // The site says to slow down.
        pages.Window.Request.Answered!(429);
        Assert.Equal("wayPoint has asked SimBrief as often as it may for now. Try again at 10:02Z.", gated.Until(new("https://dispatch.simbrief.com/"))!.Value.Words);
        Assert.Empty(ends);
        gated.Open(Request("https://dispatch.simbrief.com/options/custom"), ends.Add);
        Assert.Equal(2, pages.Windows.Count);
        Assert.Single(ends);
        Assert.Null(gated.Until(new("https://airline.example/")));
    }

    private sealed class Told : IBookingJobTold
    {
        public readonly List<BookingStep> Steps = [];
        public void Step(BookingStep step) => Steps.Add(step);
        public Task<bool> MayPressAsync(BookingValues read) => Task.FromResult(false);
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
        new BookingWindow(window, _clock, s => s).Book(new("f", BookingSite.For(airline), BookingValues.None, false, told) { ByHand = true });
        Assert.Empty(pages.Windows);
        Assert.Equal((BookingAt.Limited, "wayPoint has asked vAMSYS as often as it may for now. Try again at 10:05Z."), (told.Steps.Single().At, told.Steps.Single().Shown));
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
