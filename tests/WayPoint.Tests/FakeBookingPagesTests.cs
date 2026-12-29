using WayPoint.Tests.Plugins;
using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

public sealed class FakeBookingPagesTests
{
    private const string Routes = "/phoenix/flight-center/routes", Form = "/phoenix/flight-center/dispatch/12/101";
    private static string Pages => Path.Combine(AppContext.BaseDirectory, "fixtures", "vamsys-page");

    private static FakeBookingPages Make(string mode, List<string>? made = null) =>
        new(Pages, mode, () => Support.T0, (number, _) => made?.Add(number));

    [Fact]
    public async Task It_listens_on_127_0_0_1_from_the_first_use_and_only_the_form_makes_a_booking()
    {
        List<string> made = [];
        await using var pages = Make("ok", made);
        Assert.Null(pages.Origin);
        var origin = pages.Start();
        Assert.Equal(("127.0.0.1", "http"), (origin.Host, origin.Scheme));
        using var http = new HttpClient { BaseAddress = origin };
        using var shown = await http.GetAsync(Routes);
        var policy = shown.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'none'", policy);
        Assert.Contains("connect-src 'self'", policy);
        var list = await shown.Content.ReadAsStringAsync();
        foreach (var decoy in new[] { "Cancel Booking", "Cancel &amp; Rebook", "Jumpseat", "Manual PIREP / File a Claim" })
        {
            Assert.Contains(decoy, list);
            Assert.Contains(decoy, await http.GetStringAsync(Form));
            Assert.Contains(decoy, await http.GetStringAsync("/phoenix/flight-center/booking/1"));
        }
        Assert.Equal(0, pages.Created);
        using var booked = await http.PostAsync(Form, null);
        Assert.Equal((1, "778899"), (pages.Created, Assert.Single(made)));
    }

    [Theory]
    [InlineData("booked", Routes, "Additional Booking", true)]
    [InlineData("elsewhere", Routes, "Flights From XEXC", true)]
    [InlineData("no-flight", Routes, "<td>XEXB / ", false)]
    [InlineData("no-aircraft", Form, "['X-OTHR XTWN']", true)]
    [InlineData("no-zone", Form, "Departure time (UTC)", false)]
    [InlineData("no-network", Form, "VATSIM", false)]
    [InlineData("not-ready", Form, "Ready to dispatch", false)]
    [InlineData("no-button", Form, "Create Booking", false)]
    [InlineData("callsign", Form, "XAMPLE9", true)]
    [InlineData("signed-out", Routes, "type=\"password\"", true)]
    [InlineData("choose-airline", Routes, "Choose your airline", true)]
    [InlineData("changed", Routes, "<table>", false)]
    public async Task Each_case(string mode, string path, string text, bool there)
    {
        await using var pages = Make(mode);
        using var http = new HttpClient { BaseAddress = pages.Start() };
        Assert.Equal(there, (await http.GetStringAsync(path)).Contains(text));
    }

    [Theory]
    [InlineData("robot")]
    [InlineData("signed-out-later")]
    public async Task The_new_cases_stop_once_and_then_go_the_normal_way(string mode)
    {
        await using var pages = Make(mode);
        using var http = new HttpClient { BaseAddress = pages.Start() };
        if (mode == "robot")
        {
            var check = await http.GetStringAsync(Routes);
            Assert.Contains("cf-turnstile", check);
            using var passed = await http.PostAsync("/robot", null);
            Assert.Contains("<table", await passed.Content.ReadAsStringAsync());
            return;
        }
        Assert.Contains("<table", await http.GetStringAsync(Routes));
        Assert.Contains("type=\"password\"", await http.GetStringAsync(Form));
        using var signedIn = await http.PostAsync("/sign-in", null);
        Assert.Contains("<table", await http.GetStringAsync(Routes));
        Assert.DoesNotContain("type=\"password\"", await http.GetStringAsync(Form));
    }

    [Fact]
    public async Task With_no_answer_the_start_page_never_answers()
    {
        await using var pages = Make("no-answer");
        using var http = new HttpClient { BaseAddress = pages.Start(), Timeout = TimeSpan.FromSeconds(2) };
        await Assert.ThrowsAsync<TaskCanceledException>(() => http.GetStringAsync(Routes));
    }

    [Fact]
    public async Task A_refusal_is_markup_shown_as_text_and_a_silent_page_answers_nothing()
    {
        await using var refused = Make("refused");
        using var http = new HttpClient { BaseAddress = refused.Start() };
        var page = await (await http.PostAsync(Form, null)).Content.ReadAsStringAsync();
        Assert.Contains("&lt;b&gt;Refused&lt;/b&gt;", page);
        await using var silent = Make("silent");
        using var other = new HttpClient { BaseAddress = silent.Start() };
        using var pressed = await other.PostAsync(Form, null);
        Assert.Equal((HttpStatusCode.NoContent, 0), (pressed.StatusCode, silent.Created));
    }

    [Fact]
    public void The_option_goes_with_the_fake_source_only_and_takes_known_cases()
    {
        Assert.Equal("silent", AppOptions.Parse(["--sim", "fake", "--fixture", "x", "--book-page", "silent"]).BookPage);
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--book-page", "ok"]));
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--sim", "fake", "--fixture", "x", "--book-page", "nope"]));
    }
}

/// <summary>The program, the real window and the invented pages together, hidden or not.</summary>
public sealed class BookingWholeWayTests
{
    private static async Task<string> Start(Host host, string scenario)
    {
        await host.SetUp();
        if (scenario == "vamsysVatsim") await host.Setup("vatsim", new { value = NetFacts.Cid });
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = true });
        var state = await host.Dispatched(new
        {
            scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        });
        return state.GetProperty("flight").GetProperty("id").GetString()!;
    }

    private static string Line(JsonElement state) =>
        state.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan").GetProperty("line").GetString()!;

    private static async Task Waited(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(60);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, "timed out");
            await Task.Delay(50);
        }
    }

    /// <summary>
    /// Every value of every table of the flight file. It is opened as the program opens it, though nothing is written: SQLite may take
    /// the journal of a save that is just being given up for one a crash left behind. A connection that may write looks again and
    /// goes on; a read-only one fails with "attempt to write a readonly database".
    /// </summary>
    private static string Stored(Host host)
    {
        using var db = new SqliteConnection($"Data Source={Path.Combine(host.DataFolder, "waypoint.sqlite")};Mode=ReadWrite;Pooling=False");
        db.Open();
        List<string> tables = [];
        using (var names = db.CreateCommand())
        {
            names.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
            using var r = names.ExecuteReader();
            while (r.Read()) tables.Add(r.GetString(0));
        }
        var all = new System.Text.StringBuilder();
        foreach (var table in tables)
        {
            using var rows = db.CreateCommand();
            rows.CommandText = $"SELECT * FROM \"{table}\"";
            using var r = rows.ExecuteReader();
            while (r.Read())
                for (var i = 0; i < r.FieldCount; i++)
                    all.Append(r.GetValue(i) is byte[] b ? System.Text.Encoding.UTF8.GetString(b) : Convert.ToString(r.GetValue(i))).Append('\n');
        }
        return all.ToString();
    }

    /// <summary>The aircraft list is opened before one is chosen.</summary>
    private const string Picker = "Search aircraft or registration…";
    private static readonly string[] Allowed = [Picker, "Dispatch", "Create Booking", "X-EXMP XTWN", "X-EXMP | XTWN", "Sign in", "Example Air"];

    private static FakeBookingPages Invented(string mode, List<string>? made = null) =>
        new(Path.Combine(AppContext.BaseDirectory, "fixtures", "vamsys-page"), mode, () => Support.T0, (number, _) => made?.Add(number));

    [Fact]
    public async Task The_choice_page_offers_two_invented_airlines_and_the_chosen_one_operates_the_flights()
    {
        await using var pages = Invented("choose-airline");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = pages.Start() };
        var choice = await http.GetStringAsync("/select");
        Assert.Contains("Example Air", choice);
        Assert.Contains("Sample Air", choice);
        using var chosen = await http.PostAsync("/select", new FormUrlEncodedContent([new("airline", "Sample Air")]));
        Assert.Equal(HttpStatusCode.Redirect, chosen.StatusCode);
        Assert.Contains("<td>Sample Air</td>", await http.GetStringAsync("/phoenix/flight-center/routes"));
    }

    [Fact]
    public async Task The_airlines_page_has_cards_stars_and_register_links()
    {
        await using var pages = Invented("airlines");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = pages.Start() };
        var choice = await http.GetStringAsync("/select");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(choice, "<div class=\"card\" data-airline-id="));
        Assert.Contains("data-airline-name=\"Sample Air\" data-airline-prefix=\"XEXB\" data-pilot-username=\"EXB0001\"", choice);
        Assert.Contains("wire:click=\"login(902, 'phoenix')\">EXB0001</button>", choice);
        Assert.Equal((2, 3, 1), (System.Text.RegularExpressions.Regex.Count(choice, "data-star-action=\"toggle\""),
            System.Text.RegularExpressions.Regex.Count(choice, "href=\"/register/"), System.Text.RegularExpressions.Regex.Count(choice, "id=\"clientSearchInput\"")));
        // A pick says the id; the dashboard's header then names the picked airline's username, and its flights are that airline's.
        Assert.Contains("EXA0000", await http.GetStringAsync("/phoenix"));
        using var picked = await http.PostAsync("/select?airline=902", null);
        Assert.Equal(HttpStatusCode.NoContent, picked.StatusCode);
        Assert.Contains("EXB0001", await http.GetStringAsync("/phoenix"));
        Assert.Contains("<td>Sample Air</td>", await http.GetStringAsync("/phoenix/flight-center/routes"));
        // One airline, and one card wayPoint can't read.
        await using var one = Invented("one-airline");
        using var oneHttp = new HttpClient { BaseAddress = one.Start() };
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(await oneHttp.GetStringAsync("/select"), "data-airline-id="));
        await using var bad = Invented("airlines-unreadable");
        using var badHttp = new HttpClient { BaseAddress = bad.Start() };
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(await badHttp.GetStringAsync("/select"), "data-airline-name="));
    }

    [Fact]
    public async Task The_changed_page_renders_once_on_the_way_to_the_routes()
    {
        await using var pages = Invented("airline-changed");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = pages.Start() };
        using var first = await http.GetAsync("/phoenix/flight-center/routes");
        Assert.Equal((HttpStatusCode.Redirect, "/phoenix/airline-changed"), (first.StatusCode, first.Headers.Location?.OriginalString));
        var changed = await http.GetStringAsync("/phoenix/airline-changed");
        Assert.Contains("<title>Virtual Airline Changed</title>", changed);
        Assert.Contains("You have changed Virtual Airlines", changed);
        Assert.Contains("id=\"take-me-back\">Take me back to Phoenix</button>", changed);
        // Its button has a handler of its own that tells the press apart.
        Assert.Contains("fetch('/take-me-back'", changed);
        Assert.Equal(0, pages.TakeMeBack);
        using (await http.PostAsync("/take-me-back", null)) { }
        Assert.Equal(1, pages.TakeMeBack);
        using var then = await http.GetAsync("/phoenix/flight-center/routes");
        Assert.Equal(HttpStatusCode.OK, then.StatusCode);
    }

    [Fact]
    public async Task The_picker_writes_registration_and_type_and_marks_one_booked_and_a_booking_names_its_flight()
    {
        List<string> made = [];
        await using var pages = Invented("ok", made);
        using var http = new HttpClient { BaseAddress = pages.Start() };
        const string Form = "/phoenix/flight-center/dispatch/12/101";
        Assert.Contains("['X-EXMP | XTWN', 'X-OTHR | XTWN | booked']", await http.GetStringAsync(Form));
        Assert.Null(pages.BookedFlight);
        using var booked = await http.PostAsync(Form, null);
        Assert.Equal("XAMPLE101", pages.BookedFlight);
    }

    [Fact]
    public async Task The_plan_vamsys_makes_for_a_booking_carries_the_booked_flight()
    {
        var source = SimBriefPlugged.Played(() => null,
            booked: () => ("778899", Support.T0), bookedFlight: () => "XAMPLE101");
        var id = new WayPoint.Core.Setup.PlannerId(WayPoint.Core.Setup.PlannerIdKind.Username, "example-pilot");
        var plan = Assert.IsType<PlanAnswer.Got>(await source.ReadLatestAsync(id, default)).Plan;
        Assert.Equal(("XAMPLE", "101", "vamsys-778899"), (plan.Airline, plan.FlightNumber, plan.StaticId));
    }

    /// <summary>The real windows, with a count of the looks at the airline's page that the page has answered.</summary>
    private sealed class CountedPages : IPageWindowHost
    {
        public CountedPages(string folder, Action<Action> post) => _real = new(folder, post, Opener, localOnly: true);

        /// <summary>What a click in a window would have opened in the pilot's browser.</summary>
        public RecordingUrlOpener Opener { get; } = new();
        private readonly WebViewPageHost _real;
        private int _looks, _opened;
        public int Opened => Volatile.Read(ref _opened);

        public Func<bool> MayShow { get => _real.MayShow; set => _real.MayShow = value; }
        public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
        {
            Interlocked.Increment(ref _opened);
            return new Window(this, _real.Open(request, ended));
        }
        public void Dispose() => _real.Dispose();

        /// <summary>
        /// To show that nothing more happens: that many more looks were answered. Time alone may pass without one on a busy PC.
        /// The window looks every 0.5 s of its own time, so the looks also take the time a wait would. It ends at a press as well: a
        /// window that booked looks no more, and the test is to say what was pressed.
        /// </summary>
        public async Task Looks(int more, FakeBookingPages site)
        {
            var enough = Volatile.Read(ref _looks) + more;
            await Waited(() => Volatile.Read(ref _looks) >= enough || site.Presses.Count > 0);
        }

        private sealed class Window(CountedPages pages, IPageWindow real) : IPageWindow
        {
            public async Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
            {
                var answer = await real.AskAsync(command, acts, document);
                // Only a look of the booking's window: the other windows' looks have commands of their own.
                if (answer?.Json is not null && (command == BookingCommand.LookOnly || command.StartsWith(Look, StringComparison.Ordinal))) Interlocked.Increment(ref pages._looks);
                return answer;
            }

            public void Go(Uri address) => real.Go(address);
            public void Front() => real.Front();
            public void Hide() => real.Hide();
            public void Close() => real.Close();
        }

        private const string Look = """{"do":"look","from":"XEXA","to":"XEXB",""";
    }

    /// <summary>The tests in the real browser: they run in one of the lanes, as every test on the WebView2 runtime does.</summary>
    [Collection(WebView2Tests.Changes)]
    public sealed class InTheBrowser
    {
        [RuntimeFact]
        public async Task With_the_switch_off_the_window_opens_for_the_pilot_and_presses_nothing()
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            var pages = new CountedPages(folder.Path, ui.Post);
            await using var host = await Host.Start(new PumpedSource(), folder: folder, pages: pages, quick: true);
            await host.SetUp();
            await host.Setup("airline", new { value = "airline.example" });
            var state = await host.Dispatched(new
            {
                scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
            });
            // Off is left out of what the page is sent.
            Assert.False(state.GetProperty("setup").TryGetProperty("bookForMe", out var on) && on.GetBoolean());
            await Waited(() => host.Log.Any(l => l.StartsWith("vAMSYS window: page ", StringComparison.Ordinal)));
            await pages.Looks(12, host.FakeBooking);
            Assert.Empty(host.Opener.Opened);
            Assert.Empty(pages.Opener.Opened);
            Assert.Empty(host.FakeBooking.Presses);
            Assert.Equal(0, host.FakeBooking.Created);
        }

        [RuntimeFact]
        public async Task One_press_across_a_restart_and_a_repeated_Start()
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            string id;
            await using (var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "silent", booksForMe: true))
            {
                id = await Start(host, "vamsysOffline");
                await host.Until(s => Line(s).Contains("pressed Create Booking"), 60);
                // The click is reported after the line is said.
                await Waited(() => host.FakeBooking.Presses.Contains("Create Booking"));
                Assert.Single(host.FakeBooking.Presses, p => p == "Create Booking");
            }

            var pages = new CountedPages(folder.Path, ui.Post);
            await using var again = await Host.Start(new PumpedSource(), folder: folder, pages: pages, quick: true, booksForMe: true);
            var state = await again.Until(s => s.GetProperty("flight").ValueKind == JsonValueKind.Object);
            Assert.Equal(id, state.GetProperty("flight").GetProperty("id").GetString());
            Assert.Equal("wayPoint pressed Create Booking once and can't tell if it was booked. Press Try again: wayPoint only looks for the booking.", Line(state));
            Assert.Equal(0, pages.Opened);
            var (status, _) = await again.Post("/api/flights", new
            {
                scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
            });
            Assert.Equal(HttpStatusCode.Conflict, status);
            await again.Ok($"/api/flights/{id}/plan/open");
            // The second window did load: without this a window that never opens would pass.
            await Waited(() => again.Log.Contains("vAMSYS window: page /phoenix/flight-center/routes"));
            await pages.Looks(16, again.FakeBooking);
            Assert.Empty(again.FakeBooking.Presses);
            Assert.Equal(0, again.FakeBooking.Created);
        }

        /// <summary>A1-R1 on the real pages: no answer comes, the list never shows the booking, and "Try again" is pressed three times.</summary>
        [RuntimeFact]
        public async Task Try_again_three_times_after_a_press_without_an_answer_presses_once()
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "silent", booksForMe: true);
            var id = await Start(host, "vamsysOffline");
            await host.Until(s => Line(s).Contains("can't tell if it was booked"), 100);
            for (var i = 0; i < 3; i++)
            {
                Assert.Contains("looks for the booking", Line(await host.Ok($"/api/flights/{id}/booking/retry")));
                await host.Until(s => Line(s).StartsWith("vAMSYS shows no booking yet."), 60);
            }
            Assert.Single(host.FakeBooking.Presses, p => p == "Create Booking");
            Assert.Equal(0, host.FakeBooking.Created);
        }

        /// <summary>A2b-R4 and R5 on the real pages: after "No booking there" wayPoint looks first, and presses once more and not twice.</summary>
        [RuntimeFact]
        public async Task After_No_booking_there_it_presses_once_more()
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "silent", booksForMe: true);
            var id = await Start(host, "vamsysOffline");
            await host.Until(s => Line(s).Contains("can't tell if it was booked"), 100);
            await host.Ok($"/api/flights/{id}/booking/retry");
            var looked = await host.Until(s => Line(s).StartsWith("vAMSYS shows no booking yet."), 60);
            var press = looked.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan").GetProperty("openPress").GetProperty("at").GetString();
            await host.Ok($"/api/flights/{id}/booking/none", new { press });
            Assert.Single(host.FakeBooking.Presses, p => p == "Create Booking");
            await host.Ok($"/api/flights/{id}/plan/open");
            await host.Until(s => Line(s).Contains("can't tell if it was booked"), 100);
            await host.Ok($"/api/flights/{id}/booking/retry");
            await host.Until(s => Line(s).StartsWith("vAMSYS shows no booking yet."), 60);
            Assert.Equal(2, host.FakeBooking.Presses.Count(p => p == "Create Booking"));
        }

        /// <summary>A2a-R1 on the real pages: press, no answer, Cancel, and Dispatch again on the same route, on another, and after a restart.</summary>
        [RuntimeFact]
        public async Task Cancel_and_a_new_Dispatch_after_a_press_without_an_answer_press_once()
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            async Task Dispatched(Host host, string from, string to)
            {
                var id = (await host.Dispatched(new
                {
                    scenario = "vamsysOffline", from, to, registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
                })).GetProperty("flight").GetProperty("id").GetString()!;
                await host.Until(s => Line(s).StartsWith("Not in vAMSYS yet: XEXA to XEXB, "), 60);
                await host.Ok($"/api/flights/{id}/cancel");
            }
            await using (var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "silent", booksForMe: true))
            {
                var id = await Start(host, "vamsysOffline");
                await host.Until(s => Line(s).Contains("can't tell if it was booked"), 100);
                await host.Ok($"/api/flights/{id}/cancel");
                await Dispatched(host, "XEXA", "XEXB");
                await Dispatched(host, "XEXC", "XEXD");
                Assert.Single(host.FakeBooking.Presses, p => p == "Create Booking");
            }
            await using var again = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, booksForMe: true);
            await Dispatched(again, "XEXA", "XEXB");
            Assert.Empty(again.FakeBooking.Presses);
            Assert.Equal(0, again.FakeBooking.Created);
        }

        [RuntimeTheory]
        [InlineData("vamsysOffline", "ok")]
        [InlineData("vamsysVatsim", "ok")]
        [InlineData("vamsysOffline", "callsign")]
        public async Task The_whole_way(string scenario, string mode)
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: mode, booksForMe: true);
            var id = await Start(host, scenario);
            var state = await host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind != JsonValueKind.Null, 90);
            Assert.Equal("seen", state.GetProperty("flight").Ask("makePlan"));
            Assert.Equal(1, host.FakeBooking.Created);
            Assert.Contains("BookingSeen", host.Reasons());
            Assert.Equal(scenario == "vamsysVatsim" ? ["Dispatch", Picker, "X-EXMP | XTWN", "VATSIM", "Create Booking"]
                : ["Dispatch", Picker, "X-EXMP | XTWN", "Create Booking"], host.FakeBooking.Presses);
            Assert.Empty(host.Opener.Opened);
            // What was only read on the page is not stored.
            var stored = Stored(host);
            Assert.Contains("XEXA", stored);
            // (The plan read after the booking has a callsign of its own, so only a different one tells the two apart.)
            if (mode == "callsign") Assert.DoesNotContain("XAMPLE9", stored);
            // Steps and pages only: no number, no airport, no host.
            Assert.DoesNotContain(host.Log, l => l.Contains("778899") || l.Contains("XEXA") || l.Contains("X-EXMP")
                || l.Contains("127.0.0.1:" + host.FakeBooking.Origin!.Port));
            Assert.Contains(host.Log, l => l == "vAMSYS window: page /phoenix/flight-center/booking/…");
        }
    }

    /// <summary>The cases that stop: a class of their own, so they run in another lane.</summary>
    [Collection(WebView2Tests.Cases)]
    public sealed class StopsInTheBrowser
    {
        [RuntimeTheory]
        [InlineData("signed-out", "not signed in to vAMSYS")]
        [InlineData("choose-airline", "asks which airline")]
        [InlineData("booked", "already has a booking open")]
        // Security a: also while the menu that says it is folded away.
        [InlineData("open-booking", "already has a booking open")]
        [InlineData("elsewhere", "vAMSYS has you at XEXC. Press Look at vAMSYS, jumpseat there, then press Try again.")]
        [InlineData("no-flight", "lists no flight XEXA to XEXB")]
        [InlineData("two-flights", "more than one flight")]
        [InlineData("no-aircraft", "offers no aircraft X-EXMP")]
        [InlineData("two-aircraft", "offers more than one X-EXMP")]
        [InlineData("time-jumps", "Departure time is 2026-01-10 10:05")]
        [InlineData("no-zone", "can't tell the time zone")]
        [InlineData("no-network", "Network is Offline")]
        [InlineData("not-ready", "does not say Ready to dispatch")]
        [InlineData("refused", "vAMSYS says: <b>Refused</b> by the invented airline")]
        [InlineData("no-button", "can't find Create Booking")]
        [InlineData("changed", "doesn't know the page")]
        [InlineData("silent", "can't tell if it was booked")]
        public async Task Each_case_stops_with_its_line_and_presses_nothing_else(string mode, string line)
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: mode, booksForMe: true);
            await Start(host, mode == "no-network" ? "vamsysVatsim" : "vamsysOffline");
            JsonElement state = default;
            try { state = await host.Until(s => Line(s).Contains(line), 100); }
            // Which other stop was said, and by which steps, is what tells a failure apart.
            catch (Exception) { Assert.Fail($"{Line(await host.State())}\n{string.Join('\n', host.Log)}\n{string.Join(',', host.FakeBooking.Presses)}"); }
            Assert.Equal(0, host.FakeBooking.Created);
            Assert.All(host.FakeBooking.Presses, press => Assert.Contains(press, Allowed));
            var clicked = host.FakeBooking.Presses.Count(p => p == "Create Booking");
            Assert.Equal(mode is "refused" or "silent" ? 1 : 0, clicked);
            if (mode == "refused")
            {
                Assert.DoesNotContain(host.Log, l => l.Contains("Refused</b>"));
                Assert.DoesNotContain("invented airline", Stored(host));
            }
            Assert.Equal("stopped", state.GetProperty("flight").GetProperty("asks").EnumerateArray()
                .Single(a => a.GetProperty("id").GetString() == "makePlan").GetProperty("window").GetString());
        }
    }
}
