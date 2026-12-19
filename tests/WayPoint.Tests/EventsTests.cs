using WayPoint.Core.Booking;
using WayPoint.Core.Events;
using WayPoint.Core.Network;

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
        var events = EventsDocument.Parse(File.ReadAllText(Fixture("events.json")))!;
        Assert.Equal([9001, 9002, 9003, 9004], events.Select(e => e.Id));
        var first = events[0];
        Assert.Equal(("Example Harbour Fly-In", new EventRoute("XEXA", "XEXB")), (first.Name, first.Routes.Single()));
        Assert.Equal(["XEXB"], first.Airports);
        Assert.Equal("An invented fly-in at Example Harbour.", first.Description);
        Assert.Equal(new DateTimeOffset(2026, 1, 10, 9, 0, 0, TimeSpan.Zero), first.Start);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"data\": 3}")]
    public void A_feed_that_is_not_one_is_nothing(string json) => Assert.Null(EventsDocument.Parse(json));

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
            new("EDDF_TWR", "119.900"), new("EDDF_N_APP", "120.800"), new("EDDF_DEL", "121.900"), new("EDDF_ATIS", "118.020"),
            new("LON_CTR", "127.100"), new("EGLL_OBS", "199.998"), new("XEXA_GND", "121.700"),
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

    private static readonly Uri Origin = new("https://va.example.com/phoenix/flight-center/routes");

    private static EventCard Card(string id = "42") => new(id, $"/phoenix/events/{id}", "Nordic Horizons",
        ["Nordic Horizons", "Event", "10th January 26 09:00 to 10th January 26 15:00 UTC", "2,500 points", "3 registrations", "Flight time min 50m - 3h"]);

    [Fact]
    public void A_card_gives_the_name_kind_points_and_period()
    {
        var e = EventText.Card(Card(), Origin);
        Assert.Equal(("42", "Nordic Horizons", AirlineEventKind.Event, (int?)2500), (e.Id, e.Name, e.Kind, e.Points));
        Assert.Equal((Now.AddHours(-1), Now.AddHours(5)), (e.Start!.Value, e.End!.Value));
        Assert.Equal("Flight time min 50m - 3h", e.FlightTime);
        Assert.Equal("https://va.example.com/phoenix/events/42", e.Link);
        Assert.Empty(e.Airports);
    }

    [Fact]
    public void A_card_without_points_or_period_says_nothing_of_them()
    {
        var e = EventText.Card(new("7", "/phoenix/events/7", "Invented", ["Invented", "Tour", "12"]), Origin);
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
        var e = EventText.Detail(EventText.Card(new("41", "/phoenix/events/41", "Focus on Example Harbour", []), Origin), DetailPage);
        Assert.Equal((AirlineEventKind.Focus, (int?)100), (e.Kind, e.Points));
        Assert.Equal(["XEXB"], e.Airports);
        Assert.Equal(["XEXA", "XEXD"], e.Connected);
        Assert.Equal(["VATSIM"], e.Networks);
        Assert.True(e.VatsimRequired);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), e.Start);
    }

    [Fact]
    public void Airports_are_read_from_the_description_only_when_the_block_is_empty()
    {
        var page = DetailPage.Where(l => !l.Contains('|')).ToList();
        var e = EventText.Detail(EventText.Card(Card("43"), Origin), page);
        Assert.Equal(["XEXZ"], e.Airports);
        Assert.Empty(e.Connected);
    }

    [Fact]
    public void An_event_without_a_restriction_does_not_require_vatsim()
    {
        var e = EventText.Detail(EventText.Card(Card(), Origin), DetailPage.Where(l => l != "VATSIM").ToList());
        Assert.False(e.VatsimRequired);
    }

    private sealed class Answers(params VatsimRead<NetworkEventsRead>[] answers) : IVatsimEventsSource
    {
        public int Reads;
        public Task<VatsimRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct) =>
            Task.FromResult(answers[Math.Min(Reads++, answers.Length - 1)]);
    }

    private static VatsimRead<NetworkEventsRead> Got(DateTimeOffset at, params NetworkEvent[] events) => new VatsimRead<NetworkEventsRead>.Got(new(events, at), at);
    private static readonly VatsimRead<NetworkEventsRead> None = new VatsimRead<NetworkEventsRead>.NoAnswer(NoAnswerReason.Timeout);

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
            // Younger than 15 minutes: served from the copy, without a read.
            Assert.Equal((EventsAt.Ready, Now, 0, "XEXB"), (at, read!.ReadAt, again.Reads, read.Events.Single().Airports.Single()));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void The_view_holds_only_the_events_that_count_now_and_the_places_it_knows()
    {
        var events = EventsDocument.Parse(File.ReadAllText(Fixture("events.json")))!;
        var places = AirportPlaces.WithFile(Fixture("places.json"));
        var view = EventsView.Make(Now, new(EventsAt.None, null, []), EventsAt.Ready, new(events, Now), null, places);
        Assert.Equal([9001, 9003, 9002], view.Network.Select(e => e.Id));
        Assert.Equal([-30.5, -17.0], view.Places["XEXB"]);
        // ATC that can't be read is no answer at all, not "none".
        Assert.Null(view.Atc);
        Assert.Equal((51.5, -0.5), new AirportPlaces().Of("EGLL")!.Value);
        Assert.Null(new AirportPlaces().Of("XEXB"));
    }

    // The pages, look by look.
    private static readonly Uri List = new("https://va.example.com/phoenix/events");

    private static EventsLook Look(string path, IReadOnlyList<EventCard>? cards = null, bool more = false, IReadOnlyList<string>? lines = null,
        bool signIn = false) =>
        new(true, path, signIn, false, cards ?? [], more, string.Join(',', (cards ?? []).Select(c => c.Id)), lines ?? []);

    [Fact]
    public void The_list_its_next_page_and_each_events_page_are_read_and_only_next_is_pressed()
    {
        var steps = new AirlineEventSteps(new BookingLimits(), Origin);
        var t = Now;
        var page1 = Look("/phoenix/events", [Card("41"), Card("42")], more: true);
        Assert.IsType<EventsNext.Wait>(steps.Look(page1, List, 1, t));
        var next = Assert.IsType<EventsNext.Act>(steps.Look(page1, List, 1, t = t.AddSeconds(4)));
        Assert.Equal(EventsPageScript.Next, next.Command);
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
        var look = EventsPageScript.Parse("""
            {"ready":true,"path":"/phoenix/events","signIn":false,"robot":false,"more":true,"mark":"41",
             "cards":[{"id":"41","href":"/phoenix/events/41","name":"Invented","lines":["Invented","Event"]}],"lines":[]}
            """)!;
        Assert.Equal(("/phoenix/events", true, "41"), (look.Path, look.More, look.Cards.Single().Id));
        Assert.Null(EventsPageScript.Parse("{\"ready\":true}"));
        Assert.False(EventsPageScript.Parse("{\"ready\":false}")!.Ready);
    }
}
