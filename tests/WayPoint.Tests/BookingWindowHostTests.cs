using System.Text.Json;
using WayPoint.Core.Pages;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>The program with a scripted window host: when a window is opened and closed, and what the asks say.</summary>
public sealed class BookingWindowHostTests
{
    private static readonly object Offline = new
    {
        scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
    };

    private static async Task<string> Fly(Host host, bool on = true, string airline = "airline.example")
    {
        await host.SetUp();
        await host.Setup("airline", new { value = airline });
        await host.Setup("airline/window", new { on });
        if (host.Pages is ScriptedPages pages) await pages.ForgetChecks(host);
        return (await host.Dispatched(Offline)).GetProperty("flight").GetProperty("id").GetString()!;
    }

    private static JsonElement Ask(JsonElement state, string id) =>
        state.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == id);

    private static async Task Until(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, "timed out");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task With_the_switch_off_the_pilot_books_in_the_same_window()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        var id = await Fly(host, on: false);
        // wayPoint does not read the airline then, so it can't see whether a booking is open: the page waits for the press.
        Assert.Empty(pages.Windows);
        var state = await host.Ok($"/api/flights/{id}/plan/open");
        Assert.Single(pages.Windows);
        Assert.Empty(host.Opener.Opened);
        Assert.StartsWith("Press Book it in vAMSYS. Pick your flight, set network Offline and SimBrief on", Ask(state, "makePlan").GetProperty("line").GetString());
        Assert.Equal("stopped", Ask(state, "makePlan").GetProperty("window").GetString());
        Assert.False(state.GetProperty("setup").TryGetProperty("bookForMe", out _));
        Assert.False(Ask(state, "makePlan").TryGetProperty("canRetry", out var retry) && retry.GetBoolean());

        pages.Window.Request.Hidden!();
        await host.Until(s => Ask(s, "makePlan").GetProperty("line").GetString()!.StartsWith("vAMSYS's page is closed."));
        await host.Ok($"/api/flights/{id}/plan/open");
        Assert.Equal(2, pages.Windows.Count);
        await host.Ok($"/api/flights/{id}/cancel");
        await Until(() => pages.Window.Closed);
    }

    [Fact]
    public async Task No_press_that_reads_again_comes_between_a_booking_at_work()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await Fly(host);
        await Until(() => pages.Windows.Count == 1);
        await ReadAgainTests.Refused(host, "booking-busy");
        Assert.False(Assert.Single(pages.Windows).Closed);
    }

    [Fact]
    public async Task Open_vAMSYS_on_Fly_opens_the_window_and_a_Start_takes_it_over()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        var (status, _) = await host.Post("/api/airline/open");
        Assert.NotEqual(System.Net.HttpStatusCode.OK, status);
        await host.Setup("airline", new { value = "airline.example" });
        Assert.Empty(pages.Windows);
        await host.Ok("/api/airline/open");
        await host.Ok("/api/airline/open");
        var first = Assert.Single(pages.Windows);
        pages.Says = ScriptedPages.EmptyList;
        await host.Ok("/api/flights", Offline);
        Assert.True(first.Closed);
        // What the pilot did in that window is not known: the list is read once, and then the flight has its own window.
        await host.Until(s => s.TryGetProperty("flight", out var flight) && flight.ValueKind == JsonValueKind.Object);
        await Until(() => pages.Windows.Where(w => !w.Address.AbsolutePath.Contains("/events")).ToList() is [_, _, { Closed: false }]);
        (status, _) = await host.Post("/api/airline/open");
        Assert.NotEqual(System.Net.HttpStatusCode.OK, status);
    }

    /// <summary>No press that does nothing: the limit is on wayPoint's own windows, so the page opens in the pilot's browser, and nothing is read or stopped.</summary>
    [Fact]
    public async Task At_the_limit_Open_vAMSYS_opens_the_browser_or_shows_the_window_that_is_open()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await pages.ForgetChecks(host);
        pages.Limit = Core.Outside.OutsideHold.Refused("vAMSYS", DateTimeOffset.UtcNow.AddMinutes(10), DateTimeOffset.UtcNow);
        await host.Ok("/api/airline/open");
        Assert.Empty(pages.Windows);
        Assert.Equal("airline.example", Assert.Single(host.Opener.Opened).Host);
        // The limit is over, and comes back while the window stands open: that one is shown.
        pages.Limit = null;
        await host.Ok("/api/airline/open");
        var window = Assert.Single(pages.Windows);
        var fronts = window.Fronts;
        pages.Limit = Core.Outside.OutsideHold.Refused("vAMSYS", DateTimeOffset.UtcNow.AddMinutes(10), DateTimeOffset.UtcNow);
        await host.Ok("/api/airline/open");
        Assert.Equal((false, fronts + 1, 1, 1), (window.Closed, window.Fronts, pages.Windows.Count, host.Opener.Opened.Count));
    }

    /// <summary>The last turn goes between the look at the limit and the page.</summary>
    [Fact]
    public async Task A_window_the_limit_stops_as_it_opens_leads_to_the_browser_too()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await pages.ForgetChecks(host);
        await host.Ok("/api/airline/open");
        pages.Window.Ended(PageEnd.Limited);
        await Until(() => host.Opener.Opened.Count == 1);
    }

    [Fact]
    public async Task The_airport_read_is_kept_for_its_airline_only()
    {
        var pages = new ScriptedPages();
        using var folder = new TempFolder();
        await using (var host = await Host.Start(new PumpedSource(), folder: folder, pages: pages, booksForMe: true))
        {
            await host.SetUp();
            await host.Setup("airline", new { value = "airline.example" });
            Assert.False((await host.State()).TryGetProperty("airlineAirport", out _));
            await host.Ok("/api/airline/open");
            pages.Window.Routes = "XEXC";
            var read = (await host.Until(s => s.TryGetProperty("airlineAirport", out _))).GetProperty("airlineAirport");
            Assert.Equal("XEXC", read.GetProperty("icao").GetString());
            Assert.Equal(0, pages.Window.Clicks);
        }
        await using var again = await Host.Start(new PumpedSource(), folder: folder, pages: pages, booksForMe: true);
        Assert.Equal("XEXC", (await again.State()).GetProperty("airlineAirport").GetProperty("icao").GetString());
        await again.Setup("airline", new { value = "other.example" });
        await again.Until(s => !s.TryGetProperty("airlineAirport", out _));
        Assert.False(File.Exists(Path.Combine(folder.Path, "replay", "vamsys-airport.json")));
    }

    [Fact]
    public async Task With_the_switch_on_Start_opens_the_window_and_not_the_browser()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        var id = await Fly(host);
        await Until(() => pages.Windows.Count == 1);
        Assert.Equal(("127.0.0.1", "/phoenix/flight-center/routes"), (pages.Window.Request.Start.Host, pages.Window.Request.Start.AbsolutePath));
        Assert.True(pages.Window.Request.Rules.LocalOnly);
        Assert.Empty(host.Opener.Opened);
        var state = await host.State();
        Assert.True(state.GetProperty("setup").GetProperty("bookForMe").GetBoolean());
        Assert.Equal("Booking your flight", Ask(state, "makePlan").GetProperty("title").GetString());

        // Gone: said, and Open vAMSYS opens it again.
        pages.Window.Ended(PageEnd.Crashed);
        await host.Until(s => Ask(s, "makePlan").GetProperty("line").GetString()!.StartsWith("vAMSYS's page is closed."));
        await host.Ok($"/api/flights/{id}/plan/open");
        await Until(() => pages.Windows.Count == 2);
        Assert.Empty(host.Opener.Opened);
    }

    [Fact]
    public async Task A_stop_is_current_before_an_open_jumpseat_ask()
    {
        var pages = new ScriptedPages();
        using var folder = new TempFolder();
        await using var host = await Host.Start(new PumpedSource(), folder: folder, pages: pages, booksForMe: true);
        // A logbook that ended elsewhere raises the jumpseat ask.
        LogbookElsewhere(host);
        var id = await Fly(host);
        var state = await host.State();
        Assert.Equal(("current", "working"), (Ask(state, "makePlan").GetProperty("state").GetString(), Ask(state, "makePlan").GetProperty("window").GetString()));
        Assert.Equal("waiting", Ask(state, "jumpseat").GetProperty("state").GetString());

        // And a stop, not only the work.
        await Until(() => pages.Windows.Count == 1);
        pages.Window.Ended(PageEnd.Crashed);
        state = await host.Until(s => Ask(s, "makePlan").GetProperty("window").GetString() == "stopped");
        Assert.Equal("current", Ask(state, "makePlan").GetProperty("state").GetString());
        Assert.Equal("waiting", Ask(state, "jumpseat").GetProperty("state").GetString());
    }

    private static void LogbookElsewhere(Host host)
    {
        var plan = Plans.Read("matching.json").Plan;
        using var store = WayPoint.Core.Recording.FlightStore.Open(Path.Combine(host.DataFolder, "waypoint.sqlite"));
        var flight = new WayPoint.Core.Recording.StoredFlight
        {
            Id = "last", Status = WayPoint.Core.Recording.FlightStatus.Completed, Source = "replay", StartedAt = Support.At(-700),
            EndedAt = Support.At(-100), LastSavedAt = Support.At(-100), Active = true,
            State = new() { Detector = new() { Latitude = plan.Destination.Lat, Longitude = plan.Destination.Lon } },
            Start = new(Tools.SimBriefOffline, "XEXC", "XEXB", Support.At(-700)),
        };
        store.Save(new WayPoint.Core.Recording.FlightBatch(flight, [], [], []));
        store.SavePlan("last", new("900000009", "wp-x", Support.At(-800), Support.At(-750), Plans.Text("matching.json")));
    }

    [Theory]
    [InlineData("switch")]
    [InlineData("skip")]
    [InlineData("airline")]
    public async Task The_job_ends_with_the_switch_Not_this_time_or_another_airline(string how)
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        var id = await Fly(host);
        await Until(() => pages.Windows.Count == 1);
        if (how == "switch") await host.Setup("airline/window", new { on = false });
        else if (how == "skip") await host.Ok($"/api/flights/{id}/asks/makePlan/skip");
        else await host.Setup("airline", new { value = "other.example" });
        await Until(() => pages.Window.Closed);
        Assert.Single(pages.Windows);
    }

    [Fact]
    public async Task A_locked_PC_shows_the_window_only_after_an_unlock_and_cannot_switch_it()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        var pin = Pins.NewPin();
        await Fly(host);
        Assert.Equal(WayPoint.Core.Lock.PinResult.Ok, (await host.Lock.SetAsync(pin, null, null)).Result);
        host.Lock.LockAll();
        Assert.False(pages.MayShow());
        await host.Lock.UnlockAsync(pin);
        Assert.True(pages.MayShow());
        host.Lock.LockAll();
        using var refused = await host.Http.PostAsync("/api/setup/airline/window",
            System.Net.Http.Json.JsonContent.Create(new { on = false, version = "x" }));
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [Fact]
    public async Task The_switch_is_refused_when_it_cannot_be_taken_and_stays_through_Skip()
    {
        await using var host = await Host.Start(new QuietSource(), pages: new ScriptedPages(), booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = false });
        Assert.False((await host.State()).GetProperty("setup").TryGetProperty("bookForMe", out _));
        var (status, body) = await host.Post("/api/setup/airline/window", new { on = true, version = "stale" });
        Assert.Equal((System.Net.HttpStatusCode.Conflict, "setup-changed"), (status, body.Code()));
        (status, body) = await host.Post("/api/setup/airline/window", new { on = "yes", version = "stale" });
        Assert.Equal((System.Net.HttpStatusCode.BadRequest, "bad-request"), (status, body.Code()));
        await host.Setup("airline/window", new { on = true });
        Assert.True((await host.State()).GetProperty("setup").GetProperty("bookForMe").GetBoolean());
        await host.Setup("airline/skip", new { });
        // The snapshot follows the save on the session's channel.
        await host.Command((_, _) => true);
        Assert.True((await host.State()).GetProperty("setup").GetProperty("bookForMe").GetBoolean());
    }

    [Fact]
    public async Task The_page_cannot_ask_for_the_read_after_a_booking()
    {
        await using var host = await Host.Start(new PumpedSource(), pages: new ScriptedPages(), booksForMe: true);
        var id = await Fly(host);
        var (status, _) = await host.Post($"/api/flights/{id}/plan/read", new { reason = "bookingSeen" });
        Assert.NotEqual(System.Net.HttpStatusCode.OK, status);
        Assert.DoesNotContain("BookingSeen", host.Reasons());
    }

    [Fact]
    public async Task Cancel_closes_the_working_window_and_the_next_Start_opens_its_own()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        var id = await Fly(host);
        await Until(() => pages.Windows.Count == 1);
        Assert.Equal("working", Ask(await host.State(), "makePlan").GetProperty("window").GetString());
        await host.Ok($"/api/flights/{id}/cancel");
        await Until(() => pages.Window.Closed);
        Assert.Empty(host.Opener.Opened);
        Assert.NotEqual(id, (await host.Dispatched(Offline)).GetProperty("flight").GetProperty("id").GetString());
        await Until(() => pages.Windows.Count == 2);
        Assert.False(pages.Window.Closed);
    }
}
