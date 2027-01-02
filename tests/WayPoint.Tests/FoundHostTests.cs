using System.Text.Json;
using WayPoint.Core.Outside;

namespace WayPoint.Tests;

/// <summary>The look before a flight, through the program: what is opened for it, and that nothing is opened beside an open booking.</summary>
public sealed class FoundHostTests
{
    private const string Number = "778899";

    internal static readonly object Dispatch = new
    {
        scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00", asks = true,
    };

    /// <summary>The airline's site with, or without, a booking open from XEXA to XEXB. Its number is in the address of its page.</summary>
    internal sealed class Site : IAsyncDisposable
    {
        public ScriptedPages Pages { get; } = new();
        public Host Host = null!;
        public bool Booked, SignedOut;

        public static async Task<Site> Open(bool booked, bool booksForMe = true, TempFolder? folder = null)
        {
            var site = new Site { Booked = booked };
            var source = new PumpedSource();
            site.Host = await Host.Start(source, pages: site.Pages, folder: folder, booksForMe: booksForMe, windows: site.Pages.Clock);
            await site.Host.SetUp();
            await site.Host.Setup("airline", new { value = "airline.example" });
            await site.Pages.ForgetChecks(site.Host);
            site.Pages.Says = site.Page;
            site.Host.Opener.BookingMade(Number, source.Clock.GetUtcNow());
            return site;
        }

        private object Page(Uri address)
        {
            var on = Booked && address.AbsolutePath.Contains("/booking");
            return new
            {
                ready = true, origin = 1, path = address.AbsolutePath, signIn = SignedOut, robot = false, listRead = !SignedOut, more = false, pageSize = false, mark = "1", rows = Array.Empty<object>(),
                from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(), chosen = (string?)null, choices = (int?)null,
                open = Booked, bookedFrom = on ? "XEXA" : null, bookedTo = on ? "XEXB" : null, bookedPlan = on ? "900000002" : null,
            };
        }

        /// <summary>The windows of the look. The airline's events have their own reading after a list, with or without a look.</summary>
        public IReadOnlyList<ScriptedWindow> Looks => Pages.Windows.Where(w => !w.Address.AbsolutePath.Contains("/events")).ToList();

        public Task Until(Func<JsonElement, bool> done) => Within(async () => done(await Host.State()));
        private async Task Within(Func<Task<bool>> done)
        {
            if (!await Pages.Clock.Until(done, 60)) Assert.Fail($"{await Host.State()}");
        }

        public static string? Question(JsonElement state) => state.TryGetProperty("found", out var found) && found.GetProperty("rows").EnumerateArray().ToList() is [var row, ..] ? row.GetProperty("case").GetString() : null;
        public static string? Bookings(JsonElement state) => state.GetProperty("suggestion").GetProperty("bookings").GetString();
        public static bool Flies(JsonElement state) => state.TryGetProperty("flight", out var flight) && flight.ValueKind == JsonValueKind.Object;

        public async ValueTask DisposeAsync()
        {
            Assert.DoesNotContain(Host.Log, l => l.Contains(Number));
            await Host.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_booking_that_is_open_is_named_and_flown_with_its_plan_and_no_page_for_a_new_one_opens()
    {
        await using var site = await Site.Open(booked: true);
        var pressed = await site.Host.Ok("/api/flights", Dispatch);
        Assert.False(Site.Flies(pressed));
        await site.Until(s => Site.Question(s) is not null);
        var row = (await site.Host.State()).GetProperty("found").GetProperty("rows")[0];
        Assert.Equal(("planProven", "flyBooking", "XEXA", "XEXB"), (row.GetProperty("case").GetString(), row.GetProperty("main").GetString(), row.GetProperty("from").GetString(), row.GetProperty("to").GetString()));
        // Another booking than the one that is there, or none named, starts nothing.
        foreach (var to in new[] { "XEXC", null }) Assert.NotEqual(System.Net.HttpStatusCode.OK, (await site.Host.Post("/api/found/fly", new { scenario = "vamsysOffline", from = "XEXA", to })).Item1);
        Assert.False(Site.Flies(await site.Host.State()));
        await site.Host.Ok("/api/found/fly", new { scenario = "vamsysOffline", from = "XEXA", to = "XEXB" });
        await site.Until(Site.Flies);
        var flight = (await site.Host.State()).GetProperty("flight");
        Assert.Equal("900000002", flight.GetProperty("plan").GetProperty("requestId").GetString());
        // The one window was the reading's, which presses nothing.
        Assert.True(Assert.Single(site.Looks).Closed);
        Assert.All(site.Pages.Windows, w => Assert.Empty(w.Pressed));
        Assert.Empty(site.Host.Opener.Opened);
    }

    /// <summary>The program ended while it looked, so no flight was saved yet.</summary>
    [Theory]
    [InlineData("a minute later", true)]
    [InlineData("later than a press counts", false)]
    [InlineData("pressed in the future", false)]
    [InlineData("left before", false)]
    public async Task A_Dispatch_that_waited_for_its_look_is_not_lost_by_a_restart(string how, bool looks)
    {
        using var folder = new TempFolder();
        // The example's folder: never the pilot's own.
        var (file, kept) = (Path.Combine(folder.Path, "replay", "dispatch-press.json"), "");
        await using (var first = await Site.Open(booked: true, folder: folder))
        {
            await first.Host.Ok("/api/flights", Dispatch);
            kept = await File.ReadAllTextAsync(file);
            if (how == "left before") await first.Host.Ok("/api/found/leave");
        }
        if (how is "later than a press counts" or "pressed in the future") await File.WriteAllTextAsync(file, System.Text.RegularExpressions.Regex.Replace(kept, "(\"at\":\")\\d{4}", how == "pressed in the future" ? "${1}2099" : "${1}2001"));
        await using var site = await Site.Open(booked: true, folder: folder);
        if (looks) await site.Until(s => Site.Question(s) is not null);
        // One that is not taken up is forgotten.
        else Assert.True(await site.Pages.Clock.Until(() => Task.FromResult(!File.Exists(file)), 60));
        Assert.Equal(looks, Site.Question(await site.Host.State()) is not null);
        // The booking that is open is asked about as ever: nothing is booked or started beside it.
        Assert.False(Site.Flies(await site.Host.State()));
        Assert.All(site.Pages.Windows, w => Assert.Empty(w.Pressed));
    }

    /// <summary>One fresh reading for a press, and none for a press meanwhile or while the last one is not ten minutes old.</summary>
    [Fact]
    public async Task Risk_4_a_press_takes_one_reading_and_a_fresh_list_none()
    {
        await using var site = await Site.Open(booked: true);
        await site.Host.Ok("/api/flights", Dispatch);
        await site.Host.Ok("/api/flights", Dispatch);
        await site.Host.Ok("/api/found/look");
        await site.Until(s => Site.Question(s) is not null);
        Assert.Single(site.Looks);
        await site.Host.Ok("/api/flights", Dispatch);
        await site.Until(s => Site.Question(s) is not null);
        Assert.Single(site.Looks);
        // "Look again" is the pilot's own word for one more.
        await site.Host.Ok("/api/found/look");
        await site.Until(s => Site.Question(s) is not null);
        Assert.Equal(2, site.Looks.Count);
        // The site's limit: nothing opens, and the question says from when.
        site.Pages.Limit = OutsideHold.Refused("vAMSYS", site.Pages.Clock.GetUtcNow().AddMinutes(10), site.Pages.Clock.GetUtcNow());
        await site.Host.Ok("/api/found/look");
        await site.Until(s => Site.Question(s) is not null);
        Assert.Equal(2, site.Looks.Count);
        Assert.True((await site.Host.State()).GetProperty("found").GetProperty("rows")[0].TryGetProperty("again", out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_the_airlines_site_down_the_flight_goes_on_and_the_look_goes_on_by_itself_once_it_answers(bool waits)
    {
        await using var site = await Site.Open(booked: true);
        site.Pages.Down = true;
        await site.Host.Ok("/api/flights", Dispatch);
        await site.Until(s => Site.Question(s) is not null);
        var row = (await site.Host.State()).GetProperty("found").GetProperty("rows")[0];
        Assert.Equal("unread", row.GetProperty("case").GetString());
        Assert.Contains("goOn", row.GetProperty("links").EnumerateArray().Select(l => l.GetString()).Append(row.GetProperty("main").GetString()));
        if (waits)
        {
            (site.Pages.Down, var looks) = (false, site.Looks.Count);
            site.Pages.Clock.Advance(TimeSpan.FromMinutes(1));
            // Nobody has wayPoint on a screen. What a turn of the worker leaves to do is done before the next one.
            for (var i = 0; i < 2; i++) await site.Host.AppsAnswered();
            Assert.Equal(looks, site.Looks.Count);
            site.Host.Hub.Subscribe();
            await site.Host.AppsAnswered();
            await site.Until(s => Site.Question(s) == "planProven");
        }
        else await site.Host.Ok("/api/found/go-on");
        Assert.Equal(!waits, Site.Flies(await site.Host.State()));
        Assert.All(site.Pages.Windows, w => Assert.Equal((0, 0), (w.Fronts + w.Behinds, w.Pressed.Count)));
    }

    [Theory]
    [InlineData("simbriefOffline")]
    [InlineData("justFly")]
    public async Task Risk_7_a_flight_without_an_airline_has_no_look_and_starts_at_once(string scenario)
    {
        await using var site = await Site.Open(booked: true);
        object typed = scenario == "justFly" ? new { scenario, from = "XEXA", to = "XEXB", asks = true }
            : new { scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00", asks = true };
        var state = await site.Host.Ok("/api/flights", typed);
        Assert.True(Site.Flies(state));
        Assert.False(state.TryGetProperty("found", out _));
        Assert.DoesNotContain(state.GetProperty("steps").EnumerateArray(), s => s.GetProperty("step").GetString() == "look");
        Assert.DoesNotContain(site.Pages.Windows, w => w.Request.Title.Contains("vAMSYS"));
    }

    [Fact]
    public async Task Another_flight_books_nothing_and_after_Open_bookings_the_look_comes_once_by_itself()
    {
        await using var site = await Site.Open(booked: true);
        await site.Host.Ok("/api/flights", Dispatch);
        await site.Until(s => Site.Question(s) is not null);
        Assert.Equal("one", Site.Bookings(await site.Host.State()));
        await site.Host.Ok("/api/found/other");
        // What the pilot does at the airline nobody knows before the next look.
        await site.Host.Ok("/api/airline/open");
        Assert.Equal("notKnown", Site.Bookings(await site.Host.State()));
        var bookings = site.Pages.Window;
        // The pilot cancels it there, and closes the window.
        site.Booked = false;
        bookings.Request.Hidden!();
        await site.Until(s => Site.Question(s) is null && s.TryGetProperty("found", out var found) && found.TryGetProperty("noBooking", out _));
        // The list named no airport, so it does not show that none is open.
        Assert.Equal("notKnown", Site.Bookings(await site.Host.State()));
        Assert.False(Site.Flies(await site.Host.State()));
        var windows = site.Looks.Count;
        await site.Host.Ok("/api/found/back");
        Assert.Equal(windows, site.Looks.Count);
        // The form is free, and a Dispatch starts at once.
        Assert.True(Site.Flies(await site.Host.Ok("/api/flights", Dispatch)));
    }

    /// <summary>A page that does not draw the question: it is never left without a flight, and nothing is booked.</summary>
    [Fact]
    public async Task A_page_that_does_not_ask_gets_its_flight_and_no_booking_page_presses()
    {
        await using var site = await Site.Open(booked: false);
        site.SignedOut = true;
        await site.Host.Ok("/api/flights", new { scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00" });
        await site.Until(Site.Flies);
        Assert.All(site.Pages.Windows, w => Assert.Empty(w.Pressed));
    }
}
