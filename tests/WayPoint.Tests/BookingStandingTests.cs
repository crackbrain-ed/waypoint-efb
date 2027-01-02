using System.Net;
using System.Text.Json;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class BookingStandingTests
{
    private const string Number = "778899";
    private static readonly SimSampled AtTheGate = Example().Signals().OfType<SimSampled>().First();

    internal sealed class Evening : IAsyncDisposable
    {
        private readonly PumpedSource _source = VamsysRunTests.AtTheStart();
        public readonly ScriptedPages Pages = new();
        public Host Host = null!;
        public ScriptedTracker Script = null!;
        public string Id = "", Pilot = "EXA0000", To = "XEXB", There = Number, Case = "";
        public bool Booked;
        private int _before;
        private ScriptedVatsim? _vatsim;

        public static async Task<Evening> Open(TempFolder folder, string window = "booking", bool books = true, bool flies = true, Func<TimeProvider, ScriptedVatsim>? vatsim = null, string? refreshed = null, bool booked = true, string dispatched = "")
        {
            var (e, script) = (new Evening(), Path.Combine(folder.Path, "tracker.jsonl"));
            await File.WriteAllLinesAsync(script, [$$"""{"at": 0, "window": "{{window}}"}""", .. refreshed is null ? Array.Empty<string>() : [$$"""{"on": "refresh", "window": "{{refreshed}}", "after": 1}"""]]);
            e.Case = dispatched;
            (e.Pages.Says, e.Script) = (e.Page, new(script, () => TimeSpan.FromHours(1), e._source.Hand));
            if (!flies) e._source.Hand.Advance(TimeSpan.FromMinutes(5));
            e._vatsim = vatsim?.Invoke(e._source.Hand);
            e.Host = await Host.Start(e._source, vatsim: e._vatsim, folder: folder, pages: e.Pages, booksForMe: books, windows: e.Pages.Clock, pegasus: e.Script, watch: new FixedProgramWatch(), handling: new(e.Script, e._source.Hand));
            e.Host.Page();
            foreach (var signal in Example().Signals().TakeWhile(s => s is not SimSampled)) (await e._source.Sink).TryWrite(signal);
            if (flies) await e.Fly(booked);
            return e;
        }

        private async Task Fly(bool booked)
        {
            await VamsysRunTests.SetUp(Host);
            await Host.Setup("pegasus", new { on = true });
            await Said(null, 1);
            if (_vatsim is not null) await Host.Setup("vatsim/window", new { on = true });
            await Host.Ok("/api/flights", new { scenario = _vatsim is null ? "vamsysOffline" : "vamsysVatsim", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00", asks = true });
            Assert.True(await Pages.Clock.Until(async () => (await Host.State()).GetProperty("flight").GetProperty("start").ValueKind == JsonValueKind.Object, 60));
            Id = Host.Latest.Flight!.Id;
            foreach (var open in Pages.Windows.Where(w => !w.Closed)) open.Ended(WayPoint.Core.Pages.PageEnd.Crashed);
            _before = Pages.Windows.Count;
            if (!booked) return;
            Host.Opener.BookingMade(Number, _source.Clock.GetUtcNow().AddSeconds(1));
            Booked = await Host.Command((s, now) => s.Booked(Id, Number, now));
            await Host.Ok($"/api/flights/{Id}/plan/read", new { reason = "made" });
            await Host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind != JsonValueKind.Null, 10);
            _before = Pages.Windows.Count;
        }

        public OutsideHold Fault() => OutsideHold.Down("vAMSYS", Pages.Clock.GetUtcNow().AddMinutes(10), Pages.Clock.GetUtcNow());
        private object? Page(Uri address)
        {
            var on = Booked && address.AbsolutePath.Contains("/booking");
            if (on && !address.AbsolutePath.EndsWith(There)) Pages.Windows.Last(w => w.Address == address).Load(new(address, "booking/" + There));
            // The list takes the last turn.
            if (Case == "no turn") Pages.Limit = OutsideHold.Refused("vAMSYS", Pages.Clock.GetUtcNow().AddMinutes(10), Pages.Clock.GetUtcNow());
            if (Case == "its page is down") Pages.Limit = Fault();
            return Case == "silent" ? null : new
            {
                ready = Case != "tracking already", origin = 1, path = address.AbsolutePath, signIn = Case == "signedOut", robot = Case == "robotCheck", listRead = Case is "" or "cut" or "no turn" or "its page is down", more = false,
                pageSize = false, mark = "1", rows = Array.Empty<object>(), from = Booked || Case == "cut" ? null : "XEXA", passengers = (string?)null, level = (string?)null, alternate = (string?)null,
                aircraft = Array.Empty<string>(), notices = Case == "noticesFirst" ? new { said = true, listed = true, unread = 2 } : null, pilot = Pilot, open = Booked,
                bookedFrom = on ? "XEXA" : null, bookedTo = on && To != "" ? To : null, bookedPlan = (string?)null,
            };
        }

        /// <summary>The tracker is looked at, a second a turn, until the booking is said to stand as given. Null: for all of the turns.</summary>
        public async Task<BookingStandingView?> Said(BookingStands? at, int turns = 90)
        {
            for (var i = 0; i < turns && (at is null || Standing?.At != at); i++)
            {
                _source.Hand.Advance(TimeSpan.FromSeconds(1));
                (await _source.Sink).TryWrite(AtTheGate with { At = _source.Hand.GetUtcNow() });
                await Host.SampleIn(_source.Hand.GetUtcNow());
                await Host.PollPegasus();
                if (_vatsim is not null) await Host.PollNetwork();
                await Pages.Clock.Until(() => Task.FromResult(!Host.Lists.Busy), 2);
                await Host.Round();
            }
            Assert.True(at is null || Standing?.At == at, $"{Standing}\n{string.Join('\n', Host.Log)}");
            return Standing;
        }

        public DateTimeOffset Now => _source.Hand.GetUtcNow();
        public BookingStandingView? Standing => Host.Latest.Flight?.BookingStanding;
        public async Task<HttpStatusCode> Fly(string? to, string id) => (await Host.Post($"/api/flights/{id}/booking/fly", new { from = to is null ? null : "XEXA", to })).Item1;
        public bool Starts => Script.Presses.Contains(TrackerStep.Start);
        public IReadOnlyList<ScriptedWindow> Looks => [.. Pages.Windows.Skip(_before).Where(w => !w.Address.AbsolutePath.Contains("/events"))];

        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            Assert.DoesNotContain(Host.Log, l => l.Contains(Number) || l.Contains("EXA0000"));
            Assert.All(Pages.Windows.Where(w => !w.Filing), w => Assert.Empty(w.Pressed));
        }
    }

    [Theory]
    [InlineData("booking", true)]
    [InlineData("noFlight", true)]
    [InlineData("booking", false)]
    public async Task Risk_3_and_4_one_look_as_the_tracker_starts_or_lists_nothing_and_no_other_while_the_flight_is_open(string window, bool on)
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder, window, on);
        // The gate is shut until the look is due, and after it.
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.Conflict, (await e.Host.Post("/api/airline/read", new { again = true })).Item1);
            // With the switch for the airline off nothing is read there, and nothing is said.
            Assert.Equal(on ? BookingStands.Stands : null, (await e.Said(null, 45))?.At);
            Assert.Equal(on ? [0] : [], e.Looks.Select(w => w.Fronts));
        }
        Assert.Contains(window == "booking" ? TrackerStep.Start : TrackerStep.Refresh, e.Script.Presses);
    }

    [Theory]
    [InlineData("signedOut", ListsAt.SignedOut)]
    [InlineData("robotCheck", ListsAt.RobotCheck)]
    [InlineData("noticesFirst", ListsAt.NoticesFirst)]
    [InlineData("limited", ListsAt.Limited)]
    [InlineData("no turn", ListsAt.Limited)]
    [InlineData("down", ListsAt.SiteDown)]
    [InlineData("held after a fault", ListsAt.SiteDown)]
    [InlineData("its page is down", ListsAt.SiteDown)]
    [InlineData("unreadable", ListsAt.Unreadable)]
    [InlineData("cut", ListsAt.Unreadable)]
    [InlineData("silent", ListsAt.NoAnswer)]
    [InlineData("another airline", ListsAt.None)]
    [InlineData("tracking already", ListsAt.None)]
    public async Task Risk_2_a_page_that_proves_nothing_never_says_gone_and_the_start_goes_on(string what, ListsAt why)
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder);
        (e.Booked, e.Case, e.Pages.Down) = (what is "no turn" or "its page is down", what == "another airline" ? "" : what, what == "down");
        if (what == "held after a fault") e.Pages.Limit = e.Fault();
        if (what == "another airline") e.Pilot = "EXB0001";
        if (what == "limited") e.Pages.Limit = OutsideHold.Refused("vAMSYS", e.Pages.Clock.GetUtcNow().AddMinutes(10), e.Pages.Clock.GetUtcNow());
        if (what == "tracking already")
        {
            await e.Said(BookingStands.Reading);
            await e.Host.Command((s, now) => { s.TrackerArrived(e.Id, new(true, [TrackerSign.TrackingStarted]), now); return true; });
            e.Case = "";
        }
        var said = (await e.Said(BookingStands.NotKnown))!;
        Assert.Equal((why, false), (said.Why, said.Asks));
        await e.Said(null, 12);
        if (what != "tracking already") Assert.Contains(TrackerStep.Start, e.Script.Presses);
        Assert.All(e.Looks, w => Assert.Equal((0, true), (w.Fronts, w.Closed)));
    }

    [Theory]
    [InlineData("XEXC", Number)]
    [InlineData("XEXB", "778900")]
    public async Task Another_number_or_other_airports_are_told_as_changed(string to, string number)
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder);
        (e.To, e.There) = (to, number);
        Assert.Equal((to == "XEXB" ? null : to, to == "XEXB", number != Number), await e.Said(BookingStands.Changed) is { } said ? (said.To, said.SameAirports, said.OtherNumber) : default);
    }

    [Fact]
    public async Task Another_booking_whose_airports_were_not_read_is_not_said_to_have_the_same_and_is_not_flown()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder);
        (e.To, e.There) = ("", "778900");
        var said = (await e.Said(BookingStands.Changed))!;
        Assert.Equal((null, null, false, true, true), (said.From, said.To, said.SameAirports, said.OtherNumber, said.Asks));
        Assert.Equal([StandingPress.GoOn], said.Presses);
        Assert.Equal(HttpStatusCode.Conflict, await e.Fly(null, e.Id));
        await e.Host.Ok($"/api/flights/{e.Id}/booking/without");
        Assert.Null(await e.Said(null, 30));
        Assert.Equal((e.Id, false, "skipped"), (e.Host.Latest.Flight!.Id, e.Starts, (await e.Host.State()).GetProperty("flight").Ask("startPegasus")));
    }

    [Theory]
    [InlineData("XEXB", BookingStands.Stands)]
    [InlineData("XEXC", BookingStands.NotKnown)]
    [InlineData(null, BookingStands.NotKnown)]
    public async Task Risk_2_after_a_restart_only_the_flights_own_booking_is_said_to_stand(string? to, BookingStands said)
    {
        using var folder = new TempFolder();
        await using (await Evening.Open(folder)) { }
        await using var e = await Evening.Open(folder, flies: false);
        (e.Booked, e.To) = (to is not null, to ?? "");
        Assert.Equal(said == BookingStands.Stands ? null : ListsAt.None, (await e.Said(said))!.Why);
    }

    [Fact]
    public async Task After_the_pilots_answer_a_look_still_reading_asks_nothing_again()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder);
        e.Booked = false;
        await e.Said(BookingStands.Gone);
        await e.Host.Command((s, now) =>
        {
            s.StandingBegins(StandingLook.TrackerEmpty, now);
            Assert.Equal(CommandResult.Ok, s.GoOnUnbooked(e.Id, now));
            s.StandingRead(e.Id, new(ListsAt.Ready, Whole: true, SamePilot: true), now);
            return true;
        });
        Assert.Null(await e.Said(null, 1));
    }

    [Fact]
    public async Task Risk_1_a_booking_that_is_gone_books_nothing_by_itself_also_over_a_restart()
    {
        using var folder = new TempFolder();
        string id, title;
        await using (var e = await Evening.Open(folder))
        {
            e.Booked = false;
            await e.Said(BookingStands.Gone);
            await e.Said(null, 30);
            (id, title) = (e.Id, Assert.Single(e.Looks).Request.Title);
            // The PC goes after the press, before anything is booked.
            await e.Host.Ok($"/api/flights/{id}/booking/again");
            await e.Host.Command((_, _) => true);
            Assert.Equal((false, 2), (e.Standing!.Asks, e.Looks.Count));
        }
        await using var again = await Evening.Open(folder, flies: false);
        var asked = (await again.Said(null, 30))!;
        // Risk 5: the figures are away with the question, and the tracker's start waits for its answer.
        Assert.Equal((BookingStands.Gone, true, false), (asked.At, asked.Asks, again.Starts));
        Assert.Equal([StandingPress.BookAgain, StandingPress.GoOn], asked.Presses);
        Assert.DoesNotContain(again.Pages.Windows, w => w.Request.Title == title);
        await again.Host.Ok($"/api/flights/{id}/booking/without");
        Assert.Null(await again.Said(null, 90));
        Assert.Equal((id, true), (again.Host.Latest.Flight!.Id, again.Starts));
    }

    [Fact]
    public async Task Risk_1_a_restart_after_book_again_has_pressed_books_nothing_and_asks_nothing()
    {
        using var folder = new TempFolder();
        string id;
        await using (var e = await Evening.Open(folder))
        {
            (id, e.Booked) = (e.Id, false);
            await e.Said(BookingStands.Gone);
            await e.Host.Ok($"/api/flights/{id}/booking/again");
            Assert.True(await e.Host.Command((s, now) => s.BookingJobFor(id, null!) is { } job && s.MayBook(id, job.Site, job.Values, now)));
        }
        await using var again = await Evening.Open(folder, flies: false);
        var said = (await again.Said(null, 30))!;
        Assert.Equal((false, false), (said.Asks, again.Starts));
        Assert.Equal([StandingPress.GoOn], said.Presses);
        Assert.Equal(HttpStatusCode.Conflict, (await again.Host.Post($"/api/flights/{id}/booking/again")).Item1);
        // Every job only looks, and after "Go on without a booking" the press still counts.
        Assert.True(await again.Host.Command((s, _) => s.BookingJobFor(id, null!) is { LookOnly: true }));
        await again.Host.Ok($"/api/flights/{id}/booking/without");
        Assert.NotNull(await again.Host.Command((s, _) => s.OpenPress));
    }

    [Fact]
    public async Task The_tracker_s_countdown_does_not_go_on_while_it_is_booked_again()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder);
        e.Booked = false;
        await e.Said(BookingStands.Gone);
        // No turn of the tracker came between the question and its answer.
        Assert.NotNull(e.Host.Latest.Tracker);
        await e.Host.Ok($"/api/flights/{e.Id}/booking/again");
        await e.Said(null, 30);
        Assert.Equal((null, false), (e.Host.Latest.Tracker, e.Starts));
    }

    [Theory]
    [InlineData("still empty", 2)]
    [InlineData("the pilot refreshed it", 1)]
    [InlineData("the booking shows", 1)]
    public async Task After_book_again_the_tracker_is_refreshed_once_more_and_no_third_time(string what, int refreshes)
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder, "noFlight", refreshed: what == "the booking shows" ? "booking" : null);
        int Refreshes() => e.Script.Presses.Count(p => p == TrackerStep.Refresh);
        e.Booked = false;
        await e.Said(BookingStands.Gone);
        await e.Host.Ok($"/api/flights/{e.Id}/booking/again");
        await e.Said(null, 30);
        Assert.Equal(1, Refreshes());
        if (what == "the pilot refreshed it") await e.Host.Ok($"/api/flights/{e.Id}/asks/refreshPegasus/done");
        (e.Booked, e.There) = (true, "778900");
        Assert.True(await e.Host.Command((s, now) => s.Booked(e.Id, "778900", now)));
        for (var i = 0; i < 2; i++)
        {
            await e.Said(null, 90);
            Assert.Equal((refreshes, what == "the booking shows"), (Refreshes(), e.Starts));
        }
    }

    [Fact]
    public async Task With_booking_switched_off_a_booking_that_is_gone_offers_no_book_again()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder);
        e.Booked = false;
        await e.Said(BookingStands.Gone);
        await e.Host.Setup("airline/window", new { on = false });
        await e.Host.Command((_, _) => true);
        Assert.Equal([StandingPress.GoOn], e.Standing!.Presses);
        Assert.Equal(HttpStatusCode.Conflict, (await e.Host.Post($"/api/flights/{e.Id}/booking/again")).Item1);
    }

    [Theory]
    [InlineData("same")]
    [InlineData("after a restart")]
    [InlineData("another meanwhile")]
    [InlineData("signedOut")]
    public async Task Fly_this_booking_looks_again_and_flies_only_the_booking_that_was_shown(string what)
    {
        using var folder = new TempFolder();
        var e = await Evening.Open(folder);
        (e.To, e.There) = ("XEXC", "778900");
        await e.Said(BookingStands.Changed);
        var (id, looks) = (e.Id, e.Looks.Count);
        Assert.True(e.Standing!.Asks);
        Assert.Equal([StandingPress.FlyBooking, StandingPress.GoOn], e.Standing.Presses);
        if (what == "after a restart")
        {
            await e.DisposeAsync();
            e = await Evening.Open(folder, flies: false);
            (e.To, e.There, e.Booked, looks) = ("XEXC", "778900", true, 0);
        }
        await using var _ = e;
        Assert.Equal(HttpStatusCode.Conflict, await e.Fly("XEXD", id));
        if (what == "another meanwhile") e.There = "778901";
        if (what == "signedOut") e.Case = what;
        // A second press while it looks is the same press.
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK], [await e.Fly("XEXC", id), await e.Fly("XEXC", id)]);
        Assert.Equal((BookingStands.Changed, true), (e.Standing!.At, e.Standing.Asks));
        await e.Said(null, 10);
        Assert.Equal(looks + 1, e.Looks.Count);
        var flight = e.Host.Latest.Flight!;
        if (what is "same" or "after a restart")
        {
            Assert.NotEqual(id, flight.Id);
            Assert.Equal(("XEXA", "XEXC", null), (flight.Start!.From, flight.Start.To, flight.BookingStanding));
            return;
        }
        Assert.Equal((id, BookingStands.Changed, true, what == "signedOut" ? ListsAt.SignedOut : null, false),
            (flight.Id, flight.BookingStanding!.At, flight.BookingStanding.Asks, flight.BookingStanding.Why, e.Starts));
        await e.Host.Ok($"/api/flights/{id}/booking/without");
        Assert.Null(await e.Said(null, 30));
        Assert.Equal((false, "skipped"), (e.Starts, (await e.Host.State()).GetProperty("flight").Ask("startPegasus")));
    }

    [Fact]
    public async Task Risk_6_the_booking_s_plan_is_filed_only_once_the_old_plan_is_off_the_network()
    {
        using var folder = new TempFolder();
        ScriptedVatsim network = null!;
        await using var e = await Evening.Open(folder, vatsim: clock => network = new(clock) { Connected = ScriptedVatsim.Plan(Example().StartUtc.AddHours(-1)) with { Arrival = "XEXD" } });
        e.There = "778900";
        await e.Said(BookingStands.Changed);
        e.Host.Opener.BookingMade("778900", e.Now.AddSeconds(5));
        Assert.Equal(HttpStatusCode.OK, await e.Fly(null, e.Id));
        await e.Said(null, 70);
        Assert.NotEqual(e.Id, e.Host.Latest.Flight!.Id);
        JsonElement Filing(JsonElement state) => state.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "submitFiling");
        Assert.StartsWith("You are still connected as", Filing(await e.Host.State()).GetProperty("line").GetString());
        Assert.DoesNotContain("VATSIM filing window: working", e.Host.Log);
        network.Connected = null;
        await e.Said(null, 70);
        Assert.Contains("VATSIM filing window: working", e.Host.Log);
    }
}
