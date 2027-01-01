using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Events;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;

namespace WayPoint.Tests;

/// <summary>The reading through the program, with windows that only record what was opened.</summary>
public sealed class AirlineListsRoutesTests
{
    private static async Task<(Host Host, ScriptedPages Pages)> WithAirline()
    {
        var pages = new ScriptedPages();
        var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true, windows: pages.Clock);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await pages.ForgetChecks(host);
        return (host, pages);
    }

    private static async Task Read(Host host)
    {
        var (status, _) = await host.Post("/api/airline/read", new { again = false });
        Assert.Equal(HttpStatusCode.Accepted, status);
    }

    [Fact]
    public async Task A_check_or_a_sign_in_while_reading_opens_no_second_window()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        await Read(host);
        await host.Ok("/api/sessions/check");
        await host.Command((_, _) => true);
        Assert.Single(pages.Windows, w => w.Request.Title.Contains("vAMSYS"));
        await host.Post("/api/sessions/vamsys/sign-in", new { });
        await host.Command((_, _) => true);
        // One window per site: the check opens none, and a sign-in takes the place of the reading.
        Assert.Single(pages.Windows, w => w.Request.Title.Contains("vAMSYS") && !w.Closed);
    }

    [Fact]
    public async Task Dispatch_waits_for_the_reading_under_way_and_none_begins_while_a_flight_is_open()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        await Read(host);
        var pressed = await host.Ok("/api/flights", new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        });
        Assert.True(pressed.GetProperty("found").GetProperty("starts").GetBoolean());
        Assert.False(Assert.Single(pages.Windows).Closed);
        pages.Says = ScriptedPages.EmptyList;
        await Until(pages, async () => (await host.State()).TryGetProperty("flight", out var flight) && flight.ValueKind == JsonValueKind.Object);
        Assert.True(pages.Windows[0].Closed);
        Assert.Equal((HttpStatusCode.Conflict, "flight-open", "vAMSYS is read again after this flight."), await Refused(host, "/api/airline/read"));
    }

    private static IReadOnlyList<ScriptedWindow> EventWindows(ScriptedPages pages) =>
        pages.Windows.Where(w => w.Request.Start.AbsolutePath == VamsysPages.Events).ToList();

    /// <summary>A page of the airline's site, for a look at its flights as for one at its events: one flight, and no event.</summary>
    private static object Page(Uri address) => Page(address, false);
    private static object Page(Uri address, bool signIn, bool robot = false, bool listRead = true, object? notices = null) => new
    {
        ready = true, origin = 1, path = address.AbsolutePath, signIn, robot, listRead, more = false, pageSize = false, mark = "1", notices,
        rows = new[]
        {
            new { to = "XEXB", from = "XEXA", flight = "XMP12", @operator = "Example Air", types = "XTWN", departs = "10:05", arrives = "12:05", duration = "2:00", days = "Daily", zones = new[] { "UTC" } },
        }.Where(_ => notices is null),
        from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(), chosen = (string?)null, choices = (int?)null,
        cards = Array.Empty<object>(), lines = new[] { "Events" },
    };

    /// <summary>The windows look only in here. A rule that ends by itself after a minute has not ended when this gives up.</summary>
    private static async Task Until(ScriptedPages pages, Func<Task<bool>> seen) =>
        Assert.True(await pages.Clock.Until(seen, 30), "It did not come in 30 seconds.");

    private static async Task<string> EventsAre(Host host) =>
        (await host.Http.GetFromJsonAsync<JsonElement>("/api/events")).GetProperty("airline").GetProperty("at").GetString()!;

    private static async Task<(HttpStatusCode, string)> Press(Host host, bool again = true)
    {
        var (status, body) = await host.Post("/api/airline/events/read", new { again });
        return (status, body.TryGetProperty("at", out var at) ? at.GetString()! : body.Code());
    }

    private static async Task ReadAgain(Host host) =>
        Assert.Equal(HttpStatusCode.Accepted, (await host.Post("/api/airline/read", new { again = true })).Item1);

    [Fact]
    public async Task Signed_out_for_the_flights_is_said_of_the_events_and_signing_in_there_reads_both()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        var signedOut = true;
        pages.Says = a => Page(a, signedOut);
        await Read(host);
        var flights = pages.Window;
        // Opened while the flights are read, and looked at again once they wait in a window that nobody sees.
        Assert.Equal((HttpStatusCode.Accepted, "reading"), await Press(host, again: false));
        await Until(pages, async () => await EventsAre(host) == "signedOut");
        Assert.Equal((HttpStatusCode.Accepted, "signedOut"), await Press(host));
        Assert.Equal((0, false), (flights.Fronts, flights.Closed));
        Assert.Empty(EventWindows(pages));
        // Sign in: that same window, and everything goes on from there.
        await host.Ok("/api/sessions/vamsys/sign-in");
        Assert.Equal((1, 1), (flights.Fronts, flights.Agains));
        signedOut = false;
        await Until(pages, async () => await EventsAre(host) == "ready");
        Assert.Single(EventWindows(pages));
        Assert.Equal(2, pages.Windows.Count);
    }

    [Fact]
    public async Task A_robot_check_for_the_flights_is_said_of_the_events()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Says = a => Page(a, false, robot: true);
        await Read(host);
        await Press(host, again: false);
        await Until(pages, async () => await EventsAre(host) == "robotCheck");
        Assert.Equal((HttpStatusCode.Accepted, "robotCheck"), await Press(host));
        await host.Post("/api/airline/show", new { });
        Assert.Equal((1, false), (pages.Window.Fronts, pages.Window.Closed));
    }

    [Fact]
    public async Task Notices_to_read_end_the_reading_and_the_pilots_press_shows_them_in_one_window()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Says = a => Page(a, false, listRead: false, notices: new { said = true, listed = true, unread = 3 });
        await Read(host);
        await Press(host, again: false);
        await Until(pages, async () => await EventsAre(host) == "noticesFirst");
        Assert.True(pages.Window.Closed);
        Assert.Equal(HttpStatusCode.Accepted, (await host.Post("/api/airline/notices", new { })).Item1);
        await host.Command((_, _) => true);
        Assert.Equal((1, false, "NOTAMs at vAMSYS · wayPoint"), (pages.Window.Fronts, pages.Window.Closed, pages.Window.Request.Title));
        Assert.Equal(1, pages.Windows.Count(w => !w.Closed));
    }

    [Fact]
    public async Task A_flights_page_that_can_not_be_read_is_replaced_only_once_the_pilot_put_it_away()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Says = a => Page(a, false, listRead: false);
        await Read(host);
        var shown = pages.Window;
        await Press(host, again: false);
        await Until(pages, async () => await EventsAre(host) == "unreadable");
        Assert.Equal("window-open", (await Refused(host)).Item2);
        Assert.Equal((0, 1, false), (shown.Fronts, shown.Behinds, shown.Closed));
        shown.Request.Hidden!();
        Assert.Equal((HttpStatusCode.Accepted, "reading"), await Press(host));
        Assert.True(shown.Closed);
        Assert.Single(EventWindows(pages));
    }

    [Fact]
    public async Task The_events_are_read_once_after_the_flights_and_again_only_for_a_press()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Says = Page;
        await Read(host);
        // By itself, with no panel open.
        await Until(pages, () => Task.FromResult(EventWindows(pages).Count == 1));
        await Until(pages, async () => await EventsAre(host) == "ready");
        // Held: read with the flights once more, they are not read again. The panel opened meanwhile says what is held.
        await ReadAgain(host);
        Assert.Equal((HttpStatusCode.Accepted, "ready"), await Press(host, again: false));
        await Until(pages, () => Task.FromResult(pages.Windows.All(w => w.Closed)));
        await host.Command((_, _) => true);
        Assert.Single(EventWindows(pages));
        // Pressed while the flights are read: they are, after them.
        await ReadAgain(host);
        Assert.Equal((HttpStatusCode.Accepted, "reading"), await Press(host));
        await Until(pages, () => Task.FromResult(EventWindows(pages).Count == 2));
        Assert.Single(pages.Windows, w => !w.Closed);
        // A press cut short by the flights is kept.
        await ReadAgain(host);
        Assert.True(EventWindows(pages)[1].Closed);
        await Until(pages, () => Task.FromResult(EventWindows(pages).Count == 3));
        await Until(pages, async () => await EventsAre(host) == "ready");
    }

    [Theory]
    [InlineData(PageEnd.NotAvailable, "noWindow")]
    [InlineData(PageEnd.Crashed, "noAnswer")]
    public async Task A_failed_reading_of_the_flights_is_said_of_the_events_that_were_to_follow(PageEnd end, string said)
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        await Read(host);
        await Press(host, again: false);
        pages.Window.Ended(end);
        await host.Command((_, _) => true);
        await host.Command((_, _) => true);
        Assert.Equal(said, await EventsAre(host));
        // Nothing of it is left for the next reading of the flights.
        await ReadAgain(host);
        Assert.Equal(said, await EventsAre(host));
        Assert.Empty(EventWindows(pages));
    }

    private static async Task<ScriptedWindow> Aircraft(Host host, ScriptedPages pages)
    {
        var lists = await host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists");
        var row = lists.GetProperty("flights")[0];
        var (status, _) = await host.Post("/api/airline/aircraft", new
        {
            to = row.GetProperty("to").GetString(), callsign = row.GetProperty("callsign").GetString(), departs = row.GetProperty("departs").GetString(), version = lists.GetProperty("version").GetString(),
        });
        Assert.Equal(HttpStatusCode.Accepted, status);
        return pages.Window;
    }

    /// <summary>The flights are read, and the aircraft of one are asked for while the events are being read.</summary>
    private static async Task<ScriptedWindow> CutOffByAircraft(Host host, ScriptedPages pages, OutsideCalls? counted = null)
    {
        pages.Says = Page;
        await Read(host);
        await Until(pages, () => Task.FromResult(EventWindows(pages).Count == 1));
        pages.Counted = counted;
        var aircraft = await Aircraft(host, pages);
        Assert.True(Assert.Single(EventWindows(pages)).Closed);
        return aircraft;
    }

    [Fact]
    public async Task Aircraft_that_can_not_be_read_do_not_take_the_events_with_them()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        var aircraft = await CutOffByAircraft(host, pages);
        aircraft.Ended(PageEnd.Crashed);
        await Until(pages, async () => await EventsAre(host) == "ready");
        Assert.Equal(2, EventWindows(pages).Count);
        var lists = await host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists");
        Assert.Equal(("ready", "noAnswer"), (lists.GetProperty("at").GetString(), lists.GetProperty("fleet").GetProperty("at").GetString()));
    }

    /// <summary>The window the pilot books in is the one a booking has.</summary>
    [Fact]
    public async Task The_window_of_the_events_goes_before_the_one_for_booking_opens()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        Assert.Equal((HttpStatusCode.Accepted, "reading"), await Press(host));
        Assert.False(Assert.Single(EventWindows(pages)).Closed);
        await host.Ok("/api/airline/open");
        Assert.True(Assert.Single(EventWindows(pages)).Closed);
        Assert.Single(pages.Windows, w => !w.Closed);
    }

    /// <summary>A3-R1: the aircraft take the last turn that is not a booking's.</summary>
    [Fact]
    public async Task After_aircraft_that_can_not_be_read_the_events_keep_their_own_limit()
    {
        var clock = new ManualClock();
        var calls = new OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        for (var i = 0; i < 49; i++)
        {
            calls.Take(OutsideSite.VamsysPage);
            clock.Advance(TimeSpan.FromSeconds(2));
        }
        var (host, pages) = await WithAirline();
        await using var _ = host;
        var aircraft = await CutOffByAircraft(host, pages, calls);
        aircraft.Ended(PageEnd.Crashed);
        await Until(pages, async () => await EventsAre(host) == "limited");
        var events = (await host.Http.GetFromJsonAsync<JsonElement>("/api/events")).GetProperty("airline");
        Assert.Equal("wayPoint has read vAMSYS 50 times this hour, which is its own limit. It can read again at 11:00Z.", events.GetProperty("limit").GetString());
        Assert.True(events.GetProperty("limitSeconds").GetInt32() > 0);
        Assert.Single(EventWindows(pages));
        Assert.Equal(50, calls.Today()[OutsideSite.VamsysPage]);
    }

    /// <summary>A3-R2: the flights held from before serve the pilot's pick, but their last reading failed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Events_are_not_read_after_the_aircraft_while_the_flights_failed(bool aircraftRead)
    {
        const string form = "/phoenix/flight-center/dispatch/1/1";
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Says = a => a.AbsolutePath != form ? Page(a) : new
        {
            ready = true, origin = 1, path = form, signIn = false, robot = false, listRead = false, more = false, pageSize = false, mark = "1", rows = Array.Empty<object>(),
            from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = new[] { "X-EXMP | Example type" },
        };
        await Read(host);
        await Until(pages, async () => await EventsAre(host) == "ready");
        await ReadAgain(host);
        pages.Window.Ended(PageEnd.NotAvailable);
        await host.Command((_, _) => true);
        await host.Command((_, _) => true);
        // The minute after a failed reading is over: only the flights' own state is left to hold the events back.
        pages.Clock.Advance(TimeSpan.FromMinutes(2));

        var aircraft = await Aircraft(host, pages);
        Assert.Equal((HttpStatusCode.Accepted, "reading"), await Press(host));
        if (aircraftRead) aircraft.Load(new Uri(aircraft.Address, form));
        else aircraft.Ended(PageEnd.Crashed);
        var said = aircraftRead ? "ready" : "noAnswer";
        await Until(pages, async () => (await host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("fleet").GetProperty("at").GetString() == said);
        await Until(pages, async () => await EventsAre(host) != "reading");
        Assert.Equal("noWindow", await EventsAre(host));
        Assert.Single(EventWindows(pages));
    }

    [Fact]
    public async Task Signing_in_ends_the_minute_after_signed_out()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        var signedOut = true;
        pages.Says = a => Page(a, signedOut);
        await Press(host);
        await Until(pages, async () => await EventsAre(host) == "signedOut");
        Assert.Equal("too-early", (await Refused(host)).Item2);
        await host.Ok("/api/sessions/vamsys/sign-in");
        signedOut = false;
        var signIn = pages.Window;
        Assert.Equal("window-open", (await Press(host, again: false)).Item2);
        (signIn.Says, signIn.Routes) = (null, "XEXA");
        await Until(pages, async () => await Press(host, again: false) == (HttpStatusCode.Accepted, "reading"));
        Assert.Equal(2, EventWindows(pages).Count);
    }

    private static async Task<(HttpStatusCode, string, string)> Refused(Host host, string path = "/api/airline/events/read")
    {
        var (status, body) = await host.Post(path, new { again = true });
        return (status, body.Code(), body.GetProperty("error").GetProperty("message").GetString()!);
    }

    [Fact]
    public async Task Events_are_read_without_the_flights_and_many_calls_open_one_window()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        for (var i = 0; i < 20; i++)
        {
            // Nothing the caller names reaches an address.
            var (status, body) = await host.Post("/api/airline/events/read", new { again = true, url = "https://evil.example/", host = "evil.example", airline = "evil.example" });
            Assert.Equal((HttpStatusCode.Accepted, "reading"), (status, body.GetProperty("at").GetString()));
        }
        // The invented pages stand in for the airline's site.
        var start = Assert.Single(pages.Windows).Request.Start;
        Assert.Equal((true, VamsysPages.Events, ""), (start.IsLoopback, start.AbsolutePath, start.Query));
        Assert.Equal(0, pages.Window.Fronts);
        var view = await host.Http.GetFromJsonAsync<JsonElement>("/api/events");
        Assert.Equal("reading", view.GetProperty("airline").GetProperty("at").GetString());
        // Another airline: its events are not the first one's.
        await host.Setup("airline", new { value = "other.example" });
        await host.Command((_, _) => true);
        Assert.True(pages.Window.Closed);
        Assert.Equal("none", (await host.Http.GetFromJsonAsync<JsonElement>("/api/events")).GetProperty("airline").GetProperty("at").GetString());
    }

    [Fact]
    public async Task Events_wait_for_a_flights_read_under_way_and_open_no_second_window()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        await Read(host);
        var (status, body) = await host.Post("/api/airline/events/read", new { again = false });
        Assert.Equal((HttpStatusCode.Accepted, "reading"), (status, body.GetProperty("at").GetString()));
        Assert.False(Assert.Single(pages.Windows).Closed);
    }

    [Fact]
    public async Task Events_never_close_a_window_the_pilot_uses()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Says = Page;
        var open = (HttpStatusCode.Conflict, "window-open", "The vAMSYS window is open. Close it, then press again.");
        await host.Post("/api/sessions/vamsys/sign-in", new { });
        Assert.Equal(open, await Refused(host));
        Assert.False(Assert.Single(pages.Windows).Closed);
        // The airline's choice, in the window of the flights.
        await host.Post("/api/airline/choose", new { });
        Assert.Equal((HttpStatusCode.Accepted, "reading"), await Press(host));
        await Until(pages, async () => await EventsAre(host) == "chooseAirline");
        Assert.Equal((HttpStatusCode.Accepted, "chooseAirline"), await Press(host));
        Assert.False(pages.Window.Closed);
        await host.Ok("/api/airline/open");
        Assert.Equal(open, await Refused(host));
        Assert.Equal(open, await Refused(host, "/api/airline/read"));
        Assert.False(pages.Window.Closed);
        Assert.Empty(EventWindows(pages));
    }

    [Fact]
    public async Task Events_are_refused_while_a_flight_is_open_past_the_limit_and_with_the_switch_off()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Limit = new(OutsideWhy.Count, pages.Clock.GetUtcNow().AddHours(1), TimeSpan.FromHours(1), "Invented limit.");
        Assert.Equal((HttpStatusCode.Conflict, "too-early", "Invented limit."), await Refused(host));
        var limited = (await host.Http.GetFromJsonAsync<JsonElement>("/api/events")).GetProperty("airline");
        Assert.Equal("Invented limit.", limited.GetProperty("limit").GetString());
        Assert.InRange(limited.GetProperty("limitSeconds").GetInt32(), 3500, 3600);
        pages.Limit = null;
        await host.Dispatched(new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        });
        Assert.Equal((HttpStatusCode.Conflict, "flight-open", "vAMSYS is read again after this flight."), await Refused(host));
        Assert.Empty(EventWindows(pages));

        var (off, others) = await WithAirline();
        await using var __ = off;
        await off.Post("/api/airline/events/read", new { again = true });
        await off.Setup("airline/window", new { on = false });
        Assert.True(Assert.Single(EventWindows(others)).Closed);
        Assert.Equal("setup-needed", (await Refused(off)).Item2);
        Assert.Single(EventWindows(others));
    }

    private sealed class CountedEvents(OutsideCalls calls) : INetworkEventsSource
    {
        public int Asked;
        public bool Silent;
        /// <summary>The site takes until then to answer.</summary>
        public Task Slow = Task.CompletedTask;

        public async Task<NetworkRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct)
        {
            if (calls.Take(OutsideSite.VatsimEvents).No) return new NetworkRead<NetworkEventsRead>.NoAnswer(NoAnswerReason.Refused);
            Asked++;
            await Slow.WaitAsync(ct);
            return Silent ? new NetworkRead<NetworkEventsRead>.NoAnswer(NoAnswerReason.Timeout)
                : new NetworkRead<NetworkEventsRead>.Got(new([], DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);
        }
    }

    [Fact]
    public async Task A_page_that_goes_away_does_not_end_the_reading_of_VATSIMs_events()
    {
        var calls = new OutsideCalls(null, new ManualClock(), _ => { }, OutsideLimits.Sites);
        var answer = new TaskCompletionSource();
        var pages = new ScriptedPages();
        var source = new CountedEvents(calls) { Slow = answer.Task };
        await using var host = await Host.Start(new PumpedSource(), pages: pages, events: source, outside: calls);
        using var page = new CancellationTokenSource();
        var first = host.Http.GetAsync("/api/events", page.Token);
        await Until(pages, () => Task.FromResult(source.Asked == 1));
        page.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        // The program learns that the page is gone.
        await Task.Delay(500);
        answer.SetResult();
        var view = await host.Http.GetFromJsonAsync<JsonElement>("/api/events");
        Assert.Equal(("ready", 1), (view.GetProperty("networkAt").GetString(), source.Asked));
    }

    [Fact]
    public async Task A_press_reads_VATSIMs_events_until_wayPoints_own_limit_and_then_says_from_when()
    {
        var clock = new ManualClock();
        var calls = new OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        var source = new CountedEvents(calls);
        await using var host = await Host.Start(new PumpedSource(), pages: new ScriptedPages(), events: source, outside: calls);
        // The page asks as often as it likes.
        for (var i = 0; i < 20; i++) await host.Http.GetAsync("/api/events");
        Assert.Equal(1, source.Asked);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("ready", (await host.Ok("/api/events/read")).GetProperty("networkAt").GetString());
        source.Silent = true;
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal((HttpStatusCode.Conflict, "events-not-read", "VATSIM's events were not read."), await Refused(host, "/api/events/read"));
        source.Silent = false;
        clock.Advance(TimeSpan.FromSeconds(1));
        await host.Ok("/api/events/read");
        for (var i = 0; i < 5; i++)
            Assert.Equal((HttpStatusCode.Conflict, "too-early", "wayPoint has read VATSIM's events 4 times this hour, which is its own limit. It can read again at 11:00Z."), await Refused(host, "/api/events/read"));
        Assert.Equal(OutsideLimits.Of(OutsideSite.VatsimEvents).PerHour, source.Asked);
    }

    [Theory]
    [InlineData("/api/airline/events/read")]
    [InlineData("/api/events/read")]
    public async Task The_events_presses_are_the_pages_own_only(string path)
    {
        var pin = Pins.NewPin();
        var pages = new ScriptedPages();
        var calls = new OutsideCalls(null, new ManualClock(), _ => { }, OutsideLimits.Sites);
        var source = new CountedEvents(calls);
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true, pin: pin, events: source, outside: calls);
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin));
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Post("/api/settings/phone", new { on = true });
        await pages.ForgetChecks(host);

        async Task Nothing(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { again = true }) };
            change?.Invoke(request);
            using var response = await client.SendAsync(request);
            Assert.Equal((status, code), (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonElement>()).Code()));
            await host.Command((_, _) => true);
            Assert.Equal((0, 0), (pages.Windows.Count, source.Asked));
        }
        await Nothing(host.Http, HttpStatusCode.Forbidden, "origin-refused", r => r.Headers.Add("Origin", "http://evil.example"));
        await Nothing(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = $"evil.example:{host.Address.Port}");
        using var phone = host.PhoneClient();
        await Nothing(phone, HttpStatusCode.Unauthorized, "locked");
        // With all in order it reads.
        Assert.True((await host.Http.PostAsJsonAsync(path, new { again = true })).IsSuccessStatusCode);
        Assert.Equal(1, pages.Windows.Count + source.Asked);
    }

    /// <summary>K24: with the airline's plugin off its lists and its events say so, with the sentence of Settings, Plugins, and nothing is opened.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_airline_whose_plugin_is_off_says_so_and_keeps_what_was_read(bool stopped)
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Says = Page;
        await Read(host);
        await Until(pages, async () => await EventsAre(host) == "ready");
        var before = await host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists");
        Assert.False(before.TryGetProperty("off", out var _));
        var (windows, plugins) = (pages.Windows.Count, host.Setup.Programs.Plugins);
        var entry = plugins.Single(p => p.Id == "vamsys");
        async Task Off<T>() where T : class, WayPoint.Core.Plugins.Contracts.IContract
        {
            for (var i = 0; i < 3; i++) await new WayPoint.Core.Plugins.Filled<T>(entry, (T)entry.Plugin!).AskAsync<string>((_, _) => throw new InvalidOperationException("example"), default);
        }
        // Another part of it: the lists and the events don't need it.
        await Off<WayPoint.Core.Plugins.Contracts.IJumpseatPage>();
        Assert.NotNull(entry.Trouble);
        Assert.Equal("ready", await EventsAre(host));
        if (stopped) await Off<WayPoint.Core.Plugins.Contracts.IAirlinePages>();
        else entry.Fail("example");
        var words = stopped ? "vAMSYS stopped answering. It is off until wayPoint restarts." : "vAMSYS is not used: example.";
        Assert.Equal(words, entry.Trouble);

        var (status, lists) = await host.Post("/api/airline/read", new { again = true });
        Assert.Equal((HttpStatusCode.Accepted, "notInUse", words, 1), (status, lists.GetProperty("at").GetString(), lists.GetProperty("off").GetString(), lists.GetProperty("flights").GetArrayLength()));
        Assert.Equal(before.GetProperty("readAt").GetString(), lists.GetProperty("readAt").GetString());
        Assert.Equal((HttpStatusCode.Accepted, "notInUse"), await Press(host));
        Assert.Equal(words, (await host.Http.GetFromJsonAsync<JsonElement>("/api/events")).GetProperty("airline").GetProperty("off").GetString());
        var row = lists.GetProperty("flights")[0];
        var (refused, body) = await host.Post("/api/airline/aircraft", new
        {
            to = row.GetProperty("to").GetString(), callsign = row.GetProperty("callsign").GetString(), departs = row.GetProperty("departs").GetString(), version = lists.GetProperty("version").GetString(),
        });
        Assert.Equal((HttpStatusCode.Conflict, "not-in-use", words), (refused, body.Code(), body.GetProperty("error").GetProperty("message").GetString()));
        Assert.Equal((HttpStatusCode.Conflict, "not-in-use", words), await Refused(host, "/api/airline/choose"));
        Assert.Equal(windows, pages.Windows.Count);
    }

    [Fact]
    public async Task Without_an_airline_nothing_is_read()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        var (status, body) = await host.Post("/api/airline/read", new { again = false });
        Assert.Equal((HttpStatusCode.Conflict, "setup-needed"), (status, body.Code()));
        Assert.Empty(pages.Windows);
    }
}
