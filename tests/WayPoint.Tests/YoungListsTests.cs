using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>A list of the airline's flights that is still young serves Fly, and what ends that: its age, or anything that may have changed it.</summary>
public sealed class YoungListsTests
{
    internal static object Row(string to, string days, string zone = "UTC", string from = "XEXA") => new
    {
        to, from, flight = "XMP12", @operator = "Example Air", types = "XTWN", departs = "10:05", arrives = "12:05", duration = "2:00", days, zones = new[] { zone },
    };

    /// <summary>Every page of the airline's site, as all of its readers see it.</summary>
    private static object Page(Uri address, bool signedOut = false, bool booked = false, params object[] rows)
    {
        var on = booked && address.AbsolutePath.Contains("/booking");
        return new
        {
            ready = true, origin = 1, path = address.AbsolutePath, signIn = signedOut, robot = false, listRead = !signedOut, more = false, pageSize = false, mark = "1", rows = signedOut ? [] : rows,
            from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(), chosen = (string?)null, choices = (int?)null,
            pilot = "EXA0000", airlines = address.AbsolutePath == "/select" ? AirlineListStepsTests.Two : null, cards = Array.Empty<object>(), lines = new[] { "Events" },
            open = booked, bookedFrom = on ? "XEXA" : null, bookedTo = on ? "XEXB" : null, bookedPlan = (string?)null,
        };
    }

    internal sealed class Evening : IAsyncDisposable
    {
        public readonly ScriptedPages Pages = new();
        public readonly PumpedSource Source = new();
        public Host Host = null!;
        public volatile bool SignedOut, Booked;
        /// <summary>Where the airline has the pilot, and what its pages say otherwise.</summary>
        public volatile string At = "XEXA";
        public Action<JsonObject>? Otherwise;

        /// <param name="later">Minutes after the start of the first evening in this folder, whose setup stays.</param>
        public static async Task<Evening> Open(TempFolder? folder = null, double later = 0)
        {
            var e = new Evening();
            e.Pages.Clock.Advance(TimeSpan.FromMinutes(later));
            e.Source.Hand.Advance(TimeSpan.FromMinutes(later));
            e.Host = await Host.Start(e.Source, folder: folder, pages: e.Pages, booksForMe: true, windows: e.Pages.Clock);
            if (later == 0)
            {
                await e.Host.SetUp();
                await e.Host.Setup("airline", new { value = "airline.example" });
            }
            await e.Pages.ForgetChecks(e.Host);
            e.Pages.Says = a =>
            {
                var page = JsonSerializer.SerializeToNode(Page(a, e.SignedOut, e.Booked, Row("XEXB", "Daily", from: e.At)))!.AsObject();
                e.Otherwise?.Invoke(page);
                return page;
            };
            return e;
        }

        /// <summary>The windows the flights were read in.</summary>
        public int Readings => Pages.Windows.Count(w => w.Request.OnlyTurnsPages);
        private IEnumerable<ScriptedWindow> Reads => Pages.Windows.Where(w => w.Request.OnlyTurnsPages || w.Request.Start.AbsolutePath == VamsysPages.Events);
        /// <summary>The pages of the airline's site that were asked for, its events with them.</summary>
        public int Requests => Reads.Sum(w => 1 + w.Goes);

        public async Task Settle()
        {
            Assert.True(await Pages.Clock.Until(async () => { await Host.Round(); return !Host.Lists.Busy && Reads.All(w => w.Closed); }, 90), string.Join('\n', Host.Log));
            await Host.Round();
        }

        /// <summary>Fly comes to the front of a page that was just loaded, on this PC or on another device.</summary>
        public async Task Fly(HttpClient? device = null)
        {
            var answer = await (device ?? Host.Http).PostAsJsonAsync("/api/airline/read", new { again = false });
            Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);
            await Settle();
        }

        public async Task Later(double minutes)
        {
            Pages.Clock.Advance(TimeSpan.FromMinutes(minutes));
            Source.Hand.Advance(TimeSpan.FromMinutes(minutes));
            await Host.Round();
        }

        public async Task<string> Dispatch()
        {
            await Host.Ok("/api/flights", FoundHostTests.Dispatch);
            await Within(FoundHostTests.Site.Flies);
            return Host.Latest.Flight!.Id;
        }

        public async Task Within(Func<JsonElement, bool> done) => Assert.True(await Pages.Clock.Until(async () => done(await Host.State()), 60), $"{await Host.State()}");
        public Task<JsonElement> Lists() => Host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists");
        public Task<bool> Flown(Action<StoredFlight> change) => Host.Command((s, _) =>
        {
            change((StoredFlight)typeof(FlightSession).GetField("_flight", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(s)!);
            return true;
        });

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }

    [Fact]
    public async Task An_evening_of_two_flights_reads_once_for_each_time_on_Fly_and_once_for_each_Dispatch()
    {
        await using var e = await Evening.Open();
        using var tablet = new HttpClient { BaseAddress = e.Host.Address };
        List<int> readings = [], requests = [];
        for (var flight = 0; flight < 2; flight++)
        {
            await e.Fly();
            readings.Add(e.Readings);
            // The page is loaded anew, then a second device comes.
            await e.Later(12);
            await e.Fly();
            await e.Later(13);
            await e.Fly(tablet);
            readings.Add(e.Readings);
            await e.Later(1);
            var id = await e.Dispatch();
            await e.Later(60);
            await e.Host.Ok($"/api/flights/{id}/cancel");
            readings.Add(e.Readings);
            requests.Add(e.Requests);
        }
        Assert.Equal(("1 1 2 3 3 4", "4 7"), (string.Join(' ', readings), string.Join(' ', requests)));
    }

    [Theory]
    [InlineData("a flight was cancelled")]
    [InlineData("a flight was flown")]
    [InlineData("its report went out")]
    [InlineData("the airline's window was opened")]
    [InlineData("the airline was opened in the pilot's browser")]
    [InlineData("the pilot signed in")]
    [InlineData("signed out, seen by the reading itself")]
    [InlineData("signed out, seen by the events")]
    [InlineData("the window to choose the airline was opened")]
    public async Task What_may_have_changed_the_list_is_followed_by_one_reading(string happened)
    {
        await using var e = await Evening.Open();
        await e.Fly();
        var before = e.Readings;
        switch (happened)
        {
            case "a flight was cancelled":
                await e.Host.Ok($"/api/flights/{await e.Dispatch()}/cancel");
                break;
            case "a flight was flown":
                await e.Dispatch();
                await e.Flown(f => f.Status = FlightStatus.Completed);
                break;
            case "its report went out":
                await e.Dispatch();
                await e.Flown(f => (f.Status, f.State.Report) = (FlightStatus.Completed, new(ReportIs.NotSent, SaidBy.WayPoint, Support.T0)));
                await e.Fly();
                before = e.Readings;
                await e.Flown(f => f.State.Report = new(ReportIs.Sent, SaidBy.TrackerLog, Support.T0));
                break;
            case "the airline's window was opened":
                await e.Host.Ok("/api/airline/open");
                // Closed, it is followed by a look of its own, and that one is enough.
                e.Pages.Window.Request.Hidden!();
                await e.Settle();
                break;
            case "the airline was opened in the pilot's browser":
                e.Pages.Limit = OutsideHold.Refused("vAMSYS", e.Pages.Clock.GetUtcNow().AddMinutes(1), e.Pages.Clock.GetUtcNow());
                await e.Host.Ok("/api/airline/open");
                e.Pages.Limit = null;
                break;
            case "the pilot signed in":
                await e.Host.Ok("/api/sessions/vamsys/sign-in");
                e.Pages.Window.Request.Hidden!();
                break;
            case "signed out, seen by the reading itself":
                e.SignedOut = true;
                await e.Host.Post("/api/airline/read", new { again = true });
                Assert.True(await e.Pages.Clock.Until(async () => (await e.Lists()).GetProperty("at").GetString() == "signedOut", 30));
                e.Host.Lists.Stop();
                before = e.Readings;
                break;
            case "signed out, seen by the events":
                e.SignedOut = true;
                await e.Host.Post("/api/airline/events/read", new { again = true });
                await e.Within(s => s.GetProperty("sessions").GetProperty("vamsys").GetString() == "signedOut");
                break;
            default:
                await e.Host.Post("/api/airline/choose", new { });
                e.Host.Lists.Stop();
                before = e.Readings;
                break;
        }
        e.SignedOut = false;
        await e.Host.Round();
        await e.Fly();
        Assert.Equal(before + 1, e.Readings);
        // That one is young in its turn.
        await e.Later(12);
        await e.Fly();
        Assert.Equal(before + 1, e.Readings);
    }

    [Fact]
    public async Task After_a_jumpseat_whose_reading_was_cut_short_the_list_of_before_serves_no_more()
    {
        await using var a = await JumpseatRoutesTests.Airline.Open();
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        a.Slow = true;
        a.Windows[0].Request.Hidden!();
        await a.For(() => Task.FromResult(a.Host.Lists.Busy ? "reads" : null), "reads");
        a.Host.Lists.Stop();
        a.Slow = false;
        var windows = a.Pages.Windows.Count;
        await a.Host.Post("/api/airline/read", new { again = false });
        Assert.Equal(windows + 1, a.Pages.Windows.Count);
        await a.Until("done");
    }

    [Theory]
    [InlineData("sign-in", "none yet"), InlineData("sign-in", "young")]
    [InlineData("sign-in", "61 minutes")]
    [InlineData("sign-in", "a flight ended")]
    [InlineData("jumpseat", "young")]
    [InlineData("jumpseat", "61 minutes")]
    [InlineData("jumpseat", "a flight ended")]
    public async Task Fly_never_closes_a_window_of_the_pilot_and_once_it_is_closed_the_flights_are_read_once(string window, string list)
    {
        await using var a = await JumpseatRoutesTests.Airline.Open(read: list != "none yet", setUp: true);
        if (list == "a flight ended")
        {
            await a.Host.Ok("/api/flights", new { scenario = "justFly", from = "XEXA", to = "XEXB" });
            await a.Host.Round();
            await a.Host.Ok($"/api/flights/{a.Host.Latest.Flight!.Id}/cancel");
        }
        if (window == "sign-in")
        {
            a.SignedOut = true;
            await a.Host.Ok("/api/sessions/vamsys/sign-in");
        }
        else
        {
            a.Known = false;
            await a.Begin();
            await a.Until("unknownPage");
        }
        var theirs = a.Pages.Window;
        if (list == "61 minutes") a.Pages.Clock.Advance(TimeSpan.FromMinutes(61));
        int Readings() => a.Pages.Windows.Count(w => w.Request.OnlyTurnsPages);
        var before = Readings();
        for (var fly = 0; fly < 2; fly++) Assert.Equal(HttpStatusCode.Accepted, (await a.Host.Post("/api/airline/read", new { again = false })).Item1);
        await a.Host.Round();
        Assert.Equal((false, before, list == "none yet" ? "none" : "ready"), (theirs.Closed, Readings(), (await a.Host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("at").GetString()));
        a.SignedOut = false;
        theirs.Request.Hidden!();
        await a.For(() => Task.FromResult<string?>($"{Readings() - before}"), "1");
        await a.Ready();
        await a.Host.Post("/api/airline/read", new { again = false });
        await a.Host.Round();
        Assert.Equal(before + 1, Readings());
    }

    [Fact]
    public async Task With_the_pilot_in_the_window_a_jumpseat_left_Dispatch_reads_first_and_no_word_says_that_no_booking_is_open()
    {
        await using var a = await JumpseatRoutesTests.Airline.Open();
        static bool None(JsonElement state) => state.TryGetProperty("found", out var found) && found.TryGetProperty("noBooking", out _);
        Assert.True(None(await a.Host.State()));
        a.Known = false;
        await a.Begin();
        await a.Until("unknownPage");
        var state = await a.Host.State();
        Assert.Equal((false, "notKnown"), (None(state), FoundHostTests.Site.Bookings(state)));
        var windows = a.Pages.Windows.Count;
        await a.Host.Ok("/api/flights", FoundHostTests.Dispatch);
        state = await a.Host.State();
        Assert.Equal((true, windows + 1, false, false), (a.Windows[0].Closed, a.Pages.Windows.Count, None(state), FoundHostTests.Site.Flies(state)));
    }

    [Fact]
    public async Task With_the_pilot_at_the_sign_in_nothing_is_known_of_an_open_booking()
    {
        await using var e = await Evening.Open();
        e.Booked = true;
        await e.Fly();
        Assert.Equal("one", FoundHostTests.Site.Bookings(await e.Host.State()));
        await e.Host.Ok("/api/sessions/vamsys/sign-in");
        Assert.Equal("notKnown", FoundHostTests.Site.Bookings(await e.Host.State()));
    }

    [Fact]
    public async Task What_happens_while_the_flights_are_read_is_followed_by_one_more_reading()
    {
        await using var e = await Evening.Open();
        await e.Host.Post("/api/airline/read", new { again = false });
        Assert.True(e.Host.Lists.Busy);
        e.Host.Lists.Happened();
        await e.Settle();
        Assert.Equal(1, e.Readings);
        await e.Fly();
        await e.Fly();
        Assert.Equal(2, e.Readings);
    }

    /// <summary>The pilot books on the website meanwhile.</summary>
    [Theory]
    [InlineData(9, false)]
    [InlineData(11, true)]
    [InlineData(59, true)]
    public async Task Dispatch_trusts_no_list_older_than_ten_minutes_and_neither_does_a_word_on_bookings(int minutes, bool reads)
    {
        await using var e = await Evening.Open();
        await e.Fly();
        Assert.True((await e.Host.State()).GetProperty("found").TryGetProperty("noBooking", out _));
        Assert.Equal("notOpen", FoundHostTests.Site.Bookings(await e.Host.State()));
        e.Booked = reads;
        await e.Later(minutes);
        await e.Fly();
        var state = await e.Host.State();
        Assert.Equal(!reads, state.TryGetProperty("found", out var found) && found.TryGetProperty("noBooking", out _));
        Assert.Equal(reads ? "notKnown" : "notOpen", FoundHostTests.Site.Bookings(state));
        Assert.Equal(1, e.Readings);
        await e.Host.Ok("/api/flights", FoundHostTests.Dispatch);
        await e.Within(s => reads ? FoundHostTests.Site.Question(s) is not null : FoundHostTests.Site.Flies(s));
        Assert.Equal((reads ? 2 : 1, !reads), (e.Readings, FoundHostTests.Site.Flies(await e.Host.State())));
        if (!reads) return;
        // What is said of an open booking is no older either.
        await e.Later(11);
        await e.Fly();
        Assert.Equal(3, e.Readings);
    }

    [Theory]
    [InlineData("down", 61)]
    [InlineData("down", 20)]
    [InlineData("limit", 61)]
    public async Task A_site_that_can_t_be_read_leaves_the_list_with_its_reason_and_is_no_reading(string why, int minutes)
    {
        await using var e = await Evening.Open();
        await e.Fly();
        var read = await e.Lists();
        await e.Later(minutes);
        if (why == "down") e.Pages.Down = true;
        else e.Pages.Limit = OutsideHold.Refused("vAMSYS", e.Pages.Clock.GetUtcNow().AddMinutes(5), e.Pages.Clock.GetUtcNow());
        // A list that is young is read again on the pilot's press alone.
        var (status, answer) = await e.Host.Post("/api/airline/read", new { again = minutes < 60 });
        await e.Settle();
        var held = await e.Lists();
        Assert.Equal((read.GetProperty("readAt").GetString(), 1), (held.GetProperty("readAt").GetString(), held.GetProperty("flights").GetArrayLength()));
        if (why == "limit") Assert.Equal((HttpStatusCode.Conflict, "too-early"), (status, answer.Code()));
        else Assert.StartsWith("vAMSYS has a fault.", held.GetProperty("limit").GetString());
        (e.Pages.Down, e.Pages.Limit, var readings) = (false, null, e.Readings);
        await e.Later(6);
        await e.Fly();
        held = await e.Lists();
        Assert.Equal((readings + 1, "ready", false), (e.Readings, held.GetProperty("at").GetString(), held.GetProperty("readAt").GetString() == read.GetProperty("readAt").GetString()));
    }

    [Theory]
    [InlineData("2026-01-31T23:50:00Z", "2026-02-01T00:10:00Z", "UTC", "2026-01-31T10:05:00Z", "2026-02-01T10:05:00Z")]
    [InlineData("2026-01-31T21:50:00Z", "2026-01-31T22:10:00Z", "UTC+2", "2026-01-31T08:05:00Z", "2026-02-01T08:05:00Z")]
    public async Task A_list_read_on_Saturday_and_served_on_Sunday_has_Sundays_flights_and_times(string saturday, string sunday, string zone, string was, string isNow)
    {
        using var pages = new ScriptedPages { Says = a => Page(a, rows: [Row("XEXB", "Sat", zone), Row("XEXC", "Sun", zone), Row("XEXD", "Daily", zone), Row("XEXE", "Mon", zone)]) };
        var day = DateTimeOffset.Parse(saturday, System.Globalization.CultureInfo.InvariantCulture);
        var lists = new AirlineListWindow(pages, pages.Clock, VamsysPages.At, today: () => day);
        lists.Read(BookingSite.For(AirlineSite.Parse("airline.example")!), again: false);
        Assert.True(await pages.Clock.Until(() => Task.FromResult(!lists.Busy), 60));
        string Flown(AirlineListsView view) => string.Join(' ', view.Flights.Select(f => f.ScheduledAt is { } at ? $"{f.To}={at:yyyy-MM-ddTHH:mm:ssZ}" : $"{f.To}={f.Today}"));
        var read = lists.View;
        Assert.Equal($"XEXB={was} XEXC=False XEXD={was} XEXE=False", Flown(read));
        day = DateTimeOffset.Parse(sunday, System.Globalization.CultureInfo.InvariantCulture);
        var served = lists.View;
        Assert.Equal($"XEXB=False XEXC={isNow} XEXD={isNow} XEXE=False", Flown(served));
        // The page fetches the list anew by its version, and its time stays the time it was read.
        Assert.Equal((true, read.ReadAt, served.Version), (read.Version != served.Version, served.ReadAt, lists.View.Version));
        Assert.Single(pages.Windows);
    }

    [Fact]
    public async Task A_page_that_stays_open_over_midnight_is_told_of_the_new_day_and_nothing_is_read()
    {
        await using var e = await Evening.Open();
        await e.Fly();
        var version = (await e.Host.State()).GetProperty("lists").GetProperty("version").GetString();
        var at = (await e.Lists()).GetProperty("flights")[0].GetProperty("scheduledAt").GetDateTimeOffset();
        e.Source.Hand.Advance(TimeSpan.FromDays(1));
        await e.Host.Round();
        Assert.NotEqual(version, (await e.Host.State()).GetProperty("lists").GetProperty("version").GetString());
        Assert.Equal((at.AddDays(1), 1), ((await e.Lists()).GetProperty("flights")[0].GetProperty("scheduledAt").GetDateTimeOffset(), e.Readings));
    }
}
