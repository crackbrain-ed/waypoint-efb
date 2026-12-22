using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WayPoint.Tests;

/// <summary>The airline switch through the program: its route, and the whole way with the real hidden window on invented pages.</summary>
[Collection(WebView2Tests.Pilot)]
public sealed class AirlineSwitchRoutesTests
{
    private static readonly string[] Usernames = ["EXA0000", "EXB0001"];

    /// <summary>A page of the airline's site as the scripted window says it: one flight, the header's username, and on the choice page two airlines.</summary>
    private static object Page(Uri address) => new
    {
        ready = true, origin = 1, path = address.AbsolutePath, signIn = false, robot = false, listRead = true, more = false, pageSize = false, mark = "1",
        rows = new[]
        {
            new { to = "XEXB", from = "XEXA", flight = "XMP12", @operator = "Example Air", types = "XTWN", departs = "10:05", arrives = "12:05", duration = "2:00", days = "Daily", zones = new[] { "UTC" } },
        },
        from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(),
        pilot = "EXA0000", airlines = address.AbsolutePath == "/select" ? AirlineListStepsTests.Two : null,
        cards = Array.Empty<object>(), lines = new[] { "Events" },
    };

    private static async Task<JsonElement> Lists(Host host) => await host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists");

    private static async Task<JsonElement> Until(Host host, Func<JsonElement, bool> done, int seconds = 100)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var view = await Lists(host);
            if (done(view)) return view;
            Assert.True(DateTime.UtcNow < until, $"{view}\n{string.Join('\n', host.Log)}\n{string.Join(',', host.FakeBooking.Presses)}");
            await Task.Delay(100);
        }
    }

    private static string At(JsonElement view) => view.GetProperty("at").GetString()!;
    private static JsonElement Airline(JsonElement view) => view.GetProperty("airline");
    private static string? SwitchAt(JsonElement view) =>
        Airline(view).TryGetProperty("switch", out var s) && s.ValueKind == JsonValueKind.Object ? s.GetProperty("at").GetString() : null;

    /// <param name="clock">The lists window's clock, moved by the test alone: the window looks only when it is moved. Without one it is moved until the lists are read.</param>
    private static async Task<(Host Host, ScriptedPages Pages)> Read(ManualClock? clock = null)
    {
        var pages = new ScriptedPages { Says = Page };
        var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true, listsClock: clock, windows: pages.Clock);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await pages.ForgetChecks(host);
        await host.Post("/api/airline/read", new { again = false });
        static bool Ready(JsonElement v) => At(v) == "ready" && Airline(v).TryGetProperty("list", out _);
        if (clock is null)
        {
            JsonElement lists = default;
            if (!await pages.Clock.Until(async () => Ready(lists = await Lists(host)), 30)) Assert.Fail($"not read: {lists}");
        }
        else
            for (var looks = 0; !Ready(await Lists(host)); looks++)
            {
                Assert.True(looks < 200, $"not read after {looks} looks: {await Lists(host)}");
                clock.Advance(WayPoint.Core.Booking.Lists.AirlineListWindow.Every);
                await host.Lists.LookAsync();
            }
        // The worker's turn on the reading's end, which opens the events' window after it: a window counted from here on is the test's.
        await host.Command((_, _) => true);
        return (host, pages);
    }

    // The whole way: the program, the real hidden window and the invented pages.

    private sealed class BrowserFolder : IDisposable
    {
        public TempFolder Folder { get; } = new();

        public void Dispose()
        {
            for (var i = 0; i < 40; i++)
            {
                try { Folder.Dispose(); return; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(250); }
            }
        }
    }

    private static async Task<JsonElement> ReadAll(Host host)
    {
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Post("/api/airline/read", new { again = false });
        return await Until(host, v => At(v) == "ready");
    }

    private static Task<(HttpStatusCode, JsonElement)> Switch(Host host, string id = "902", string name = "Sample Air") =>
        host.Post("/api/airline/switch", new { id, name });

    /// <summary>The usernames are in no view, state, log or file of wayPoint's; the airlines' names are in no log.</summary>
    private static async Task NothingPersonal(Host host)
    {
        var said = host.Log.Append(await host.Http.GetStringAsync("/api/state")).Append(await host.Http.GetStringAsync("/api/airline/lists")).ToList();
        Assert.DoesNotContain(said, t => Usernames.Any(t.Contains) || t.Contains("Personname"));
        Assert.DoesNotContain(host.Log, l => l.Contains("Example Air") || l.Contains("Sample Air") || l.Contains("XEXB"));
        // Every file wayPoint writes, in every folder. Not the hidden window's browser profile: the browser itself caches there the
        // site's pages, whose header shows the username as any browser's cache would; wayPoint writes nothing into it.
        // It is the folder of that name, wherever the program keeps it (the replay keeps its own under replay).
        var profile = Path.DirectorySeparatorChar + WayPoint.App.WebViewPageHost.ProfileName + Path.DirectorySeparatorChar;
        var files = Directory.GetFiles(host.DataFolder, "*", SearchOption.AllDirectories)
            .Where(f => !f[host.DataFolder.Length..].Contains(profile, StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            string text;
            try
            {
                using var open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                text = new StreamReader(open, System.Text.Encoding.Latin1).ReadToEnd();
            }
            // The flight file's journal lives only while a save runs: gone since the folder was listed, it holds nothing.
            catch (FileNotFoundException) when (file.EndsWith("-journal", StringComparison.Ordinal)) { continue; }
            Assert.False(Usernames.Any(text.Contains), file);
        }
    }

    [RuntimeFact]
    public async Task The_switch_reads_the_new_airlines_flights_and_forgets_the_old_airport()
    {
        using var ui = new UiThread();
        using var folder = new BrowserFolder();
        // On the PC's own clock: between the switch and the reading after it this test has to see the airport gone.
        await using var host = await Host.Start(new PumpedSource(), folder: folder.Folder, post: ui.Post, bookPage: "airlines", booksForMe: true);
        var view = await ReadAll(host);
        Assert.Equal(("Example Air", "select", 2), (Airline(view).GetProperty("name").GetString(), Airline(view).GetProperty("from").GetString(), Airline(view).GetProperty("choices").GetInt32()));
        static string? Airport(JsonElement state) =>
            state.TryGetProperty("airlineAirport", out var a) && a.ValueKind == JsonValueKind.Object ? a.GetProperty("icao").GetString() : null;
        Assert.Equal("XEXA", Airport(await host.State()));
        // Reading looked at the choice page and pressed nothing on it.
        Assert.Empty(host.FakeBooking.Presses);

        var (status, _) = await Switch(host);
        Assert.Equal(HttpStatusCode.Accepted, status);
        await Until(host, v => SwitchAt(v) == "done");
        // The old airline's airport is forgotten at once; the reading that follows takes at least the seconds a list needs to settle.
        Assert.Null(Airport(await host.State()));
        view = await Until(host, v => SwitchAt(v) == "done" && At(v) == "ready");
        Assert.Equal(("Sample Air", "select"), (Airline(view).GetProperty("name").GetString(), Airline(view).GetProperty("from").GetString()));
        Assert.Equal([false, true], Airline(view).GetProperty("list").EnumerateArray().Select(c => c.GetProperty("current").GetBoolean()));
        Assert.All(view.GetProperty("flights").EnumerateArray(), f => Assert.Equal("Sample Air", f.GetProperty("operator").GetString()));
        // One press, on the picked card's own button: its text is the username there.
        Assert.Equal(["EXB0001"], host.FakeBooking.Presses);
        // The new airline's list says its own.
        Assert.Equal("XEXA", Airport(await host.State()));
        Assert.Contains(host.Log, l => l == "airline switch: Done");

        // The airline already active: nothing is pressed, and the lists are read again.
        (status, _) = await Switch(host);
        Assert.Equal(HttpStatusCode.Accepted, status);
        await Until(host, v => SwitchAt(v) == "already" && At(v) == "ready");
        Assert.Equal(["EXB0001"], host.FakeBooking.Presses);
        await NothingPersonal(host);
    }

    [RuntimeFact]
    public async Task The_username_is_in_no_view_log_or_file()
    {
        using var ui = new UiThread();
        using var folder = new BrowserFolder();
        await using var host = await Host.Start(new PumpedSource(), folder: folder.Folder, post: ui.Post, quick: true, bookPage: "one-airline", booksForMe: true);
        var view = await ReadAll(host);
        // One airline: named, and nothing to choose.
        Assert.Equal(("Example Air", 1, 1), (Airline(view).GetProperty("name").GetString(), Airline(view).GetProperty("choices").GetInt32(),
            Airline(view).GetProperty("list").GetArrayLength()));
        await NothingPersonal(host);
        Assert.Empty(host.FakeBooking.Presses);
    }

    [RuntimeFact]
    public async Task Take_me_back_is_never_pressed()
    {
        using var ui = new UiThread();
        using var folder = new BrowserFolder();
        await using var host = await Host.Start(new PumpedSource(), folder: folder.Folder, post: ui.Post, quick: true, bookPage: "airline-changed", booksForMe: true);
        var view = await ReadAll(host);
        // The changed page was left for the route list: the flights and the airlines are read.
        Assert.Equal((2, "Example Air"), (view.GetProperty("flights").GetArrayLength(), Airline(view).GetProperty("name").GetString()));
        Assert.Empty(host.FakeBooking.Presses);
        Assert.Equal(0, host.FakeBooking.TakeMeBack);
        Assert.Contains(host.Log, l => l == "airline lists: changed elsewhere");
    }

    [RuntimeFact]
    public async Task A_pick_that_lands_on_the_changed_page_goes_on_to_the_routes_and_is_done()
    {
        using var ui = new UiThread();
        using var folder = new BrowserFolder();
        await using var host = await Host.Start(new PumpedSource(), folder: folder.Folder, post: ui.Post, quick: true, bookPage: "airlines-changed-after-pick", booksForMe: true);
        await ReadAll(host);
        Assert.Equal(HttpStatusCode.Accepted, (await Switch(host)).Item1);
        var view = await Until(host, v => SwitchAt(v) == "done" && At(v) == "ready");
        Assert.Equal("Sample Air", Airline(view).GetProperty("name").GetString());
        // One press, on the card; the changed page was left for the route list and its button never pressed.
        Assert.Equal(["EXB0001"], host.FakeBooking.Presses);
        Assert.Equal(0, host.FakeBooking.TakeMeBack);
        Assert.Contains(host.Log, l => l == "airline switch: Done");
        await NothingPersonal(host);
    }

    [RuntimeTheory]
    [InlineData("airlines-open-booking", "bookingOpen")]
    [InlineData("airlines-silent", "notConfirmed")]
    public async Task A_switch_that_can_not_be_made_says_why(string mode, string said)
    {
        using var ui = new UiThread();
        using var folder = new BrowserFolder();
        await using var host = await Host.Start(new PumpedSource(), folder: folder.Folder, post: ui.Post, quick: true, bookPage: mode, booksForMe: true);
        await ReadAll(host);
        Assert.Equal(HttpStatusCode.Accepted, (await Switch(host)).Item1);
        await Until(host, v => SwitchAt(v) == said && At(v) == "ready");
        // With a booking open nothing is pressed; a press that nothing came of is made once and never again.
        Assert.Equal(said == "bookingOpen" ? [] : ["EXB0001"], host.FakeBooking.Presses);
        Assert.Equal(0, host.FakeBooking.Created);
    }

    [RuntimeFact]
    public async Task An_airline_page_wayPoint_cant_read_offers_no_switch_and_presses_nothing()
    {
        using var ui = new UiThread();
        using var folder = new BrowserFolder();
        await using var host = await Host.Start(new PumpedSource(), folder: folder.Folder, post: ui.Post, quick: true, bookPage: "airlines-unreadable", booksForMe: true);
        var view = await ReadAll(host);
        Assert.Equal("badCard", Airline(view).GetProperty("why").GetString());
        Assert.False(Airline(view).TryGetProperty("list", out _));
        var (status, answer) = await Switch(host);
        Assert.Equal((HttpStatusCode.Conflict, "lists-changed"), (status, answer.Code()));
        Assert.Empty(host.FakeBooking.Presses);
    }

    /// <summary>The tests without the real browser: they run beside all others.</summary>
    public sealed class WithoutBrowser
    {
        [Fact]
        public async Task An_id_that_is_not_in_the_list_is_refused_before_a_window_opens()
        {
            var (host, pages) = await Read();
            await using var _ = host;
            var view = await Lists(host);
            Assert.Equal([("901", "Example Air", "XEXA", true), ("902", "Sample Air", "XEXB", false)],
                Airline(view).GetProperty("list").EnumerateArray().Select(c => (c.GetProperty("id").GetString(), c.GetProperty("name").GetString(),
                    c.GetProperty("prefix").GetString(), c.GetProperty("current").GetBoolean())));
            var opened = pages.Windows.Count;
            foreach (var (body, status, code) in new (object, HttpStatusCode, string)[]
            {
                (new { id = "903", name = "Sample Air" }, HttpStatusCode.Conflict, "lists-changed"),
                (new { id = "902", name = "Sample Air Two" }, HttpStatusCode.Conflict, "lists-changed"),
                (new { id = "9 02", name = "Sample Air" }, HttpStatusCode.BadRequest, "bad-code"),
                (new { id = "902\");x(\"", name = "Sample Air" }, HttpStatusCode.BadRequest, "bad-code"),
                (new { id = "902" }, HttpStatusCode.BadRequest, "bad-code"),
                (new { }, HttpStatusCode.BadRequest, "bad-code"),
            })
            {
                var (said, answer) = await host.Post("/api/airline/switch", body);
                Assert.Equal((status, code), (said, answer.Code()));
            }
            await host.Command((_, _) => true);
            Assert.Equal(opened, pages.Windows.Count);
            // A flight open: refused as every reading is.
            await host.Ok("/api/flights", new { scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00" });
            await host.Command((_, _) => true);
            opened = pages.Windows.Count;
            var (open, refused) = await host.Post("/api/airline/switch", new { id = "902", name = "Sample Air" });
            Assert.Equal((HttpStatusCode.Conflict, "flight-open"), (open, refused.Code()));
            await host.Command((_, _) => true);
            Assert.Equal(opened, pages.Windows.Count);
        }

        [Fact]
        public async Task A_second_pick_while_a_switch_runs_is_refused_and_opens_nothing()
        {
            // The window's clock stands while the picks are made, so the switch is still at work however slow the PC.
            var (host, pages) = await Read(new ManualClock());
            await using var _ = host;
            var opened = pages.Windows.Count;
            Assert.Equal(HttpStatusCode.Accepted, (await host.Post("/api/airline/switch", new { id = "902", name = "Sample Air" })).Item1);
            foreach (var body in new[] { new { id = "902", name = "Sample Air" }, new { id = "901", name = "Example Air" } })
            {
                var (status, answer) = await host.Post("/api/airline/switch", body);
                Assert.Equal((HttpStatusCode.Conflict, "switch-busy"), (status, answer.Code()));
            }
            await host.Command((_, _) => true);
            // The one switch window, still at work.
            Assert.Equal(opened + 1, pages.Windows.Count);
            Assert.False(pages.Window.Closed);
        }

        /// <summary>The switch has no question before its press, so it has to be over by the answer.</summary>
        [Theory]
        [InlineData("airline/window")]
        [InlineData("airline")]
        [InlineData("airline/skip")]
        public async Task A_switch_is_over_before_the_setting_that_ends_it_answers(string step)
        {
            var (host, pages) = await Read(new ManualClock());
            await using var _ = host;
            Assert.Equal(HttpStatusCode.Accepted, (await Switch(host)).Item1);
            var window = pages.Window;
            Assert.True(host.Lists.Switching);
            await WindowPressTakenBackTests.Saved(host, step, version => step switch
            {
                "airline/window" => new { on = false, version },
                "airline" => new { value = "other.example", version },
                _ => new { version },
            }, () =>
            {
                Assert.Equal((false, true), (host.Lists.Switching, window.Closed));
                return Task.CompletedTask;
            });
        }

        [Fact]
        public async Task A_switch_never_cuts_short_a_reading_whose_window_the_pilot_looks_at()
        {
            var (host, pages) = await Read();
            await using var _ = host;
            await host.Post("/api/airline/read", new { again = true });
            await host.Command((_, _) => true);
            var reading = pages.Window;
            // The site's check stands before the page: the reading waits for the pilot, who is shown the window.
            reading.Check = true;
            Assert.Equal(HttpStatusCode.Accepted, (await host.Post("/api/airline/show", new { })).Item1);
            // The reading sees the check before the switch is asked for.
            int Looks() { lock (reading.Commands) return reading.Commands.Count; }
            var before = Looks();
            await host.Pass(1);
            Assert.True(Looks() > before, "no look saw the check");
            var (status, answer) = await host.Post("/api/airline/switch", new { id = "902", name = "Sample Air" });
            Assert.Equal((HttpStatusCode.Conflict, "window-open"), (status, answer.Code()));
            await host.Command((_, _) => true);
            Assert.Equal((reading, false), (pages.Window, reading.Closed));
            Assert.Null(SwitchAt(await Lists(host)));
        }

        [Fact]
        public async Task The_switch_route_refuses_a_foreign_origin_and_a_missing_token()
        {
            var pin = Pins.NewPin();
            var pages = new ScriptedPages { Says = Page };
            await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true, pin: pin);
            host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin));
            await host.SetUp();
            await host.Setup("airline", new { value = "airline.example" });
            await host.Post("/api/settings/phone", new { on = true });
            await pages.ForgetChecks(host);

            async Task Nothing(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/airline/switch") { Content = JsonContent.Create(new { id = "902", name = "Sample Air" }) };
                change?.Invoke(request);
                using var response = await client.SendAsync(request);
                Assert.Equal((status, code), (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonElement>()).Code()));
                await host.Command((_, _) => true);
                Assert.Empty(pages.Windows);
            }
            await Nothing(host.Http, HttpStatusCode.Forbidden, "origin-refused", r => r.Headers.Add("Origin", "http://evil.example"));
            await Nothing(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = $"evil.example:{host.Address.Port}");
            using var phone = host.PhoneClient();
            await Nothing(phone, HttpStatusCode.Unauthorized, "locked");
            // With all in order it reaches wayPoint, which holds no such airline yet.
            await Nothing(host.Http, HttpStatusCode.Conflict, "lists-changed");
        }
    }
}
