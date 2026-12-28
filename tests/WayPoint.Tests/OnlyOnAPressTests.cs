using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Booking;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>
/// Two rules of the services wayPoint uses. vAMSYS allows no automated access without its word, so no page of it is loaded or
/// scripted. SimBrief's fetcher is called on a press of the pilot's only, never on a timer.
/// </summary>
public sealed class OnlyOnAPressTests
{
    public static TheoryData<string> Planned => ["simbriefOffline", "simbriefVatsim", "vamsysOffline", "vamsysVatsim"];
    public static TheoryData<string> All => ["simbriefOffline", "simbriefVatsim", "vamsysOffline", "vamsysVatsim", "justFly"];

    private sealed class Evening : IAsyncDisposable
    {
        public Host Host = null!;
        public readonly PumpedSource Source = new();
        public readonly ScriptedPages Pages = new();
        public readonly SteppedWatch Watch = new();
        public readonly NotingStarter Starter = new();
        public readonly ManualClock Clock = new();
        public string Id = "";

        public static async Task<Evening> Open(TempFolder? folder = null, bool set = true)
        {
            var e = new Evening();
            e.Host = await Host.Start(e.Source, folder: folder, pages: e.Pages, starting: new(e.Watch, e.Starter, e.Clock), windows: e.Pages.Clock);
            if (set)
            {
                await e.Host.Setup("scenarios", new { scenarios = new[] { "vamsysVatsim", "vamsysOffline", "simbriefVatsim", "simbriefOffline", "justFly" } });
                await e.Host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx", "any2gsx", "activeSky", "vpilot" } });
                await e.Host.Setup("simbrief", new { value = "example-pilot", from = "firstRun" });
                await e.Host.Setup("vatsim", new { value = "9000001" });
                await e.Host.Setup("airline", new { value = "airline.example" });
                await e.Host.Setup("done", new { later = false });
            }
            return e;
        }

        public int Requests => ((FixturePlans)Host.SimBrief).Requests;

        public async Task Dispatch(string scenario)
        {
            object request = scenario == "justFly" ? Calls.Free
                // An airline's flight is picked at vAMSYS: Dispatch knows neither airport.
                : scenario.StartsWith("vamsys") ? new { scenario, from = "", to = "" }
                : new { scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00" };
            Id = (await Host.Dispatched(request)).GetProperty("flight").GetProperty("id").GetString()!;
        }

        /// <summary>Minutes pass: every turn of the program is taken in each, and an open page asks for the state.</summary>
        public async Task Pass(int minutes)
        {
            for (var i = 0; i < minutes; i++)
            {
                Source.Hand.Advance(TimeSpan.FromMinutes(1));
                Clock.Advance(TimeSpan.FromMinutes(1));
                // An open window looks too. Only once: these minutes are not to run out its own time for the page.
                Pages.Clock.Advance(PlanWindow.Every);
                await Host.PollLocal();
                await Host.PollNetwork();
                await Host.PollStarting();
                await Host.StartsAnswered();
                await Host.State();
            }
        }

        /// <summary>As the host's own, and the windows look meanwhile.</summary>
        public async Task Until(Func<JsonElement, bool> done, int seconds = 90)
        {
            JsonElement state = default;
            if (!await Pages.Clock.Until(async () => done(state = await Host.State()), seconds)) Assert.Fail($"timed out: {state}");
        }

        /// <summary>The windows had time for more than a whole press, and the worker its rounds.</summary>
        public async Task Quiet()
        {
            await Host.Rounds();
            await Host.Pass(10);
            await Host.Rounds();
        }

        public async Task<JsonElement> Flight() => (await Host.State()).GetProperty("flight");
        public async Task<JsonElement> Ask() => (await Flight()).GetProperty("asks").EnumerateArray().First(a => a.GetProperty("id").GetString() == "makePlan");
        public Task Press() => Host.Ok($"/api/flights/{Id}/plan/read", new { reason = "made" });

        public async Task Pressed()
        {
            await Press();
            await Host.Until(s => s.GetProperty("flight").GetProperty("planRead").GetProperty("state").GetString() == "idle");
        }

        public IReadOnlyList<ScriptedWindow> AirlinePages => Pages.Windows.Where(w => w.Request.Title.Contains("vAMSYS", StringComparison.Ordinal)).ToList();
        public void NoAirlinePage() => Assert.Empty(AirlinePages);

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }

    // vAMSYS.

    [Theory]
    [MemberData(nameof(All))]
    public async Task Only_a_vAMSYS_flight_opens_a_vAMSYS_page_and_it_is_the_pilots(string scenario)
    {
        await using var e = await Evening.Open();
        await e.Dispatch(scenario);
        await e.Pass(3);
        if (scenario.StartsWith("vamsys"))
        {
            e.Host.Opener.BookingMade("778899", e.Source.Hand.GetUtcNow());
            await e.Pressed();
            Assert.Empty(e.Host.Opener.Opened);
        }
        await e.Pass(3);
        var pages = e.AirlinePages;
        Assert.Equal(scenario.StartsWith("vamsys") ? 1 : 0, pages.Count);
        // Nothing on it but looks.
        Assert.All(pages, w => Assert.Equal((0, 0, true), (w.Clicks, w.Goes, w.Commands.All(c => c == "look"))));
    }

    [Fact]
    public async Task No_jumpseat_begins_by_itself_where_vAMSYS_has_the_pilot_at_another_airport_than_the_aircraft()
    {
        await using var e = await Evening.Open();
        await e.Host.Setup("airline/window", new { on = true });
        e.Pages.Says = a => new
        {
            ready = true, origin = 1, path = a.AbsolutePath, signIn = false, robot = false, listRead = true, more = false, pageSize = false, mark = "1", from = (string?)null, pilot = "EXA0000",
            rows = new[] { new { to = "XEXD", from = "XEXB", flight = "XMP12", @operator = "Example Air", types = "XTWN", departs = "10:05", arrives = "12:05", duration = "2:00", days = "Daily", zones = new[] { "UTC" } } },
            passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(), chosen = (string?)null, choices = (int?)null,
        };
        await e.Host.Post("/api/airline/read", new { again = true });
        Assert.True(await e.Pages.Clock.Until(async () => (await e.Host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("at").GetString() == "ready", 30));
        await e.Pass(30);
        Assert.Equal("XEXB", (await e.Host.State()).GetProperty("airlineAirport").GetProperty("icao").GetString());
        Assert.DoesNotContain(e.Pages.Windows, w => w.Request.Title.StartsWith("Jumpseat", StringComparison.Ordinal));
        Assert.False((await e.Host.State()).TryGetProperty("jumpseat", out _));
    }

    /// <summary>The switch lets wayPoint read the airline and book there. Without it the press on Dispatch reads once, and nothing books.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_switch_is_the_one_gate(bool on)
    {
        Assert.True(AirlinePages.Automatic(Roles.Airline(Plans.Off with { BookForMe = true, Airline = AirlineSite.Parse("airline.example") })));
        Assert.False(AirlinePages.Automatic(Roles.Airline(Plans.Off with { BookForMe = false, Airline = AirlineSite.Parse("airline.example") })));
        Assert.False(AirlinePages.Automatic(Roles.Airline(Plans.Off with { BookForMe = true })));

        await using var site = await FoundHostTests.Site.Open(booked: true, booksForMe: on);
        Task<HttpResponseMessage> Read() => site.Host.Http.PostAsJsonAsync("/api/airline/read", new { again = false });
        if (!on) await Read();
        await site.Host.Ok("/api/found/back");
        Assert.Empty(site.Pages.Windows);
        // The one press that reads without the switch, once.
        await site.Host.Ok("/api/flights", FoundHostTests.Dispatch);
        await site.Until(s => FoundHostTests.Site.Question(s) == "planProven");
        Assert.Single(site.Looks);
        // The pilot cancels it at the airline and comes back: only with the switch wayPoint looks by itself.
        await site.Host.Ok("/api/found/other");
        await site.Host.Ok("/api/airline/open");
        site.Booked = false;
        site.Pages.Window.Request.Hidden!();
        if (on) await site.Until(s => s.TryGetProperty("found", out var found) && found.TryGetProperty("noBooking", out _));
        else await site.Until(s => !s.TryGetProperty("found", out _));
        Assert.Equal(on ? 3 : 2, site.Looks.Count);
        Assert.False(FoundHostTests.Site.Flies(await site.Host.State()));
        if (on) return;
        // The next Dispatch reads what the pilot did there. The page for the booking is theirs.
        await site.Host.Ok("/api/flights", FoundHostTests.Dispatch);
        await site.Until(FoundHostTests.Site.Flies);
        Assert.Equal(HttpStatusCode.Conflict, (await Read()).StatusCode);
        await site.Host.Pass(10);
        Assert.Equal(4, site.Looks.Count);
        Assert.All(site.Pages.Windows, w => Assert.Empty(w.Pressed));
        Assert.DoesNotContain(site.Pages.Windows, w => w.Address.AbsolutePath.Contains("/events"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task No_vAMSYS_page_opens_without_a_press_at_a_start_on_Fly_after_a_sleep_or_over_a_long_evening(bool books)
    {
        using var folder = new TempFolder();
        await using (var first = await Evening.Open(folder)) await first.Host.Setup("airline/window", new { on = books });
        await using var e = await Evening.Open(folder, set: false);
        // An open page asks for what it shows: none of these may open a page.
        async Task Looked()
        {
            await e.Host.Http.GetAsync("/api/airline/lists");
            await e.Host.Http.GetAsync("/api/events");
            await e.Host.Http.PostAsync("/api/sessions/check", null);
        }
        await Looked();
        await e.Pass(90);
        await Looked();
        // The PC slept for a night.
        e.Source.Hand.Advance(TimeSpan.FromHours(9));
        e.Clock.Advance(TimeSpan.FromHours(9));
        await e.Pass(5);
        await Looked();
        await e.Quiet();
        e.NoAirlinePage();
        // The flights read and vAMSYS elsewhere than the aircraft: no jumpseat comes of it, for as long as it stays so.
        await e.Host.Command((s, now) => { s.AirlineAirportSeen(new("XEXC", now)); return true; });
        await e.Pass(60);
        await Looked();
        await e.Host.Command((_, _) => true);
        Assert.False((await e.Host.State()).TryGetProperty("jumpseat", out _));
        e.NoAirlinePage();
        // Another kind of flight opens none either.
        await e.Dispatch("simbriefOffline");
        await e.Pass(5);
        await Looked();
        e.NoAirlinePage();
    }

    [Fact]
    public async Task With_the_switch_off_the_lists_are_never_read_whoever_asks()
    {
        await using var e = await Evening.Open();
        foreach (var path in new[] { "read", "aircraft", "choose", "show" })
            await e.Host.Http.PostAsJsonAsync($"/api/airline/{path}", new { again = true, to = "XEXB", callsign = "XMP1", departs = "11:00", version = "x" });
        e.NoAirlinePage();
        Assert.False((await e.Host.State()).TryGetProperty("lists", out _));
        await e.Host.Setup("airline/window", new { on = true });
        Assert.True((await e.Host.State()).TryGetProperty("lists", out _));
        // The switch itself reads nothing.
        e.NoAirlinePage();
        await e.Host.Http.PostAsJsonAsync("/api/airline/read", new { again = false });
        Assert.Single(e.AirlinePages);
        // Switched off while it reads: the reading ends.
        await e.Host.Setup("airline/window", new { on = false });
        await e.Host.State();
        Assert.True(Assert.Single(e.AirlinePages).Closed);
    }

    [Theory]
    [InlineData("vamsysOffline")]
    [InlineData("vamsysVatsim")]
    public async Task A_booking_made_after_Dispatch_fills_the_flight_and_an_older_plan_does_not(string scenario)
    {
        await using var e = await Evening.Open();
        // The plan there when Dispatch is pressed.
        e.Host.Opener.BookingMade("111111", e.Source.Hand.GetUtcNow().AddHours(-1));
        await e.Dispatch(scenario);
        var start = (await e.Flight()).GetProperty("start");
        Assert.True(start.TryGetProperty("from", out _), start.ToString());
        Assert.Equal("", start.GetProperty("from").GetString());
        Assert.False(start.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.String && to.GetString() != "");
        await e.Pressed();
        var ask = await e.Ask();
        Assert.Equal(("SimBrief has an older plan", true), (ask.GetProperty("title").GetString(), ask.GetProperty("stalled").GetBoolean()));
        Assert.Equal("XEXA", ask.GetProperty("offers").GetProperty("from").GetString());
        Assert.Equal(JsonValueKind.Null, (await e.Flight()).GetProperty("plan").ValueKind);
        Assert.Empty(e.Starter.Asked);

        e.Source.Hand.Advance(TimeSpan.FromMinutes(4));
        e.Host.Opener.BookingMade("778899", e.Source.Hand.GetUtcNow());
        await e.Pressed();
        var flight = await e.Flight();
        Assert.Equal("seen", flight.Ask("makePlan"));
        Assert.Equal(("XEXA", "XEXB"), (flight.GetProperty("start").GetProperty("from").GetString(), flight.GetProperty("plan").GetProperty("to").GetString()));
        Assert.Equal(scenario == "vamsysVatsim", flight.Ask("submitFiling") != "none");
        await e.Pass(2);
        // Offline the apps start now; online they wait for the filing.
        Assert.Equal(scenario == "vamsysOffline", e.Starter.Asked.Count > 0);
    }

    [Theory]
    [MemberData(nameof(Planned))]
    public async Task Use_this_plan_takes_the_older_plan_without_another_read(string scenario)
    {
        await using var e = await Evening.Open();
        e.Host.Opener.BookingMade("111111", e.Source.Hand.GetUtcNow().AddHours(-1));
        await e.Dispatch(scenario);
        await e.Pressed();
        if ((await e.Flight()).Ask("makePlan") == "seen") return;
        var offered = (await e.Ask()).GetProperty("offers").GetProperty("requestId").GetString();
        var before = (e.Requests, AtTheAirline());
        var flight = (await e.Host.Ok($"/api/flights/{e.Id}/plan/use", new { requestId = offered })).GetProperty("flight");
        Assert.True(flight.Ask("makePlan") == "seen", flight.ToString());
        Assert.Equal(before, (e.Requests, AtTheAirline()));

        int AtTheAirline() => e.Host.Opener.Opened.Count + e.AirlinePages.Sum(w => 1 + w.Fronts + w.Agains + w.Goes + w.Commands.Count(c => c.EndsWith('!')));
    }

    [Theory]
    [InlineData("vamsysOffline")]
    [InlineData("vamsysVatsim")]
    public async Task A_cancel_while_the_pilot_books_ends_everything(string scenario)
    {
        await using var e = await Evening.Open();
        await e.Dispatch(scenario);
        var before = e.Requests;
        await e.Pass(2);
        Assert.Equal(CommandResult.Ok, (await e.Host.Cancel(e.Id)).Result);
        e.Host.Opener.BookingMade("778899", e.Source.Hand.GetUtcNow());
        var (status, _) = await e.Host.Post($"/api/flights/{e.Id}/plan/read", new { reason = "made" });
        Assert.NotEqual(HttpStatusCode.OK, status);
        await e.Pass(10);
        Assert.Equal(before, e.Requests);
        Assert.Empty(e.Starter.Asked);
        // The one window Dispatch opened is closed, and no other came.
        Assert.True(Assert.Single(e.AirlinePages).Closed);
    }

    // SimBrief.

    [Theory]
    [MemberData(nameof(All))]
    public async Task Without_a_press_SimBrief_is_never_asked(string scenario)
    {
        using var folder = new TempFolder();
        await using (var e = await Evening.Open(folder))
        {
            // The Save of the SimBrief name is a press of its own.
            var saved = e.Requests;
            await e.Pass(35);
            await e.Dispatch(scenario);
            await e.Pass(35);
            // What an older page sent when it was looked at again, and what no page sends.
            foreach (var reason in new[] { "return", "watch", "start", "any2GsxNewOfp" })
            {
                var (status, _) = await e.Host.Post($"/api/flights/{e.Id}/plan/read", new { reason });
                Assert.NotEqual(HttpStatusCode.OK, status);
            }
            Assert.Equal(saved, e.Requests);
            if (scenario != "justFly") Assert.Empty(e.Starter.Asked);
        }
        await using var again = await Evening.Open(folder, set: false);
        await again.Pass(35);
        Assert.Equal(0, again.Requests);
    }

    private static string StaticId(ScriptedWindow window) =>
        System.Text.RegularExpressions.Regex.Match(window.Request.Start.Query, "static_id=([^&]+)").Groups[1].Value;

    /// <summary>SimBrief made the plan and shows it.</summary>
    private static void Finished(Evening e, ScriptedWindow window)
    {
        e.Host.Opener.PlanMade(StaticId(window));
        window.Load(new(window.Request.Start, "/briefing/latest"));
    }

    [Theory]
    [InlineData("simbriefOffline")]
    [InlineData("simbriefVatsim")]
    public async Task The_finished_plan_in_the_window_makes_one_read_and_the_run_goes_on_by_itself(string scenario)
    {
        await using var e = await Evening.Open();
        await e.Host.Setup("simbrief/make", new { on = true });
        await e.Dispatch(scenario);
        var before = e.Requests;
        var window = e.Pages.Window;
        await Reach(e, window, "pressed");
        // However long the page is open, SimBrief's fetcher is not asked.
        await e.Pass(35);
        Assert.Equal(before, e.Requests);
        Assert.Empty(e.Starter.Asked);
        Finished(e, window);
        await e.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen", 20);
        Assert.True(window.Closed);
        Assert.InRange(e.Requests - before, 1, 2);
        var after = e.Requests;
        await e.Pass(35);
        Assert.Equal(after, e.Requests);
        Assert.Equal(scenario == "simbriefOffline", e.Starter.Asked.Count > 0);
        Assert.Single(e.Pages.Windows, w => w.Request.Start.AbsolutePath == "/options/custom");
    }

    [Theory]
    [InlineData("opened")]
    [InlineData("signIn")]
    [InlineData("pressed")]
    [InlineData("briefing")]
    public async Task Cancel_at_any_point_of_the_plan_closes_the_window_and_starts_no_app(string at)
    {
        await using var e = await Evening.Open();
        await e.Host.Setup("simbrief/make", new { on = true });
        await e.Dispatch("simbriefOffline");
        var window = e.Pages.Window;
        await Reach(e, window, at);
        Assert.Equal(CommandResult.Ok, (await e.Host.Cancel(e.Id)).Result);
        await e.Host.State();
        Assert.True(window.Closed);
        var (requests, clicks) = (e.Requests, window.Clicks);
        await e.Pass(10);
        await e.Quiet();
        Assert.Equal((requests, clicks), (e.Requests, window.Clicks));
        Assert.Empty(e.Starter.Asked);
    }

    [Theory]
    [InlineData("opened")]
    [InlineData("signIn")]
    [InlineData("pressed")]
    public async Task Closing_the_window_at_any_point_starts_no_app_and_the_pilot_can_try_again(string at)
    {
        await using var e = await Evening.Open();
        await e.Host.Setup("simbrief/make", new { on = true });
        await e.Dispatch("simbriefOffline");
        var window = e.Pages.Window;
        await Reach(e, window, at);
        var before = e.Requests;
        window.Request.Hidden!();
        await e.Host.Until(s => s.GetProperty("flight").GetProperty("asks").EnumerateArray()
            .Any(a => a.GetProperty("line").GetString()!.StartsWith("SimBrief's page is closed.")));
        await e.Pass(10);
        Assert.Equal(before, e.Requests);
        Assert.Empty(e.Starter.Asked);
        Assert.Equal("stopped", (await e.Ask()).GetProperty("window").GetString());
        // Open SimBrief opens it again; a press made before the window closed is never made again.
        await e.Host.Ok($"/api/flights/{e.Id}/plan/open");
        Assert.Equal(2, e.Pages.Windows.Count);
        await e.Quiet();
        Assert.Equal(1, window.Clicks + e.Pages.Window.Clicks);
        // And so does the pilot's own word for a plan made elsewhere.
        e.Host.Opener.PlanMade(StaticId(window));
        await e.Pressed();
        Assert.Equal("seen", (await e.Flight()).Ask("makePlan"));
    }

    private static async Task Reach(Evening e, ScriptedWindow window, string at)
    {
        if (at == "signIn") window.SignIn = true;
        if (at is "pressed" or "briefing")
        {
            await e.Pages.Clock.Until(() => Task.FromResult(window.Clicks > 0), 10);
            Assert.Equal(1, window.Clicks);
        }
        if (at == "briefing") Finished(e, window);
        if (at == "signIn") await e.Until(s => s.GetProperty("flight").GetProperty("asks").EnumerateArray()
            .Any(a => a.GetProperty("line").GetString()!.StartsWith("You are not signed in to SimBrief.")));
    }

    [Theory]
    [MemberData(nameof(Planned))]
    public async Task One_press_makes_one_read(string scenario)
    {
        await using var e = await Evening.Open();
        var airline = scenario.StartsWith("vamsys");
        e.Host.Opener.BookingMade("111111", e.Source.Hand.GetUtcNow().AddHours(-1));
        await e.Dispatch(scenario);
        var before = e.Requests;
        await e.Pressed();
        // SimBrief's own flight is asked for by its id, and then for the latest if there is none.
        Assert.InRange(e.Requests - before, 1, airline ? 1 : 2);
        var after = e.Requests;
        await e.Pass(35);
        Assert.Equal(after, e.Requests);
    }

    [Fact]
    public async Task Fly_looks_for_a_plan_once_a_press()
    {
        await using var e = await Evening.Open();
        var before = e.Requests;
        await e.Pass(35);
        Assert.Equal(before, e.Requests);
        Assert.False((await e.Host.State()).GetProperty("offer").TryGetProperty("plan", out var none) && none.ValueKind == JsonValueKind.Object);
        await e.Host.Ok("/api/plan/check");
        var offer = (await e.Host.Until(s => s.GetProperty("offer").TryGetProperty("planLook", out var l) && l.GetProperty("state").GetString() != "checking")).GetProperty("offer");
        Assert.Equal(("found", before + 1), (offer.GetProperty("planLook").GetProperty("state").GetString(), e.Requests));
        await e.Pass(35);
        Assert.Equal(before + 1, e.Requests);
    }
}
