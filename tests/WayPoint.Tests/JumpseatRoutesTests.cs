using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Lock;
using WayPoint.Core.Outside;

namespace WayPoint.Tests;

/// <summary>The jumpseat through the program, with windows that only record: when it may begin, and what its result needs.</summary>
public sealed class JumpseatRoutesTests
{
    private const string Busy = "wayPoint is jumpseating in vAMSYS. It takes about a minute.";

    /// <summary>The airline's pages as both readers see them: the list departs from where vAMSYS has the pilot, the box is open.</summary>
    internal sealed class Airline : IAsyncDisposable
    {
        public Host Host = null!;
        public readonly ScriptedPages Pages = new();
        /// <summary>Where vAMSYS has the pilot; null: it does not say. Submit moves them when it works.</summary>
        public volatile string? At = "XEXB";
        public volatile bool Works = true, Known = true, SignedOut, SaysSo, Listless, Declines, Slow, Booking, Boxless;
        /// <summary>The username in the page's header: the airline the site is open at.</summary>
        public volatile string? Pilot = Mark;
        public const string Mark = "MARK777";
        public volatile string? Message;
        /// <summary>The pilot's airlines on the choice page; null: it shows none.</summary>
        public volatile object? Airlines;
        /// <summary>Airports the list offers for what was typed; with any, none is chosen yet.</summary>
        public volatile int Matches;
        /// <summary>How many notices stand before every page but the choice.</summary>
        public volatile int Unread;
        public Action Pressing = () => { };

        public static async Task<Airline> Open(TempFolder? folder = null, bool read = true, OutsideCalls? outside = null, string? pin = null, bool setUp = false, double later = 0)
        {
            var a = new Airline();
            a.Pages.Clock.Advance(TimeSpan.FromMinutes(later));
            a.Pages.Says = a.Page;
            a.Host = await Host.Start(new PumpedSource(), folder: folder, pages: a.Pages, booksForMe: true, outside: outside, pin: pin, windows: a.Pages.Clock);
            if (pin is not null) a.Host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(a.Host, pin));
            if (read || setUp)
            {
                await a.Host.SetUp();
                await a.Host.Setup("airline", new { value = "airline.example" });
                if (read) await a.Read();
            }
            await a.Pages.ForgetChecks(a.Host);
            return a;
        }

        private object Page(Uri address)
        {
            var window = Pages.Windows.LastOrDefault(w => w.Request.Title == "Jumpseat in vAMSYS · wayPoint");
            var pressed = window is { Closed: false } && Count(window, "press!") > 0;
            if (pressed && Works && !Declines) At = Listless ? null : "XEXA";
            if (window is { Closed: false } && Count(window, "check") > 0) Pressing();
            var now = At;
            return new
            {
                ready = true, origin = 1, host = address.Authority, path = address.AbsolutePath, signIn = SignedOut, pilot = Pilot, same = Pilot == Mark, robot = false, done = !(pressed && Declines),
                // As the list is read.
                notices = Unread > 0 ? new { said = true, listed = true, unread = Unread } : null, listRead = !Slow && Unread == 0, more = false, pageSize = false, mark = "1", from = (string?)null,
                rows = now is null || Unread > 0 ? [] : new[]
                {
                    new { to = "XEXD", from = now, flight = "XMP12", @operator = "Example Air", types = "XTWN", departs = "10:05", arrives = "12:05", duration = "2:00", days = "Daily", zones = new[] { "UTC" } },
                },
                passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(), chosen = Matches > 0 ? null : "XEXA", choices = (int?)null,
                cards = Array.Empty<object>(), lines = new[] { "Events" }, airlines = address.AbsolutePath == "/select" ? Airlines : null,
                // As the jumpseat is.
                booking = Booking, buttons = Boxless ? 0 : 1, box = !Boxless && !(pressed && (Works || SaysSo)), known = Known, at = now ?? "XEXB", search = Matches > 0, loading = false, options = Matches, matches = Matches,
                messages = pressed && Message is { } m ? new[] { m } : [], arrived = pressed && SaysSo ? "XEXA" : null, menu = pressed && SaysSo ? "XEXA" : now,
            };
        }

        public static int Count(ScriptedWindow window, string command) { lock (window.Commands) return window.Commands.Count(c => c == command); }

        public async Task Read()
        {
            await Host.Post("/api/airline/read", new { again = true });
            await For(async () => (await Host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("at").GetString(), "ready");
        }

        /// <summary>The reading under way, or the next one, is there.</summary>
        public Task Ready() => For(async () => (await Host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("at").GetString(), "ready");

        /// <summary>The windows look only in here: between two of these their time stands, however long a test takes there.</summary>
        public async Task For(Func<Task<string?>> what, string at)
        {
            string? last = null;
            if (await Pages.Clock.Until(async () => (last = await what()) == at, 50)) return;
            Assert.Fail($"{last} and not {at}\n{string.Join('\n', Host.Log)}");
        }

        public async Task<JsonElement?> View() => (await Host.State()).TryGetProperty("jumpseat", out var view) ? view : null;
        public Task Until(string at) => For(async () => (await View())?.GetProperty("at").GetString(), at);
        public async Task<(HttpStatusCode, string)> Press(string icao = "XEXA", bool notThrough = false, string path = "/api/airline/jumpseat")
        {
            var (status, body) = await Host.Post(path, new { icao, notThrough });
            return (status, status == HttpStatusCode.Accepted ? "" : body.Code());
        }
        public async Task<string> Refusal(string icao) => (await Host.Post("/api/airline/jumpseat", new { icao, notThrough = false })).Item2.GetProperty("error").GetProperty("message").GetString()!;
        public async Task<(string?, string?)> NextFrom() => (await Host.State()).GetProperty("suggestion") is var next ? (next.GetProperty("why").GetString(), next.GetProperty("from").GetString()) : default;
        public async Task Begin(string icao = "XEXA") => Assert.Equal((HttpStatusCode.Accepted, ""), await Press(icao));

        public IReadOnlyList<ScriptedWindow> Windows => Pages.Windows.Where(w => w.Request.Title == "Jumpseat in vAMSYS · wayPoint").ToList();
        public int Submits => Windows.Sum(w => Count(w, "press!"));
        public string File => Directory.GetFiles(Folder, "jumpseat.json", SearchOption.AllDirectories).SingleOrDefault() ?? "";
        public string Folder => Host.DataFolder;
        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }

    [Fact]
    public async Task Pressed_once_written_down_first_and_done_by_a_reading_begun_after_it()
    {
        await using var a = await Airline.Open();
        string? written = null;
        a.Pressing = () => written ??= a.Submits > 0 ? File.ReadAllText(a.File) : null;
        await a.Begin();
        Assert.Equal("working", (await a.View())!.Value.GetProperty("at").GetString());
        await a.Until("done");
        Assert.Equal(1, a.Submits);
        Assert.Equal(("noWayBack", "XEXA"), await a.NextFrom());
        // Written before the click was asked for: airline, airport, time and step, and gone once the result is known.
        using var press = JsonDocument.Parse(written!);
        Assert.Equal(["host", "icao", "at", "step"], press.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(("airline.example", "XEXA", "pressed"), (press.RootElement.GetProperty("host").GetString(), press.RootElement.GetProperty("icao").GetString(), press.RootElement.GetProperty("step").GetString()));
        Assert.Equal("", a.File);
        Assert.Equal("XEXA", (await a.Host.State()).GetProperty("airlineAirport").GetProperty("icao").GetString());
        Assert.Equal(0, a.Windows.Single().Fronts);
        Assert.DoesNotContain(a.Host.Log, l => l.Contains("airline.example"));
    }

    [Fact]
    public async Task The_press_for_the_notices_a_jumpseat_waits_for_shows_its_own_window_and_opens_no_other()
    {
        await using var a = await Airline.Open();
        a.Unread = 2;
        await a.Begin();
        await a.Until("noticesFirst");
        var (windows, agains) = (a.Pages.Windows.Count, a.Windows.Single().Agains);
        Assert.Equal(HttpStatusCode.Accepted, (await a.Host.Post("/api/airline/notices", new { })).Item1);
        Assert.Equal((windows, agains + 1, false, 0), (a.Pages.Windows.Count, a.Windows.Single().Agains, a.Windows.Single().Closed, a.Submits));
    }

    [Theory]
    [InlineData("OTHER42")]
    [InlineData(null)]
    public async Task Under_another_username_or_none_nothing_is_pressed_also_at_the_same_airport(string? pilot)
    {
        await using var a = await Airline.Open();
        a.Pilot = pilot;
        await a.Begin();
        await a.Until("otherAirline");
        Assert.Equal((0, "", true), (a.Submits, a.File, a.Windows.Single().Closed));
        // The flights are read again, and the words stay.
        await a.For(() => Task.FromResult(a.Pages.Windows.Count >= 3 ? "read" : null), "read");
        await a.Ready();
        Assert.Equal("otherAirline", (await a.View())!.Value.GetProperty("at").GetString());
    }

    [Fact]
    public async Task Another_airline_at_the_press_itself_leaves_no_record()
    {
        await using var a = await Airline.Open();
        a.Pressing = () => { if (a.Submits > 0) (a.Pilot, a.Declines) = ("OTHER42", true); };
        await a.Begin();
        await a.Until("otherAirline");
        Assert.Equal("", a.File);
    }

    [Fact]
    public async Task From_another_airport_than_Fly_showed_nothing_is_pressed()
    {
        await using var a = await Airline.Open();
        a.At = "XEXC";
        await a.Begin();
        await a.Until("elsewhere");
        Assert.Equal((0, "vAMSYS has you at XEXC, not XEXB, so wayPoint pressed nothing."), (a.Submits, (await a.View())!.Value.GetProperty("says").GetString()));
        await a.For(async () => (await a.Host.State()).GetProperty("airlineAirport").GetProperty("icao").GetString(), "XEXC");
        Assert.Equal("elsewhere", (await a.View())!.Value.GetProperty("at").GetString());
    }

    [Fact]
    public async Task After_the_press_only_the_same_airlines_reading_tells_the_result()
    {
        await using var a = await Airline.Open();
        a.Pressing = () => { if (a.Submits > 0) a.Pilot = "OTHER42"; };
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        a.Windows[0].Request.Hidden!();
        await a.Until("unknown");
        await a.Ready();
        Assert.Equal(("unknown", "vAMSYS is open at another airline, or wayPoint doesn't know which."), ((await a.View())!.Value.GetProperty("at").GetString(), (await a.View())!.Value.GetProperty("says").GetString()));
        Assert.NotEqual("", a.File);
        (a.Pressing, a.Pilot) = (() => { }, Airline.Mark);
        await a.Read();
        await a.Until("done");
    }

    [Fact]
    public async Task Change_airline_drops_the_record()
    {
        await using var a = await Airline.Open();
        a.Listless = true;
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        a.Windows[0].Request.Hidden!();
        await a.Until("noAirport");
        Assert.Equal(HttpStatusCode.Accepted, (await a.Host.Post("/api/airline/choose", new { })).Item1);
        Assert.Equal("", a.File);
        Assert.Null(await a.View());
    }

    [Fact]
    public async Task A_switch_refused_before_its_press_keeps_a_jumpseat_whose_result_is_not_known()
    {
        await using var a = await Airline.Open(read: false);
        a.Airlines = AirlineListStepsTests.Two;
        await a.Host.SetUp();
        await a.Host.Setup("airline", new { value = "airline.example" });
        await a.Read();
        a.Listless = true;
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        a.Windows[0].Request.Hidden!();
        await a.Until("noAirport");
        // The picked card is another one by the time the switch reads the choice page again: refused, nothing pressed.
        a.Airlines = AirlineListStepsTests.Cards(("901", "Example Air", "XEXA", "EXA0000"), ("902", "Sample Air Two", "XEXB", "EXB0001"));
        var (status, _) = await a.Host.Post("/api/airline/switch", new { id = "902", name = "Sample Air" });
        Assert.Equal(HttpStatusCode.Accepted, status);
        await a.For(async () =>
        {
            var airline = (await a.Host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("airline");
            return airline.TryGetProperty("switch", out var s) && s.ValueKind == JsonValueKind.Object ? s.GetProperty("at").GetString() : null;
        }, "notListed");
        await a.Host.Command((_, _) => true);
        // The press and its words stand: what the jumpseat did is still to be read.
        Assert.NotEqual("", a.File);
        Assert.Equal("noAirport", (await a.View())!.Value.GetProperty("at").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "jumpseat-open"), await a.Press());
        Assert.Equal("wayPoint does not know yet what the last jumpseat did. Press Check vAMSYS again first.", await a.Refusal("XEXA"));
    }

    [Fact]
    public async Task The_window_the_pilot_looks_in_holds_back_the_reading_by_its_name_and_not_their_answer()
    {
        await using var a = await Airline.Open();
        a.Listless = true;
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        a.Windows[0].Request.Hidden!();
        await a.Until("noAirport");
        await a.Host.Ok("/api/airline/open");
        var (status, answer) = await a.Host.Post("/api/airline/read", new { again = true });
        Assert.Equal((HttpStatusCode.Conflict, "window-open", "The vAMSYS window is open. Close it, then press again."),
            (status, answer.Code(), answer.GetProperty("error").GetProperty("message").GetString()));
        Assert.Equal((HttpStatusCode.Accepted, ""), await a.Press(notThrough: true));
        Assert.Null(await a.View());
    }

    [Fact]
    public async Task The_list_read_before_the_press_settles_nothing_when_the_new_reading_is_cut_short()
    {
        await using var a = await Airline.Open();
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        // The reading after the press does not come to its end.
        a.Slow = true;
        a.Windows[0].Request.Hidden!();
        await a.Until("noAnswer");
        await a.Host.Ok("/api/airline/open");
        await a.Host.Command((_, _) => true);
        Assert.NotEqual("", a.File);
        Assert.NotEqual("notDone", (await a.View())!.Value.GetProperty("at").GetString());
    }

    [Theory]
    [InlineData("XEXA", "vAMSYS has you at XEXA.")]
    [InlineData("XEXB", "vAMSYS has you at XEXB, not XEXA.")]
    public async Task A_record_from_a_clock_that_ran_ahead_is_still_older_than_a_reading_now(string at, string says)
    {
        using var folder = new TempFolder();
        string file;
        await using (var first = await Airline.Open(folder))
        {
            first.Works = false;
            await first.Begin();
            await first.For(() => Task.FromResult(first.Submits == 1 ? "pressed" : null), "pressed");
            file = first.File;
        }
        File.WriteAllText(file, """{"host":"airline.example","icao":"XEXA","at":"2099-01-10T10:00:00+00:00","step":"pressed"}""");
        await using var a = await Airline.Open(folder, read: false);
        a.At = at;
        await a.Read();
        // Whose reading it is nobody knows: it is said where that has the pilot, and not what the jumpseat did.
        await a.Until("elsewhere");
        Assert.Equal(says, (await a.View())!.Value.GetProperty("says").GetString());
        Assert.Equal("", a.File);
    }

    [Fact]
    public async Task What_the_last_one_did_is_over_when_a_flight_starts()
    {
        await using var a = await Airline.Open();
        await a.Begin();
        await a.Until("done");
        await a.Host.Ok("/api/flights", new { scenario = "vamsysOffline", from = "", to = "" });
        Assert.Null(await a.View());
    }

    [Fact]
    public async Task The_airline_is_compared_again_right_before_the_press()
    {
        await using var a = await Airline.Open();
        var changed = 0;
        a.Pressing = () =>
        {
            if (Interlocked.Exchange(ref changed, 1) != 0) return;
            // Saved, and the word of it not there yet.
            a.Host.Setup.Changed = () => { };
            Task.Run(() => a.Host.Setup("airline", new { value = "other.example" })).Wait();
        };
        await a.Begin();
        await a.For(() => Task.FromResult(a.Windows[0].Closed ? "closed" : null), "closed");
        Assert.Equal((1, 0, ""), (changed, a.Submits, a.File));
    }

    [Fact]
    public async Task The_username_is_nowhere_but_in_memory()
    {
        await using var a = await Airline.Open();
        var seen = new List<string>();
        async Task Look()
        {
            foreach (var path in new[] { "/api/state", "/api/airline/lists", "/api/events" }) seen.Add(await a.Host.Http.GetStringAsync(path));
            seen.AddRange(a.Host.Log);
            foreach (var file in Directory.GetFiles(a.Folder, "*", SearchOption.AllDirectories))
                try { seen.Add(File.ReadAllText(file)); }
                catch (IOException) { }
        }
        await Look();
        a.Pressing = () => { if (a.Submits > 0) seen.Add(File.ReadAllText(a.File)); };
        await a.Begin();
        await Look();
        await a.Until("done");
        await Look();
        a.Pilot = "OTHER42";
        a.At = "XEXB";
        await a.Read();
        await a.Begin();
        await a.Until("otherAirline");
        await Look();
        Assert.True(seen.Count > 20);
        Assert.DoesNotContain(seen, t => t.Contains(Airline.Mark) || t.Contains("OTHER42"));
        // Nor in a text made of what carries it.
        Assert.DoesNotContain(Airline.Mark, new JumpseatAsk("XEXA", "XEXB", Airline.Mark) + "" + (WayPoint.Core.Plugins.Contracts.AirlineLook.Checking(new("https://airline.example/")) with { Pilot = Airline.Mark }));
    }

    [Fact]
    public async Task After_a_restart_there_is_no_second_press_before_vAMSYS_was_read()
    {
        using var folder = new TempFolder();
        await using (var first = await Airline.Open(folder))
        {
            first.Works = false;
            await first.Begin();
            await first.For(() => Task.FromResult(first.Submits == 1 ? "pressed" : null), "pressed");
        }
        await using var a = await Airline.Open(folder, read: false);
        await a.Until("unknown");
        Assert.Equal(("placeUnknown", null), await a.NextFrom());
        Assert.Equal((HttpStatusCode.Conflict, "jumpseat-open"), await a.Press());
        Assert.Equal((HttpStatusCode.Conflict, "jumpseat-open"), await a.Press("XEXD"));
        // Nothing is read by itself either.
        Assert.Empty(a.Pages.Windows);
        // "It did not go through" is taken only where the reading gave no airport.
        Assert.Equal((HttpStatusCode.Conflict, "nothing-to-show"), await a.Press(notThrough: true));
        await a.Read();
        // Nobody knows any more whose reading this is, so it is not said that the jumpseat did nothing.
        await a.Until("elsewhere");
        Assert.Equal(("placeUnknown", null), await a.NextFrom());
        Assert.Equal("vAMSYS has you at XEXB, not XEXA.", (await a.View())!.Value.GetProperty("says").GetString());
        Assert.Equal("", a.File);
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
    }

    [Fact]
    public async Task A_reading_that_fails_keeps_it_unknown_and_one_without_an_airport_asks_the_pilot()
    {
        await using var a = await Airline.Open();
        (a.Works, a.Listless) = (true, true);
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        a.Windows[0].Request.Hidden!();
        await a.Until("noAirport");
        Assert.Equal((HttpStatusCode.Conflict, "jumpseat-open"), await a.Press());
        Assert.Equal((HttpStatusCode.Conflict, "nothing-to-show"), await a.Press("XEXD", notThrough: true));
        Assert.Equal((HttpStatusCode.Accepted, ""), await a.Press(notThrough: true));
        Assert.Null(await a.View());
        Assert.Equal("", a.File);
    }

    [Fact]
    public async Task The_pages_message_and_menu_together_stand_in_for_a_list_without_an_airport()
    {
        await using var a = await Airline.Open();
        (a.Listless, a.SaysSo) = (true, true);
        await a.Begin();
        await a.Until("done");
        Assert.Equal(("XEXA", ""), ((await a.Host.State()).GetProperty("airlineAirport").GetProperty("icao").GetString(), a.File));
    }

    [Fact]
    public async Task A_page_that_says_done_is_not_believed_over_the_reading()
    {
        await using var a = await Airline.Open();
        (a.Works, a.SaysSo) = (false, true);
        await a.Begin();
        await a.Until("notDone");
        Assert.Equal(1, a.Submits);
    }

    [Fact]
    public async Task What_vAMSYS_says_is_shown_and_never_kept()
    {
        await using var a = await Airline.Open(outside: new OutsideCalls(null, new ManualClock(), _ => { }, OutsideLimits.Sites));
        (a.Works, a.Message) = (false, "<b>Invented</b> refusal");
        await a.Begin();
        await a.Until("refused");
        Assert.Equal("<b>Invented</b> refusal", (await a.View())!.Value.GetProperty("says").GetString());
        // The next one is offered once wayPoint's own limit lets it out.
        Assert.Equal(new ManualClock().GetUtcNow().AddMinutes(2), (await a.View())!.Value.GetProperty("until").GetDateTimeOffset());
        Assert.DoesNotContain(a.Host.Log, l => l.Contains("Invented"));
        Assert.DoesNotContain(Directory.GetFiles(a.Folder, "*.json", SearchOption.AllDirectories), f => File.ReadAllText(f).Contains("Invented"));
    }

    [Fact]
    public async Task Where_it_cannot_be_written_down_nothing_is_pressed()
    {
        await using var a = await Airline.Open();
        var data = Path.GetDirectoryName(Directory.GetFiles(a.Folder, "vamsys-airport.json", SearchOption.AllDirectories).Single())!;
        Directory.CreateDirectory(Path.Combine(data, "jumpseat.json.tmp"));
        await a.Begin();
        await a.Until("notSaved");
        Assert.Equal((0, true), (a.Submits, a.Windows[0].Closed));
    }

    [Fact]
    public async Task Where_the_page_turned_out_changed_at_the_press_itself_no_press_is_left_on_record()
    {
        await using var a = await Airline.Open();
        a.Declines = true;
        await a.Begin();
        await a.Until("unknownPage");
        Assert.Equal((1, ""), (a.Submits, a.File));
        Assert.Equal((1, false), (a.Windows[0].Fronts, a.Windows[0].Closed));
    }

    [Fact]
    public async Task Looking_at_the_airline_opens_it_anew_once_the_browser_of_the_window_left_has_ended()
    {
        await using var a = await Airline.Open();
        a.Matches = 2;
        await a.Begin();
        await a.Until("several");
        var left = Assert.Single(a.Windows);
        var (all, fronts) = (a.Pages.Windows.Count, left.Fronts);
        left.Ended(WayPoint.Core.Pages.PageEnd.Crashed);
        await a.Host.Ok("/api/airline/open");
        Assert.Equal((true, fronts, all + 1), (left.Closed, left.Fronts, a.Pages.Windows.Count));
    }

    /// <summary>"Look at vAMSYS" after a jumpseat (jumpseat.ts), with the window it left for the pilot still open, then closed by them, also at wayPoint's own limit.</summary>
    [Theory]
    [InlineData("several", false)]
    [InlineData("several", true)]
    [InlineData("unknownPage", false)]
    [InlineData("unknownPage", true)]
    public async Task Looking_at_the_airline_shows_the_window_the_jumpseat_left_and_only_without_it_opens_another(string at, bool limit)
    {
        await using var a = await Airline.Open();
        (a.Matches, a.Declines) = (at == "several" ? 2 : 0, at == "unknownPage");
        await a.Begin();
        await a.Until(at);
        var left = Assert.Single(a.Windows);
        int all = a.Pages.Windows.Count, fronts = left.Fronts, submits = a.Submits;
        if (limit) a.Pages.Limit = OutsideHold.Refused("vAMSYS", DateTimeOffset.UtcNow.AddMinutes(10), DateTimeOffset.UtcNow);
        await a.Host.Ok("/api/airline/open");
        Assert.Equal((false, fronts + 1, 0), (left.Closed, left.Fronts, left.Goes));
        Assert.Equal((all, submits), (a.Pages.Windows.Count, a.Submits));
        Assert.Equal(at, (await a.View())!.Value.GetProperty("at").GetString());
        Assert.Empty(a.Host.Opener.Opened);
        // Gone: the airline's page opens, in the pilot's own browser at the limit. Still no jumpseat and no booking is sent.
        left.Request.Hidden!();
        await a.Host.Ok("/api/airline/open");
        Assert.True(left.Closed);
        Assert.Equal((limit ? all : all + 1, limit ? 1 : 0), (a.Pages.Windows.Count, a.Host.Opener.Opened.Count));
        Assert.Equal((1, submits), (a.Windows.Count, a.Submits));
        Assert.All(a.Pages.Windows.Except(a.Windows), w => { lock (w.Commands) Assert.DoesNotContain("press!", w.Commands); });
    }

    [Fact]
    public async Task Another_airline_saved_after_the_look_gets_no_press_and_no_record()
    {
        await using var a = await Airline.Open();
        var changed = 0;
        // Between the last look and the press.
        a.Pressing = () =>
        {
            if (Interlocked.Exchange(ref changed, 1) == 0) Task.Run(() => a.Host.Setup("airline", new { value = "other.example" })).Wait();
        };
        await a.Begin();
        await a.For(() => Task.FromResult(a.Windows[0].Closed ? "closed" : null), "closed");
        await a.Host.Pass(10);
        await a.Host.Rounds();
        Assert.Equal((1, 0, ""), (changed, a.Submits, a.File));
        Assert.Null(await a.View());
    }

    [Fact]
    public async Task Another_airline_drops_a_press_whose_result_is_not_known()
    {
        using var folder = new TempFolder();
        await using var a = await Airline.Open(folder);
        a.Works = false;
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        Assert.NotEqual("", a.File);
        await a.Host.Setup("airline", new { value = "other.example" });
        await a.Host.Command((_, _) => true);
        Assert.Equal("", a.File);
        Assert.Null(await a.View());
    }

    [Fact]
    public async Task While_it_works_every_other_press_on_vAMSYS_is_refused_and_its_window_stays()
    {
        await using var a = await Airline.Open();
        a.Works = false;
        await a.Begin();
        // Before the press, and after it while the answer is waited for.
        for (var after = 0; after < 2; after++)
        {
            foreach (var (path, body) in new (string, object)[]
            {
                ("/api/flights", new { scenario = "vamsysOffline", from = "", to = "" }), ("/api/airline/open", new { }), ("/api/sessions/vamsys/sign-in", new { }),
                ("/api/airline/read", new { again = true }), ("/api/airline/choose", new { }), ("/api/airline/events/read", new { again = true }), ("/api/airline/jumpseat", new { icao = "XEXD" }),
                ("/api/airline/switch", new { id = "902", name = "Sample Air" }),
            })
            {
                var (status, answer) = await a.Host.Post(path, body);
                Assert.Equal((path, HttpStatusCode.Conflict, "jumpseating", Busy), (path, status, answer.Code(), answer.GetProperty("error").GetProperty("message").GetString()));
            }
            var window = Assert.Single(a.Pages.Windows);
            Assert.Equal((after, false), (a.Submits, window.Closed));
            if (after == 0) await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        }
        // Switched off in the settings: the press made is still waited for.
        await a.Host.Setup("airline/window", new { on = false });
        await a.Host.Command((_, _) => true);
        Assert.False(a.Pages.Windows.Single().Closed);
        Assert.Null(await a.View());
    }

    [Fact]
    public async Task Switched_off_before_the_press_it_ends()
    {
        await using var a = await Airline.Open();
        a.Known = false;
        await a.Begin();
        await a.Host.Setup("airline/window", new { on = false });
        await a.Host.Command((_, _) => true);
        Assert.True(a.Windows.Single().Closed);
    }

    [Fact]
    public async Task The_window_is_shown_for_the_sign_in_and_stays_where_wayPoint_stopped_until_vAMSYS_is_read_again()
    {
        await using var a = await Airline.Open();
        (a.SignedOut, a.Known) = (true, false);
        await a.Begin();
        await a.Until("signedOut");
        var window = a.Windows.Single();
        Assert.Equal(1, window.Fronts);
        await a.Host.Ok("/api/sessions/vamsys/sign-in");
        Assert.Equal(2, window.Fronts);
        Assert.Equal(HttpStatusCode.Accepted, (await a.Host.Post("/api/airline/show", new { })).Item1);
        // Shown by itself first, then by the pilot's two presses.
        Assert.Equal((3, 2), (window.Fronts, window.Agains));
        a.SignedOut = false;
        await a.Until("openedAnew");
        Assert.Equal((true, 0), (window.Closed, a.Submits));
        await a.Ready();
        await a.Begin();
        await a.Until("unknownPage");
        window = a.Windows[^1];
        Assert.Equal((1, false, 0), (window.Fronts, window.Closed, a.Submits));
        await a.Host.Post("/api/airline/read", new { again = true });
        Assert.True(window.Closed);
        await a.For(async () => await a.View() is null ? "gone" : "there", "gone");
    }

    [Fact]
    public async Task It_begins_only_where_vAMSYS_was_read_has_the_pilot_elsewhere_and_no_flight_is_open()
    {
        await using var a = await Airline.Open();
        Assert.Equal((HttpStatusCode.Conflict, "no-airport"), await a.Press("XEXB"));
        Assert.Equal("wayPoint must know where vAMSYS has you first. Press Check vAMSYS again.", await a.Refusal("XEXB"));
        await a.Host.Ok("/api/flights", new { scenario = "vamsysOffline", from = "", to = "" });
        Assert.Equal((HttpStatusCode.Conflict, "flight-open"), await a.Press());
        Assert.Empty(a.Windows);
        await using var off = await Airline.Open();
        await off.Host.Setup("airline/window", new { on = false });
        Assert.Equal((HttpStatusCode.Conflict, "setup-needed"), await off.Press());
        Assert.Empty(off.Windows);
    }

    [Fact]
    public async Task Its_own_limit_opens_nothing_and_holds_no_booking_back()
    {
        var clock = new ManualClock();
        var calls = new OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        await using var a = await Airline.Open(outside: calls);
        calls.Take(OutsideSite.VamsysJumpseat);
        Assert.Null(calls.Until(OutsideSite.VamsysBooking));
        Assert.Equal((TimeSpan.FromMinutes(2), 6, 12), (OutsideLimits.Of(OutsideSite.VamsysJumpseat).Gap, OutsideLimits.Of(OutsideSite.VamsysJumpseat).PerHour, OutsideLimits.Of(OutsideSite.VamsysJumpseat).PerDay));
        await a.Begin();
        var view = (await a.View())!.Value;
        Assert.Equal(("limited", "wayPoint pressed Jumpseat a moment ago. It can press again at 10:02Z."), (view.GetProperty("at").GetString(), view.GetProperty("says").GetString()));
        Assert.Empty(a.Windows);
        clock.Advance(TimeSpan.FromMinutes(2));
        await a.Begin();
        await a.Until("done");
        // The press took its turn.
        Assert.NotNull(calls.Until(OutsideSite.VamsysJumpseat));
    }

    /// <summary>Each of them tells the pilot to press "Check vAMSYS again" (jumpseat.ts).</summary>
    [Theory]
    [InlineData("refused")]
    [InlineData("unknown")]
    [InlineData("several")]
    [InlineData("bookingOpen")]
    [InlineData("noButton")]
    [InlineData("unknownPage")]
    [InlineData("noWindow")]
    public async Task With_few_turns_left_the_press_that_a_jumpseat_asks_for_still_reads(string at)
    {
        var clock = new ManualClock();
        var calls = new OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        await using var a = await Airline.Open();
        if (at == "refused") (a.Works, a.Message) = (false, "Invented refusal");
        if (at == "unknown") a.Pressing = () => { if (a.Submits > 0) a.Pilot = "OTHER42"; };
        if (at == "several") a.Matches = 2;
        a.Booking = at == "bookingOpen";
        a.Boxless = at == "noButton";
        a.Declines = at == "unknownPage";
        a.Pages.Unavailable = at == "noWindow";
        for (var i = 0; i < 54; i++)
        {
            calls.Take(OutsideSite.VamsysPage);
            clock.Advance(TimeSpan.FromSeconds(2));
        }
        a.Pages.Counted = calls;
        await a.Begin();
        if (at == "unknown")
        {
            await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
            a.Windows[0].Request.Hidden!();
        }
        await a.Until(at);
        await a.Ready();
        a.Pages.Unavailable = false;
        var taken = calls.Today()[OutsideSite.VamsysPage];
        Assert.InRange(taken, 55, 56);
        Assert.Equal(HttpStatusCode.Accepted, (await a.Host.Post("/api/airline/read", new { again = true })).Item1);
        Assert.Equal(taken + 1, calls.Today()[OutsideSite.VamsysPage]);
    }

    [Fact]
    public async Task With_five_turns_left_for_vAMSYS_what_it_did_is_still_read_and_no_press_reads_again()
    {
        var clock = new ManualClock();
        var calls = new OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        await using var a = await Airline.Open();
        for (var i = 0; i < 54; i++)
        {
            calls.Take(OutsideSite.VamsysPage);
            clock.Advance(TimeSpan.FromSeconds(2));
        }
        a.Pages.Counted = calls;
        await a.Begin();
        // The jumpseat's own window took the sixth last one.
        Assert.Equal(55, calls.Today()[OutsideSite.VamsysPage]);
        await a.Until("done");
        Assert.Equal(56, calls.Today()[OutsideSite.VamsysPage]);
        var (status, body) = await a.Host.Post("/api/airline/read", new { again = true });
        Assert.Equal((HttpStatusCode.Conflict, "too-early", "wayPoint has read vAMSYS 56 times this hour, which is its own limit. It can read again at 11:00Z."),
            (status, body.Code(), body.GetProperty("error").GetProperty("message").GetString()));
        Assert.InRange(body.GetProperty("waitSeconds").GetInt32(), 3400, 3600);
        // Nothing was opened, and the list that is held stays.
        Assert.Equal(56, calls.Today()[OutsideSite.VamsysPage]);
        Assert.Equal("ready", (await a.Host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("at").GetString());
    }

    [Fact]
    public async Task No_press_that_reads_again_comes_between_a_jumpseat_at_work()
    {
        await using var a = await Airline.Open();
        a.Works = false;
        await a.Begin();
        await ReadAgainTests.Refused(a.Host, "jumpseating", flight: false);
        Assert.False(Assert.Single(a.Windows).Closed);
    }

    [Fact]
    public async Task Only_four_letters_open_a_window_and_the_press_is_the_pages_own()
    {
        var pin = Pins.NewPin();
        await using var a = await Airline.Open(pin: pin);
        await a.Host.Post("/api/settings/phone", new { on = true });
        foreach (var bad in new[] { "XEX", "xexa", "XEXA'", "XEXA\");x(", "../XEXA", "XEXA\n", "", new string('X', 5000) })
            Assert.Equal((HttpStatusCode.BadRequest, "bad-code"), await a.Press(bad));
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Host.Post("/api/airline/jumpseat", new { })).Item1);

        async Task Nothing(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/airline/jumpseat") { Content = JsonContent.Create(new { icao = "XEXA" }) };
            change?.Invoke(request);
            using var response = await client.SendAsync(request);
            Assert.Equal((status, code), (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonElement>()).Code()));
        }
        await Nothing(a.Host.Http, HttpStatusCode.Forbidden, "origin-refused", r => r.Headers.Add("Origin", "http://evil.example"));
        await Nothing(a.Host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = $"evil.example:{a.Host.Address.Port}");
        using var phone = a.Host.PhoneClient();
        await Nothing(phone, HttpStatusCode.Unauthorized, "locked");
        await a.Host.Command((_, _) => true);
        Assert.Equal((0, ""), (a.Windows.Count, a.File));
        Assert.Null(await a.View());
        await a.Begin();
        Assert.Single(a.Windows);
    }
}
