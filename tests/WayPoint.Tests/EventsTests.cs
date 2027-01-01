using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Plugins.Vamsys;
using WayPoint.Plugins.Vatsim;

namespace WayPoint.Tests;

/// <summary>VATSIM's events and the airline's own: the time window, the ICAO match, the cache and its age, and "can't tell".</summary>
public sealed class EventsTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim", name);

    private static NetworkEvent Event(DateTimeOffset start, DateTimeOffset end, params string[] airports) =>
        new(1, "Event", "Invented", null, airports, [], start, end, null);

    [Fact]
    public void The_invented_feed_is_read_and_an_entry_that_cant_be_read_is_dropped()
    {
        var events = VatsimEvents.Parse(File.ReadAllText(Fixture("events.json")))!;
        Assert.Equal([9001, 9002, 9003, 9004], events.Select(e => e.Id));
        var first = events[0];
        Assert.Equal(("Example Harbour Fly-In", new ServiceRoute("XEXA", "XEXB")), (first.Name, first.Routes.Single()));
        Assert.Equal(["XEXB"], first.Airports);
        Assert.Equal("An invented fly-in at Example Harbour.", first.Description);
        Assert.Equal(new DateTimeOffset(2026, 1, 10, 9, 0, 0, TimeSpan.Zero), first.StartsAt);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"data\": 3}")]
    public void A_feed_that_is_not_one_is_nothing(string json) => Assert.Null(VatsimEvents.Parse(json));

    [Theory]
    [InlineData(0, 60, true)]        // on now
    [InlineData(-120, 0, true)]      // ends now
    [InlineData(-120, -1, false)]    // over
    [InlineData(120, 180, true)]     // starts in exactly 2 h
    [InlineData(121, 180, false)]    // starts later than 2 h
    public void An_event_counts_when_it_is_on_or_starts_within_two_hours(int startMinutes, int endMinutes, bool counts) =>
        Assert.Equal(counts, EventRules.Relevant(Event(Now.AddMinutes(startMinutes), Now.AddMinutes(endMinutes)), Now));

    [Fact]
    public void Atc_is_told_by_the_callsigns_prefix_only()
    {
        var atc = EventRules.AtcOnline([
            .. new[] { "EDDF_TWR", "EDDF_N_APP", "EDDF_DEL", "EDDF_ATIS", "LON_CTR", "EGLL_OBS", "XEXA_GND" }.Select(c => VatsimDocument.Station(c, "119.900")),
        ]);
        Assert.Equal(["DEL", "TWR", "APP"], atc["EDDF"]);
        Assert.Equal(["GND"], atc["XEXA"]);
        // A centre's FIR, an observer and an ATIS say nothing of an airport.
        Assert.False(atc.ContainsKey("LON") || atc.ContainsKey("EGLL"));
    }

    [Theory]
    [InlineData("Amsterdam Schiphol Airport | EHAM / AMS", "EHAM")]
    [InlineData("Example Field | XEXA / XEA", "XEXA")]
    [InlineData("Example Field | XEXA", "XEXA")]
    [InlineData("Book Flight From EHAM", null)]
    public void The_icao_is_read_between_the_bar_and_the_slash(string line, string? icao) => Assert.Equal(icao, EventText.Icao(line));

    [Fact]
    public void The_description_names_airports_after_a_dash() =>
        Assert.Equal(["ENGM", "XEXC"], EventText.FromDescription(["Fly to Oslo – ENGM and Harbour - XEXC.", "Points: 100"]));

    [Theory]
    [InlineData("1st December 26 09:00 to 1st January 27 09:00 UTC", "2026-12-01T09:00:00Z", "2027-01-01T09:00:00Z")]
    [InlineData("22nd March 2026 18:30 to 23rd March 2026 01:00 UTC", "2026-03-22T18:30:00Z", "2026-03-23T01:00:00Z")]
    public void A_period_is_read_in_utc(string text, string start, string end)
    {
        var period = EventText.Period(text)!.Value;
        Assert.Equal((DateTimeOffset.Parse(start), DateTimeOffset.Parse(end)), (period.Start, period.End));
    }

    [Theory]
    [InlineData("1st December 26 09:00 to 1st January 27 09:00")]  // no zone
    [InlineData("31st February 26 09:00 to 1st March 26 09:00 UTC")]
    [InlineData("soon to later UTC")]
    public void A_period_that_cant_be_told_is_none(string text) => Assert.Null(EventText.Period(text));

    private static readonly Uri Origin = new("https://va.example.com/phoenix/events");

    /// <summary>What the core makes of a card, and of the event's own page, on the pilot's network.</summary>
    private static AirlineEvent EventOf(AirlineEventCard card, IReadOnlyList<string>? page = null) =>
        (page is null ? AirlineEvent.Of(card, Origin) : AirlineEvent.Of(card, Origin).With(EventText.Page(page))).For(["VATSIM"]);

    private static AirlineEventCard Card(string id = "42") => EventText.Card(id, $"/phoenix/events/{id}", "Invented Horizons",
        ["Invented Horizons", "Event", "10th January 26 09:00 to 10th January 26 15:00 UTC", "2,500 points", "3 registrations", "You're Not Registered", "Flight time min 50m - 3h"]);

    [Fact]
    public void A_card_gives_the_name_kind_points_and_period()
    {
        var e = EventOf(Card());
        Assert.Equal(("42", "Invented Horizons", AirlineEventKind.Event, (int?)2500), (e.Id, e.Name, e.Kind, e.Points));
        Assert.Equal((Now.AddHours(-1), Now.AddHours(5)), (e.Start!.Value, e.End!.Value));
        Assert.Equal("Flight time min 50m - 3h", e.FlightTime);
        Assert.Equal("https://va.example.com/phoenix/events/42", e.Link);
        Assert.Empty(e.Airports);
    }

    [Theory]
    [InlineData("Invented Horizons")]
    [InlineData("Details")]  // The link says no name: the card's first line that can be one is it.
    [InlineData("")]
    public void Whether_the_pilot_is_registered_is_never_the_name_kind_or_points(string link)
    {
        var e = EventOf(EventText.Card("8", "/phoenix/events/8", link, ["You're Not Registered", "Invented Horizons", "Tour", "12"]));
        Assert.Equal(("Invented Horizons", AirlineEventKind.Tour, (int?)null), (e.Name, e.Kind, e.Points));
    }

    [Fact]
    public void A_card_without_points_or_period_says_nothing_of_them()
    {
        var e = EventOf(EventText.Card("7", "/phoenix/events/7", "Invented", ["Invented", "Tour", "12"]));
        Assert.Equal((AirlineEventKind.Tour, (int?)null, (DateTimeOffset?)null), (e.Kind, e.Points, e.Start));
    }

    private static readonly string[] DetailPage =
    [
        "Focus on Example Harbour", "Fly to and from the harbour – XEXZ.", "Register", "Details", "Type", "Focus Airport", "Points", "100",
        "Depart and Land during Event Time", "Start", "1st January 26 00:00", "End", "1st February 26 00:00",
        "Airports", "Arrive or Depart from this airport", "Example Harbour Airport | XEXB / XHB",
        "Connected Airports", "Airports with routes to or from Focus Airport", "Example Field | XEXA / XEA", "Example Coast Airport | XEXD / XED",
        "Book Flight From XEXB", "Book Flight To XEXB", "Restrictions", "Networks", "VATSIM", "Logbook", "No flights yet",
    ];

    [Fact]
    public void The_details_block_gives_the_airports_connected_airports_and_networks()
    {
        var e = EventOf(EventText.Card("41", "/phoenix/events/41", "Focus on Example Harbour", []), DetailPage);
        Assert.Equal((AirlineEventKind.Focus, (int?)100), (e.Kind, e.Points));
        Assert.Equal(["XEXB"], e.Airports);
        Assert.Equal(["XEXA", "XEXD"], e.Connected);
        Assert.Equal(["VATSIM"], e.Networks);
        Assert.True(e.NetworkRequired);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), e.Start);
    }

    [Fact]
    public void Airports_are_read_from_the_description_only_when_the_block_is_empty()
    {
        var page = DetailPage.Where(l => !l.Contains('|')).ToList();
        var e = EventOf(Card("43"), page);
        Assert.Equal(["XEXZ"], e.Airports);
        Assert.Empty(e.Connected);
    }

    [Fact]
    public void An_event_without_a_restriction_does_not_require_vatsim()
    {
        var e = EventOf(Card(), DetailPage.Where(l => l != "VATSIM").ToList());
        Assert.False(e.NetworkRequired);
    }

    private sealed class Answers(params NetworkRead<NetworkEventsRead>[] answers) : INetworkEventsSource
    {
        public int Reads;
        public Task<NetworkRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct) =>
            Task.FromResult(answers[Math.Min(Reads++, answers.Length - 1)]);
    }

    private static NetworkRead<NetworkEventsRead> Got(DateTimeOffset at, params NetworkEvent[] events) => new NetworkRead<NetworkEventsRead>.Got(new(events, at), at);
    private static readonly NetworkRead<NetworkEventsRead> None = new NetworkRead<NetworkEventsRead>.NoAnswer(NoAnswerReason.Timeout);

    [Fact]
    public async Task The_feed_is_read_at_most_once_an_hour_and_keeps_its_age()
    {
        var clock = new ManualClock();
        clock.SetWall(Now);
        var source = new Answers(Got(Now, Event(Now, Now.AddHours(1), "XEXB")), Got(Now.AddMinutes(61)));
        var cache = new NetworkEventsCache(source, clock, null);
        var (at, read) = await cache.GetAsync(default);
        Assert.Equal((EventsAt.Ready, Now, 1), (at, read!.ReadAt, read.Events.Count));
        clock.SetWall(Now.AddMinutes(59));
        (_, read) = await cache.GetAsync(default);
        Assert.Equal((1, Now), (source.Reads, read!.ReadAt));
        clock.SetWall(Now.AddMinutes(61));
        (_, read) = await cache.GetAsync(default);
        Assert.Equal((2, Now.AddMinutes(61)), (source.Reads, read!.ReadAt));
    }

    [Fact]
    public async Task A_failed_read_keeps_the_copy_with_its_time_and_without_one_says_nothing()
    {
        var clock = new ManualClock();
        clock.SetWall(Now);
        var cache = new NetworkEventsCache(new Answers(None), clock, null);
        Assert.Equal((EventsAt.NoAnswer, (NetworkEventsRead?)null), await cache.GetAsync(default));

        var held = new NetworkEventsCache(new Answers(Got(Now, Event(Now, Now.AddHours(1), "XEXB")), None), clock, null);
        await held.GetAsync(default);
        clock.SetWall(Now.AddMinutes(70));
        var (at, read) = await held.GetAsync(default);
        Assert.Equal((EventsAt.Ready, Now), (at, read!.ReadAt));
    }

    [Fact]
    public async Task The_stored_copy_comes_back_after_a_restart_with_its_time()
    {
        var file = Path.Combine(Path.GetTempPath(), $"wp-events-{Guid.NewGuid():N}.json");
        try
        {
            var clock = new ManualClock();
            clock.SetWall(Now);
            await new NetworkEventsCache(new Answers(Got(Now, Event(Now, Now.AddHours(1), "XEXB"))), clock, file).GetAsync(default);
            clock.SetWall(Now.AddMinutes(5));
            var again = new Answers(None);
            var (at, read) = await new NetworkEventsCache(again, clock, file).GetAsync(default);
            // Younger than an hour: served from the copy, without a read.
            Assert.Equal((EventsAt.Ready, Now, 0, "XEXB"), (at, read!.ReadAt, again.Reads, read.Events.Single().Airports.Single()));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task The_view_holds_only_the_events_that_count_now_and_the_places_it_knows()
    {
        var events = Assert.IsType<NetworkRead<NetworkEventsRead>.Got>(await Plugins.VatsimPlugged.Over(_ => File.ReadAllText(Fixture("events.json"))).ReadEventsAsync(default)).Value.Events;
        var places = AirportPlaces.WithFile(Fixture("places.json"));
        var view = EventsView.Make(Now, new(EventsAt.None, null, []), EventsAt.Ready, new(events, Now), null, places);
        Assert.Equal([9001, 9003, 9002], view.Network.Select(e => e.Id));
        Assert.Equal([-30.5, -17.0], view.Places["XEXB"]);
        // ATC that can't be read is no answer at all, not "none".
        Assert.Null(view.Atc);
        Assert.Equal((51.5, -0.5), new AirportPlaces().Of("EGLL")!.Value);
        Assert.Null(new AirportPlaces().Of("XEXB"));
    }

    [Fact]
    public async Task After_a_failure_the_feed_is_tried_once_more_in_a_minute_then_hourly_however_often_a_page_asks()
    {
        var clock = new ManualClock();
        clock.SetWall(Now);
        var source = new Answers(None);
        var cache = new NetworkEventsCache(source, clock, null);
        var reads = new List<int>();
        for (var minute = 0; minute <= 62; minute++)
        {
            clock.SetWall(Now.AddMinutes(minute));
            // The page's own retry, every minute and then some.
            for (var i = 0; i < 5; i++) await cache.GetAsync(default);
            if (reads.Count == 0 || reads[^1] != source.Reads) reads.Add(source.Reads);
            if (minute is >= 1 and <= 60) Assert.Equal(2, source.Reads);
        }
        Assert.Equal([1, 2, 3], reads);
    }

    [Fact]
    public async Task A_press_reads_the_feed_at_once_and_says_when_there_was_no_answer()
    {
        var clock = new ManualClock();
        clock.SetWall(Now);
        var source = new Answers(Got(Now), None, Got(Now));
        var cache = new NetworkEventsCache(source, clock, null);
        await cache.GetAsync(default);
        Assert.False(await cache.ReadAsync(default));
        Assert.Equal(EventsAt.Ready, cache.Held.At);
        Assert.True(await cache.ReadAsync(default));
        Assert.Equal(3, source.Reads);
    }

    /// <summary>The airline's invented events pages, as a window shows them.</summary>
    private sealed class EventPages : IPageWindowHost, IPageWindow
    {
        private Uri _at = null!;
        private bool _closed = true;
        private int _document;
        private PageRequest _request = null!;
        public int Events = 3, Opened;
        public List<string> Visited { get; } = [];
        public bool SignedOut, Silent, Robot, Fails, Blocked;
        /// <summary>The page loads itself again before every look.</summary>
        public bool Reloads;
        public Func<string, int> Status = _ => 200;
        public bool Closed => _closed;
        public Func<bool> MayShow { get; set; } = () => true;

        public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
        {
            (_request, _closed) = (request, false);
            Opened++;
            Go(request.Start);
            return this;
        }

        public void Go(Uri address)
        {
            (_at, _document) = (address, _document + 1);
            Visited.Add(address.AbsolutePath);
            _request.Answered?.Invoke(Status(address.AbsolutePath));
        }

        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            if (Fails) throw new InvalidOperationException();
            if (Reloads) _document++;
            if (_closed || Silent) return Task.FromResult<PageAnswer?>(null);
            var ids = _at.AbsolutePath == VamsysPages.Events && Status(_at.AbsolutePath) < 400 ? Enumerable.Range(1, Events).Select(i => $"{i}").ToList() : [];
            return Task.FromResult<PageAnswer?>(new(_document, _at, System.Text.Json.JsonSerializer.Serialize(new
            {
                ready = true, path = _at.AbsolutePath, signIn = SignedOut, robot = Robot, more = false, mark = string.Join(',', ids),
                cards = ids.Select(i => new { id = i, href = $"/phoenix/events/{i}", name = $"Invented {i}", lines = new[] { $"Invented {i}", "Event" } }),
                lines = ids.Count > 0 ? [] : DetailPage, notices = Blocked ? new { said = true, listed = true, unread = 2 } : null,
            })));
        }

        public void Front() { }
        public void Hide() { }
        public void Close() => _closed = true;
        public void Dispose() { }
    }

    private static readonly BookingSite Airline = BookingSite.For(AirlineSite.Parse("va.example.com")!);

    private sealed class Reading
    {
        public readonly ManualClock Clock = new();
        public readonly EventPages Pages = new();
        public readonly OutsideCalls Calls;
        public readonly AirlineEventsWindow Window;
        public readonly List<SessionState> Sessions = [];

        public Reading()
        {
            Calls = new(null, Clock, _ => { }, OutsideLimits.Sites);
            Window = new(new OutsidePages(Pages, Calls, Clock), Clock, VamsysPages.At, session: Sessions.Add, network: () => ["VATSIM"]);
        }

        public int Turns => Calls.Today().GetValueOrDefault(OutsideSite.VamsysPage);

        /// <summary>Looks at the pages until the reading is over.</summary>
        public async Task Finish()
        {
            for (var i = 0; i < 1000 && Window.Busy; i++)
            {
                Clock.Advance(TimeSpan.FromSeconds(4));
                await Window.LookAsync();
            }
            Assert.False(Window.Busy);
        }
    }

    [Fact]
    public async Task Sixty_events_leave_ten_turns_for_a_booking_and_the_rest_is_read_in_the_next_hour()
    {
        var r = new Reading { Pages = { Events = 60 } };
        Assert.Null(r.Window.Read(Airline));
        await r.Finish();
        var view = r.Window.View;
        // The list and 49 events: what was read is kept, and the rest shows what its card does.
        Assert.Equal((EventsAt.Ready, 60, 50), (view.At, view.Events.Count, r.Turns));
        Assert.Equal(49, view.Events.Count(e => e.Airports.Count > 0));
        Assert.Equal("wayPoint stopped at its own limit for vAMSYS. It can read the rest at 11:00Z.", view.Limit);
        Assert.True(r.Pages.Closed);
        // A press now opens nothing and costs no turn, and does not touch what is held.
        Assert.Equal("wayPoint has read vAMSYS 50 times this hour, which is its own limit. It can read again at 11:00Z.", r.Window.Read(Airline, again: true)?.Words);
        Assert.Equal((1, 50, EventsAt.Ready), (r.Pages.Opened, r.Turns, r.Window.View.At));
        for (var i = 0; i < 10; i++)
        {
            Assert.False(r.Calls.Take(OutsideSite.VamsysPage).No);
            r.Clock.Advance(TimeSpan.FromSeconds(2));
        }
        Assert.True(r.Calls.Take(OutsideSite.VamsysPage).No);

        r.Clock.SetWall(Now.AddHours(1));
        r.Pages.Visited.Clear();
        Assert.Null(r.Window.Read(Airline));
        await r.Finish();
        // Only the list and the pages not yet held.
        Assert.Equal(["/phoenix/events", .. Enumerable.Range(50, 11).Select(i => $"/phoenix/events/{i}")], r.Pages.Visited);
        view = r.Window.View;
        Assert.True(view.Limit is null && view.Events.All(e => e.Airports.Count > 0));
    }

    [Fact]
    public void Turns_are_left_over_in_the_day_as_in_the_hour()
    {
        var clock = new ManualClock();
        var calls = new OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        for (var taken = 0; taken < 190; taken++)
        {
            if (taken % 50 == 0) clock.SetWall(Now.AddHours(taken / 50));
            Assert.Null(calls.Until(OutsideSite.VamsysPage, 10));
            calls.Take(OutsideSite.VamsysPage);
            clock.Advance(TimeSpan.FromSeconds(3));
        }
        clock.SetWall(Now.AddHours(5));
        Assert.Equal(new DateTimeOffset(2026, 1, 11, 0, 0, 0, TimeSpan.Zero), calls.Until(OutsideSite.VamsysPage, 10)?.At);
        Assert.Null(calls.Until(OutsideSite.VamsysPage));
    }

    [Fact]
    public async Task Notices_before_the_events_end_the_reading_as_what_they_are()
    {
        var r = new Reading { Pages = { Events = 0, Blocked = true } };
        Assert.Null(r.Window.Read(Airline));
        await r.Finish();
        Assert.Equal((EventsAt.NoticesFirst, (DateTimeOffset?)null, 1), (r.Window.View.At, r.Window.View.ReadAt, r.Turns));
        Assert.Equal([SessionState.SignedIn], r.Sessions);
    }

    [Fact]
    public async Task A_hundred_calls_open_one_window_and_after_a_failure_none_opens_for_a_minute()
    {
        var r = new Reading { Pages = { SignedOut = true } };
        for (var i = 0; i < 100; i++) Assert.Null(r.Window.Read(Airline, again: true));
        Assert.Equal((1, 1), (r.Pages.Opened, r.Turns));
        await r.Finish();
        Assert.Equal((EventsAt.SignedOut, (DateTimeOffset?)null), (r.Window.View.At, r.Window.View.ReadAt));
        for (var i = 0; i < 100; i++)
            Assert.Equal("wayPoint tried vAMSYS a moment ago. It can read again at 10:02Z.", r.Window.Read(Airline, again: i % 2 == 0)?.Words);
        Assert.Equal((1, 1), (r.Pages.Opened, r.Turns));
        r.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(r.Window.Read(Airline));
        Assert.Equal(2, r.Pages.Opened);
    }

    [Fact]
    public async Task An_hour_of_failing_presses_leaves_ten_turns_and_a_press_works_in_the_next()
    {
        var r = new Reading { Pages = { SignedOut = true } };
        while (r.Clock.GetUtcNow() < Now.AddMinutes(59))
        {
            r.Window.Read(Airline, again: true);
            await r.Finish();
            r.Clock.Advance(TimeSpan.FromSeconds(20));
        }
        Assert.InRange(r.Turns, 40, 50);
        while (r.Calls.Until(OutsideSite.VamsysPage, AirlineEventsWindow.KeptForBooking) is null)
        {
            r.Calls.Take(OutsideSite.VamsysPage);
            r.Clock.Advance(TimeSpan.FromMilliseconds(1));
        }
        Assert.Equal(50, r.Turns);
        r.Clock.SetWall(Now.AddMinutes(59.5));
        var opened = r.Pages.Opened;
        Assert.Contains("at 11:00Z", r.Window.Read(Airline, again: true)?.Words);
        Assert.Equal((EventsAt.Limited, opened), (r.Window.View.At, r.Pages.Opened));
        Assert.NotNull(r.Window.View.Limit);
        r.Clock.SetWall(Now.AddHours(1));
        r.Pages.SignedOut = false;
        Assert.Null(r.Window.Read(Airline, again: true));
        await r.Finish();
        Assert.Equal((EventsAt.Ready, 3), (r.Window.View.At, r.Window.View.Events.Count));
    }

    [Fact]
    public async Task A_failed_reading_keeps_the_events_with_their_time_and_says_why()
    {
        var r = new Reading();
        r.Window.Read(Airline);
        await r.Finish();
        var read = r.Window.View.ReadAt;
        // Held for an hour, unless it is pressed for.
        r.Clock.Advance(TimeSpan.FromMinutes(58));
        Assert.Null(r.Window.Read(Airline));
        Assert.Equal(1, r.Pages.Opened);
        r.Pages.Silent = true;
        r.Window.Read(Airline, again: true);
        Assert.Equal((EventsAt.Reading, 3), (r.Window.View.At, r.Window.View.Events.Count));
        await r.Finish();
        Assert.Equal((EventsAt.NoAnswer, read, 3), (r.Window.View.At, r.Window.View.ReadAt, r.Window.View.Events.Count));
    }

    [Fact]
    public async Task An_error_page_is_never_an_empty_list_and_an_events_error_page_does_not_stop_the_others()
    {
        var r = new Reading { Pages = { Status = _ => 500 } };
        r.Window.Read(Airline);
        await r.Finish();
        Assert.Equal((EventsAt.NoAnswer, (DateTimeOffset?)null), (r.Window.View.At, r.Window.View.ReadAt));

        r = new Reading { Pages = { Status = path => path.EndsWith("/2") ? 404 : 200 } };
        r.Window.Read(Airline);
        await r.Finish();
        Assert.Equal((EventsAt.Ready, "1,3"), (r.Window.View.At, string.Join(',', r.Window.View.Events.Where(e => e.Airports.Count > 0).Select(e => e.Id))));
        // A read that worked and found none.
        r = new Reading { Pages = { Events = 0 } };
        r.Window.Read(Airline);
        await r.Finish();
        Assert.Equal((EventsAt.Ready, 0), (r.Window.View.At, r.Window.View.Events.Count));
    }

    [Fact]
    public async Task A_page_that_keeps_loading_itself_ends_the_reading_in_time()
    {
        var r = new Reading { Pages = { Robot = true, Reloads = true } };
        var from = r.Clock.GetUtcNow();
        r.Window.Read(Airline);
        await r.Finish();
        Assert.Equal(EventsAt.Unreadable, r.Window.View.At);
        Assert.InRange(r.Clock.GetUtcNow() - from, TimeSpan.Zero, TimeSpan.FromSeconds(15));

        // No check, only a page that never stands still.
        r = new Reading { Pages = { Reloads = true } };
        from = r.Clock.GetUtcNow();
        r.Window.Read(Airline);
        await r.Finish();
        Assert.Equal(EventsAt.Unreadable, r.Window.View.At);
        Assert.InRange(r.Clock.GetUtcNow() - from, TimeSpan.Zero, TimeSpan.FromSeconds(80));

        // A window that can't be asked.
        r = new Reading { Pages = { Fails = true } };
        r.Window.Read(Airline);
        await r.Finish();
        Assert.Equal(EventsAt.NoAnswer, r.Window.View.At);
    }

    [Fact]
    public async Task A_reading_says_whether_the_pilot_is_signed_in_and_signing_in_ends_only_that_wait()
    {
        var r = new Reading { Pages = { SignedOut = true } };
        r.Window.Read(Airline);
        await r.Finish();
        Assert.Equal([SessionState.SignedOut], r.Sessions);
        r.Window.SignedIn();
        r.Pages.SignedOut = false;
        Assert.Null(r.Window.Read(Airline));
        await r.Finish();
        Assert.Equal([SessionState.SignedOut, SessionState.SignedIn], r.Sessions);

        // Any other failure keeps its minute, and says nothing of the sign-in.
        r = new Reading { Pages = { Silent = true } };
        r.Window.Read(Airline);
        await r.Finish();
        r.Window.SignedIn();
        Assert.NotNull(r.Window.Read(Airline));
        Assert.Empty(r.Sessions);

        // The turns of a booking stay, signed in or not.
        r = new Reading { Pages = { SignedOut = true } };
        r.Window.Read(Airline);
        await r.Finish();
        while (r.Turns < 50)
        {
            r.Calls.Take(OutsideSite.VamsysPage);
            r.Clock.Advance(TimeSpan.FromSeconds(2));
        }
        r.Window.SignedIn();
        Assert.NotNull(r.Window.Read(Airline, again: true));
        Assert.Equal(1, r.Pages.Opened);
    }

    [Fact]
    public async Task Another_airline_during_a_reading_drops_what_was_read()
    {
        var r = new Reading();
        r.Window.Read(Airline);
        for (var i = 0; i < 4; i++)
        {
            r.Clock.Advance(TimeSpan.FromSeconds(4));
            await r.Window.LookAsync();
        }
        Assert.True(r.Window.Busy);
        r.Window.Forget();
        r.Clock.Advance(TimeSpan.FromMinutes(2));
        await r.Window.LookAsync();
        Assert.True(r.Pages.Closed);
        Assert.Equal((EventsAt.None, 0, (DateTimeOffset?)null), (r.Window.View.At, r.Window.View.Events.Count, r.Window.View.ReadAt));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://va.example.com/phoenix/events/42")]
    [InlineData("file://va.example.com/phoenix/events/42")]
    [InlineData("https://user@va.example.com/phoenix/events/42")]
    [InlineData("https://elsewhere.example/phoenix/events/42")]
    public void A_link_that_is_not_the_airlines_own_page_is_none(string href)
    {
        Assert.Null(EventOf(EventText.Card("42", href, "Invented", [])).Link);
        Assert.NotNull(EventOf(Card()).Link);
        if (href.StartsWith("https://elsewhere")) return;
        Assert.Null(VatsimEvents.Parse($$"""[{"id":1,"name":"Invented","link":"{{href}}","start_time":"2026-01-10T09:00:00Z","end_time":"2026-01-10T12:00:00Z"}]""")!.Single().Link);
    }

    // The pages, look by look.
    private static readonly Uri List = new("https://va.example.com/phoenix/events");

    private static AirlineEventsLook Look(string path, IReadOnlyList<AirlineEventCard>? cards = null, bool more = false, IReadOnlyList<string>? lines = null,
        bool signIn = false) =>
        new(true, path, signIn, false, [.. cards ?? []], more, string.Join(',', (cards ?? []).Select(c => c.Id)), lines?.Count ?? 0, lines is null ? null : EventText.Page(lines));

    [Fact]
    public void The_list_its_next_page_and_each_events_page_are_read_and_only_next_is_pressed()
    {
        var steps = new AirlineEventSteps(new BookingLimits(), Origin);
        var t = Now;
        var page1 = Look("/phoenix/events", [Card("41"), Card("42")], more: true);
        Assert.IsType<EventsNext.Wait>(steps.Look(page1, List, 1, t));
        var next = Assert.IsType<EventsNext.Act>(steps.Look(page1, List, 1, t = t.AddSeconds(4)));
        Assert.Equal(AirlineCommand.NextEvents, next.Command);
        // The same page until Livewire draws the next.
        Assert.IsType<EventsNext.Wait>(steps.Look(page1, List, 1, t = t.AddSeconds(1)));
        var page2 = Look("/phoenix/events", [Card("43")]);
        Assert.IsType<EventsNext.Wait>(steps.Look(page2, List, 1, t = t.AddSeconds(1)));
        var go = Assert.IsType<EventsNext.Go>(steps.Look(page2, List, 1, t = t.AddSeconds(4)));
        Assert.Equal("https://va.example.com/phoenix/events/41", go.Address.ToString());
        foreach (var id in new[] { "41", "42", "43" })
        {
            var at = new Uri($"https://va.example.com/phoenix/events/{id}");
            var detail = Look($"/phoenix/events/{id}", lines: DetailPage);
            Assert.IsType<EventsNext.Wait>(steps.Look(detail, at, 2, t = t.AddSeconds(1)));
            var after = steps.Look(detail, at, 2, t = t.AddSeconds(4));
            Assert.True(id == "43" ? after is EventsNext.Done : after is EventsNext.Go);
        }
        Assert.Equal(EventsAt.Ready, steps.At);
        Assert.Equal(["41", "42", "43"], steps.Events.Select(e => e.Id));
        Assert.All(steps.Events, e => Assert.Equal(["XEXB"], e.Airports));
    }

    [Fact]
    public void A_sign_in_ends_the_reading_with_nothing_said()
    {
        var steps = new AirlineEventSteps(new BookingLimits(), Origin);
        Assert.IsType<EventsNext.Done>(steps.Look(Look("/sign-in", signIn: true), new("https://va.example.com/sign-in"), 1, Now));
        Assert.Equal((EventsAt.SignedOut, 0), (steps.At, steps.Events.Count));
    }

    [Fact]
    public void A_page_that_never_loads_is_no_answer()
    {
        var steps = new AirlineEventSteps(new BookingLimits(), Origin);
        Assert.IsType<EventsNext.Wait>(steps.Look(null, null, 0, Now));
        Assert.IsType<EventsNext.Done>(steps.Look(null, null, 0, Now.AddSeconds(61)));
        Assert.Equal(EventsAt.NoAnswer, steps.At);
    }

    [Fact]
    public void The_scripts_answer_is_parsed_and_a_wrong_one_is_none()
    {
        var look = VamsysPages.EventsOf("""
            {"ready":true,"path":"/phoenix/events","signIn":false,"robot":false,"more":true,"mark":"41",
             "cards":[{"id":"41","href":"/phoenix/events/41","name":"Invented","lines":["Invented","Event"]}],"lines":[]}
            """)!;
        Assert.Equal(("/phoenix/events", true, "41"), (look.Path, look.More, look.Cards.Single().Id));
        Assert.Null(VamsysPages.EventsOf("{\"ready\":true}"));
        Assert.False(VamsysPages.EventsOf("{\"ready\":false}")!.Ready);
    }
}
