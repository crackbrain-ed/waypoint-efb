using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Events;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;

namespace WayPoint.Tests;

/// <summary>The reading through the program, with windows that only record what was opened.</summary>
public sealed class AirlineListsRoutesTests
{
    private static async Task<(Host Host, ScriptedPages Pages)> WithAirline()
    {
        var pages = new ScriptedPages();
        var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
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
    public async Task Dispatch_ends_a_reading_and_none_begins_while_a_flight_is_open()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        await Read(host);
        await host.Ok("/api/flights", new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        });
        Assert.True(pages.Windows[0].Closed);
        var (status, body) = await host.Post("/api/airline/read", new { again = true });
        Assert.Equal((HttpStatusCode.Conflict, "flight-open"), (status, body.Code()));
    }

    private static IReadOnlyList<ScriptedWindow> EventWindows(ScriptedPages pages) =>
        pages.Windows.Where(w => w.Request.Start.AbsolutePath == EventsPageScript.ListPath).ToList();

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
        Assert.Equal((true, EventsPageScript.ListPath, ""), (start.IsLoopback, start.AbsolutePath, start.Query));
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
        var open = (HttpStatusCode.Conflict, "window-open", "The vAMSYS window is open. Close it, then press Read again.");
        await host.Post("/api/sessions/vamsys/sign-in", new { });
        Assert.Equal(open, await Refused(host));
        Assert.False(Assert.Single(pages.Windows).Closed);
        // The airline's choice, in the window of the flights.
        await host.Post("/api/airline/choose", new { });
        Assert.Equal(open, await Refused(host));
        Assert.False(pages.Window.Closed);
        await host.Ok("/api/airline/open");
        Assert.Equal(open, await Refused(host));
        Assert.False(pages.Window.Closed);
        Assert.Empty(EventWindows(pages));
    }

    [Fact]
    public async Task Events_are_refused_while_a_flight_is_open_past_the_limit_and_with_the_switch_off()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        pages.Limit = ("wayPoint has asked vAMSYS as often as it may for now. Try again at 11:00Z.", DateTimeOffset.UtcNow.AddHours(1));
        Assert.Equal((HttpStatusCode.Conflict, "events-not-read", pages.Limit.Value.Words), await Refused(host));
        pages.Limit = null;
        await host.Ok("/api/flights", new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        });
        Assert.Equal("flight-open", (await Refused(host)).Item2);
        Assert.Empty(EventWindows(pages));

        var (off, others) = await WithAirline();
        await using var __ = off;
        await off.Post("/api/airline/events/read", new { again = true });
        await off.Setup("airline/window", new { on = false });
        Assert.True(Assert.Single(EventWindows(others)).Closed);
        Assert.Equal("setup-needed", (await Refused(off)).Item2);
        Assert.Single(EventWindows(others));
    }

    private sealed class CountedEvents(OutsideCalls calls) : IVatsimEventsSource
    {
        public int Asked;
        public bool Silent;

        public Task<VatsimRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct)
        {
            if (calls.Take(OutsideSite.VatsimEvents).No) return Task.FromResult<VatsimRead<NetworkEventsRead>>(new VatsimRead<NetworkEventsRead>.NoAnswer(NoAnswerReason.Refused));
            Asked++;
            return Task.FromResult<VatsimRead<NetworkEventsRead>>(Silent ? new VatsimRead<NetworkEventsRead>.NoAnswer(NoAnswerReason.Timeout)
                : new VatsimRead<NetworkEventsRead>.Got(new([], DateTimeOffset.UtcNow), DateTimeOffset.UtcNow));
        }
    }

    [Fact]
    public async Task A_press_reads_VATSIMs_events_until_wayPoints_own_limit_and_then_says_from_when()
    {
        var calls = new OutsideCalls(null, new ManualClock(), _ => { });
        var source = new CountedEvents(calls);
        await using var host = await Host.Start(new PumpedSource(), pages: new ScriptedPages(), events: source, outside: calls);
        // The page asks as often as it likes.
        for (var i = 0; i < 20; i++) await host.Http.GetAsync("/api/events");
        Assert.Equal(1, source.Asked);
        Assert.Equal("ready", (await host.Ok("/api/events/read")).GetProperty("networkAt").GetString());
        source.Silent = true;
        Assert.Equal((HttpStatusCode.Conflict, "events-not-read", "VATSIM's events could not be read."), await Refused(host, "/api/events/read"));
        source.Silent = false;
        await host.Ok("/api/events/read");
        for (var i = 0; i < 5; i++)
            Assert.Equal("wayPoint has asked VATSIM as often as it may for now. Try again at 11:00Z.", (await Refused(host, "/api/events/read")).Item3);
        Assert.Equal(OutsideLimits.Of(OutsideSite.VatsimEvents).PerHour, source.Asked);
    }

    [Theory]
    [InlineData("/api/airline/events/read")]
    [InlineData("/api/events/read")]
    public async Task The_events_presses_are_the_pages_own_only(string path)
    {
        var pin = Pins.NewPin();
        var pages = new ScriptedPages();
        var calls = new OutsideCalls(null, new ManualClock(), _ => { });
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
