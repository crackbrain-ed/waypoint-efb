using System.Text.RegularExpressions;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The look before a flight of the airline, on the session alone: what was found, what is asked, and that nothing is ever booked beside it.</summary>
public sealed class FoundTests : IDisposable
{
    private const string Number = "700123", Shown = "vamsys.json";
    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];
    private FlightStore _store;
    private FlightSession _session;
    private SetupSettings _setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), Member = MemberId.Parse("9000001"),
    };

    public FoundTests() => (_store, _session) = Open();

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private (FlightStore, FlightSession) Open()
    {
        var store = FlightStore.Open(_folder.Db);
        return (store, new(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, _log.Add, plugins: BuiltIns(), presses: new(_folder.Path, _log.Add)));
    }

    private void Reopen()
    {
        _store.Dispose();
        (_store, _session) = Open();
    }

    private static readonly OpenBooking Route = new("XEXA", "XEXB", null, null);

    private void List(OpenBooking? open, string? number = Number, string? plan = null, ListsAt at = ListsAt.Ready, int read = 0) =>
        _session.AirlineSeen(new(at, false, false, at == ListsAt.Ready ? At(read) : null, open, open is null ? null : new(number, plan)));

    /// <summary>Does what the look asks for, as the worker does, and gives what it wants to start.</summary>
    private LookNext? Go(PlanAnswer.Got? plan, int t, TrackerSeen? tracker = null)
    {
        while (_session.NextOfLook(At(t)) is { } next)
        {
            if (next is LookNext.ReadTracker) _session.TrackerFound(tracker ?? TrackerSeen.Nothing(At(t)));
            else if (next is LookNext.ReadPlan)
            {
                _session.PlanLooked(new("checking", null), null);
                _session.PlanAnswered(plan, At(t));
                _session.PlanLooked(new(plan is null ? "failed" : "found", null, plan is null ? null : At(t)), plan?.Plan);
            }
            else return next;
        }
        return null;
    }

    private LookNext? Dispatch(PlanAnswer.Got? plan = null, int t = 1, string scenario = Tools.VamsysOffline, TrackerSeen? tracker = null)
    {
        _session.LookFirst(Asked(scenario), At(t));
        return Go(plan, t, tracker);
    }

    /// <summary>As a page that draws the question sends it.</summary>
    private static StartRequest Asked(string scenario = Tools.VamsysOffline) => Plans.Start(scenario) with { Asks = true };

    /// <summary>"Fly this booking", or "Yes, fly it", at the booking that was shown.</summary>
    private CommandResult Press(string? its, int t, string to = "XEXB") => _session.FlyBooking(Tools.VamsysOffline, its, ("XEXA", to), At(t));

    private FoundView Found(int t = 2) => _session.Snapshot(At(t)).Found!;
    private FoundRow Question(int t = 2) => Found(t).Rows[0];

    private static PlanAnswer.Got Plan(string? tag = null, string file = Shown) => Plans.Read(file) is var got && tag is null ? got : got with { Plan = got.Plan with { StaticId = tag } };

    private sealed class Silent : IBookingJobTold
    {
        public void At(string icao) { }
        public void Step(BookingStep step) { }
        public Task<DateTimeOffset?> MayPressAsync(BookingValues read) => Task.FromResult<DateTimeOffset?>(null);
        public void NotMade(DateTimeOffset recorded, bool noPart) { }
        public void Booked(string number) { }
        public void NoWindow() { }
    }

    private BookingJob? Job() => _session.BookingJobFor(_session.FlightId!, new Silent());
    private bool MayPress(int t) => _session.MayBook(_session.FlightId!, Job()?.Site ?? BookingSite.For(_setup.Airline!), Job()?.Values ?? BookingValues.None, At(t));

    /// <summary>What books, or opens a page for a new booking by itself.</summary>
    private void AssertNothingBooks(int t)
    {
        Assert.False(_session.OpensAirline && Job() is not { LookOnly: true }, "a page for a new booking opens by itself");
        Assert.True(Job() is null or { LookOnly: true } or { ByHand: true }, $"{Job()}");
        Assert.False(MayPress(t));
        Assert.Null(_session.OpenPress);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Risk_1_with_a_booking_found_or_the_list_unread_nothing_books_also_after_a_restart(bool booksForMe)
    {
        _setup = _setup with { BookForMe = booksForMe };
        // Found: the question holds the Dispatch.
        List(Route);
        Assert.Null(Dispatch(Plan("vamsys-" + Number)));
        Assert.Null(_session.FlightId);
        // Flown: at once, once the restart is over, and after "Book it for me".
        Assert.Equal(CommandResult.Ok, Press(null, 3));
        Assert.IsType<LookNext.Fly>(Go(null, 3));
        Assert.Equal(CommandResult.Ok, _session.StartFound(Tools.VamsysOffline, At(3)));
        AssertNothingBooks(4);
        Reopen();
        AssertNothingBooks(5);
        Assert.Equal("900000002", _session.Snapshot(At(5)).Flight!.Plan?.RequestId);
        _session.BookForMe(_session.FlightId!, () => Assert.Fail("There is nothing to look for."), At(6));
        AssertNothingBooks(7);
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(8)));

        // Unread, and the pilot goes on. Notices that stand before the list are no word that nothing is booked.
        List(null, at: ListsAt.Unreadable);
        Assert.Null(Dispatch(t: 10));
        Assert.Equal(FoundCase.Unread, Question(11).Case);
        List(null, at: ListsAt.NoticesFirst);
        Assert.Equal((FoundCase.Unread, (DateTimeOffset?)null), (Question(11).Case, Found(11).NoBooking));
        Assert.Equal(CommandResult.Ok, _session.StartUnseen(_session.GoesOn(At(11))!, At(11)));
        AssertNothingBooks(12);
        Reopen();
        AssertNothingBooks(13);
    }

    /// <summary>A flight was stopped after the press that books, and no answer came. Shown now, the booking is the one of that press; not shown, it is only looked for.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_press_of_a_stopped_flight_is_looked_for_and_not_made_again(bool shows)
    {
        Assert.True(new BookingPressFile(_folder.Path, _log.Add).Add(new("vamsys", "airline.example", "XEXA", "XEXB", At(-5))));
        Reopen();
        List(shows ? Route : null);
        var next = Dispatch(Plan("vamsys-" + Number));
        if (shows)
        {
            Assert.Null(next);
            Fly(Plan("vamsys-" + Number), 3);
            AssertNothingBooks(4);
            return;
        }
        Assert.Equal(CommandResult.Ok, _session.Start(Assert.IsType<LookNext.Start>(next).Asked, At(3)));
        Assert.Equal((At(-5), true), (_session.OpenPress, Job()!.LookOnly));
        Assert.False(MayPress(4));
    }

    [Fact]
    public void Without_a_booking_the_Dispatch_goes_on_by_itself()
    {
        List(null);
        Assert.IsType<LookNext.Start>(Dispatch());
        Assert.Equal(At(0), Found().NoBooking);
    }

    /// <summary>The proof, in its order: the page's link, the tag with the number, and then only the pilot's own yes.</summary>
    [Theory]
    [InlineData("900000002", "vamsys-1", Shown, false, PlanOfBooking.Linked)]
    [InlineData(null, "vamsys-" + Number, Shown, false, PlanOfBooking.Numbered)]
    [InlineData(null, "vamsys-1", Shown, false, PlanOfBooking.NotProven)]
    [InlineData(null, "wp-test", Shown, false, PlanOfBooking.Other)]
    [InlineData("900000003", "vamsys-" + Number, "differs.json", false, PlanOfBooking.Other)]
    [InlineData("900000002", "vamsys-" + Number, Shown, true, PlanOfBooking.Flown)]
    public void Risk_2_a_plan_is_the_bookings_only_by_proof_or_the_pilots_yes(string? linked, string tag, string file, bool flown, PlanOfBooking said)
    {
        var plan = Plan(tag, file);
        Assert.Equal(said, BookingProof.Of(plan.Plan, new("XEXA", "XEXB", Number, linked), "vamsys-", flown ? new HashSet<string> { plan.Plan.RequestId } : new HashSet<string>()));
        if (flown) return;
        List(Route, plan: linked);
        Dispatch(plan);
        var proven = said is PlanOfBooking.Linked or PlanOfBooking.Numbered;
        Assert.Equal(proven ? FoundCase.PlanProven : said == PlanOfBooking.NotProven ? FoundCase.PlanAsked : FoundCase.PlanMissing, Question().Case);
        // Another flight's plan can't be said yes to, and an unproven one waits for the yes.
        if (!proven) Assert.Equal(said == PlanOfBooking.NotProven, Press(plan.Plan.RequestId, 3) == CommandResult.Ok);
        else Assert.Equal(CommandResult.Ok, Press(null, 3));
        if (said == PlanOfBooking.Other) Assert.Equal(CommandResult.Ok, Press(null, 3));
        Assert.IsType<LookNext.Fly>(Go(plan, 3));
        Assert.Equal(CommandResult.Ok, _session.StartFound(Tools.VamsysOffline, At(3)));
        Assert.Equal(said == PlanOfBooking.Other ? null : plan.Plan.RequestId, _session.Snapshot(At(4)).Flight!.Plan?.RequestId);
        // Read again by the flight, another flight's plan is still not taken.
        if (said == PlanOfBooking.Other) Assert.Null(ReadInFlight(plan, 5));
    }

    private string? ReadInFlight(PlanAnswer.Got plan, int t)
    {
        var ticket = _session.PlanRead(_session.FlightId!, ReadReason.MadeThePlan).Ticket!;
        _session.PlanArrived(ticket, plan, At(t));
        return _session.Snapshot(At(t)).Flight!.Plan?.RequestId;
    }

    [Fact]
    public void No_it_is_not_flies_the_booking_without_that_plan()
    {
        var plan = Plan("vamsys-1");
        List(Route);
        Dispatch(plan);
        Assert.Equal((FoundPress.ItsPlan, "900000002"), (Question().Main, Question().Plan!.Id));
        Assert.Equal(CommandResult.Ok, _session.NotItsPlan("900000002"));
        Assert.Equal(FoundCase.PlanMissing, Question().Case);
        Press(null, 3);
        Go(plan, 3);
        _session.StartFound(Tools.VamsysOffline, At(3));
        Assert.Null(_session.Snapshot(At(4)).Flight!.Plan);
        Assert.StartsWith("Generate the plan on the booking's page", _session.Snapshot(At(4)).Flight!.Asks.Single(a => a.Id == "makePlan").Line);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Risk_3_a_booking_that_was_flown_and_reported_is_not_offered(bool said)
    {
        Flown(said);
        List(Route);
        Assert.Null(Dispatch(Plan("vamsys-" + Number)));
        Assert.Equal((FoundCase.Flown, FoundPress.OpenBookings, At(-3600)), (Question().Case, Question().Main, Question().FlownAt));
        Assert.DoesNotContain(Found().Rows, r => r.Main == FoundPress.FlyBooking || r.Links.Contains(FoundPress.FlyBooking));
        Assert.Equal(CommandResult.QuestionChanged, Press(null, 3));
    }

    /// <param name="said">The pilot said that the report was sent; false: it was seen.</param>
    private void Flown(bool said)
    {
        var flown = new StoredFlight { Id = "flown", Status = FlightStatus.Completed, Source = "real", StartedAt = At(-9000), EndedAt = At(-3600), Start = new(Tools.VamsysOffline, "XEXA", "XEXB", At(-9000)),
            State = new() { Booking = new(At(-9000), Number, At(-9000)) { ReportSaid = said } } };
        _store.Save(new(flown, [], [], []) { Network = said ? null : new([], [], [new(AskIds.Shown(AskId.TrackerComplete), "seen", At(-3700), At(-3650), "seen", null)]) });
    }

    [Fact]
    public void Risk_5_the_bookings_number_is_in_no_answer_and_in_no_log()
    {
        List(Route);
        Dispatch(Plan("vamsys-" + Number));
        string Sent(int t) => System.Text.Json.JsonSerializer.Serialize(_session.Snapshot(At(t)), Snapshot.Json);
        Assert.DoesNotContain(Number, Sent(2));
        Press(null, 3);
        Go(null, 3);
        _session.StartFound(Tools.VamsysOffline, At(3));
        Assert.Equal(Number, _store.Load(_session.FlightId!)!.State.Booking!.Number);
        Assert.DoesNotContain(Number, Sent(4));
        _session.Cancel(_session.FlightId!, At(5));
        Assert.Equal(Number, Assert.Single(_store.LoadCancelled()).Booking);
        Assert.DoesNotContain(Number, Sent(6));
        Assert.DoesNotContain(_log, l => l.Contains(Number));
        object[] kept = [new BookingRecord(null, Number, null), new BookingMark(Number, null), new BookedFlight("XEXA", "XEXB", Number, null), _store.LoadCancelled()[0]];
        Assert.All(kept, k => Assert.DoesNotContain(Number, $"{k}"));
    }

    /// <summary>Stopped, and the same booking flown again: its plan is from before the stop and is taken all the same.</summary>
    [Fact]
    public void After_a_stop_the_plan_of_the_same_booking_is_taken()
    {
        var plan = Plan("vamsys-" + Number);
        List(Route);
        Dispatch(plan);
        Fly(plan, 3);
        Assert.Equal("900000002", _session.Snapshot(At(4)).Flight!.Plan?.RequestId);
        _session.Cancel(_session.FlightId!, At(300));
        Assert.Equal(("XEXA", "XEXB", true), (_session.Snapshot(At(301)).Offer!.Kept!.Booked!.From, _session.Snapshot(At(301)).Offer!.Kept!.Booked!.To, _session.Snapshot(At(301)).Offer!.Kept!.Booked!.Plan));
        List(Route, read: 302);
        Dispatch(plan, 302);
        Assert.Equal(FoundCase.PlanProven, Question(303).Case);
        Fly(plan, 303);
        Assert.Equal("900000002", _session.Snapshot(At(304)).Flight!.Plan?.RequestId);
    }

    /// <summary>The booking is gone: the plan of then is no other flight's.</summary>
    [Fact]
    public void Risk_6_after_a_stop_the_plan_of_a_booking_that_is_gone_is_not_taken()
    {
        var plan = Plan("vamsys-" + Number);
        List(Route);
        Dispatch(plan);
        Fly(plan, 3);
        _session.Cancel(_session.FlightId!, At(300));
        List(null, read: 302);
        Assert.IsType<LookNext.Start>(Dispatch(plan, 302));
        _session.Start(Plans.Start(Tools.VamsysOffline), At(302));
        Assert.Null(ReadInFlight(plan, 303));
        _session.Cancel(_session.FlightId!, At(304));
        // Another booking on the same route: the plan is not proven by the number of the one before.
        List(Route, "700999", read: 305);
        Dispatch(plan, 305);
        Assert.Equal(FoundCase.PlanAsked, Question(306).Case);
    }

    private void Fly(PlanAnswer.Got? plan, int t)
    {
        Assert.Equal(CommandResult.Ok, Press(null, t));
        Assert.IsType<LookNext.Fly>(Go(plan, t));
        Assert.Equal(CommandResult.Ok, _session.StartFound(Tools.VamsysOffline, At(t)));
    }

    /// <summary>
    /// Every question the look can raise, by what the tracker follows, what the airline shows and what plan there is: each press drawn is
    /// taken, and it starts the flight or raises another question.
    /// </summary>
    [Fact]
    public void Each_press_that_is_drawn_leads_on()
    {
        FlightMatch?[] trackers = [null, FlightMatch.Same, FlightMatch.Differs, FlightMatch.Unknown];
        string[] bookings = ["route", "noNumber", "unread", "flown", "none", "held", "signedOut", "robotCheck", "unreadable", "notInUse"], plans = ["proven", "asked", "other", "none"];
        HashSet<FoundCase> met = [];
        foreach (var match in trackers) foreach (var booking in bookings) foreach (var plan in plans) foreach (var another in new[] { false, true })
        {
            var at = $"{match}, {booking}, {plan}, {another}";
            foreach (var press in Raised().Presses)
            {
                using var its = new FoundTests();
                var (row, _) = its.Raise(match, booking, plan, another);
                var (key, went) = (Key(row), its.Does(press, row, plan, match));
                Assert.True(went, $"{at}: {press} is not taken");
                if (press is FoundPress.LookAgain or FoundPress.OpenBookings or FoundPress.SignIn) continue;
                Assert.True(its._session.FlightId is not null || its.Found(4)?.Rows is not [var next, ..] || Key(next) != key, $"{at}: {press} leads back to {key}");
            }

            (FoundRow? Row, IReadOnlyList<FoundPress> Presses) Raised()
            {
                using var its = new FoundTests();
                var raised = its.Raise(match, booking, plan, another);
                if (raised.Row is { } row) met.Add(row.Case);
                return raised;
            }
        }
        Assert.Equal(Enum.GetValues<FoundCase>().Except([FoundCase.EndNotOver, FoundCase.PlanUnread]).Order(), met.Except([FoundCase.PlanUnread]).Order());

        static string Key(FoundRow row) => $"{row.Case} {row.Main} {string.Join(' ', row.Links)}";
    }

    private static TrackerSeen? Follows(FlightMatch? match) => match is { } its ? new(true, its, true, At(1)) : null;
    private static PlanAnswer.Got? PlanOf(string plan) => plan switch { "proven" => Plan("vamsys-" + Number), "asked" => Plan("vamsys-1"), "other" => Plan("vamsys-1", "differs.json"), _ => null };

    private (FoundRow Row, IReadOnlyList<FoundPress> Presses) Raise(FlightMatch? match, string booking, string plan, bool another)
    {
        if (booking == "flown") Flown(said: true);
        var shows = booking is "route" or "noNumber" or "unread" or "flown" or "held";
        List(booking == "unread" ? new(null, null, null, null) : shows ? Route : null, booking == "noNumber" ? null : Number,
            at: booking switch { "signedOut" => ListsAt.SignedOut, "robotCheck" => ListsAt.RobotCheck, "unreadable" => ListsAt.Unreadable, "notInUse" => ListsAt.NotInUse, _ => ListsAt.Ready });
        _session.LookFirst(Asked(), At(1));
        if (booking == "held") _session.LookHeld(At(90));
        if (Go(PlanOf(plan), 1, Follows(match)) is not null) return (null!, []);
        if (another && _session.AnotherFlight(At(2)) != CommandResult.Ok) return (null!, []);
        return _session.Snapshot(At(2)).Found?.Rows is [var row, ..] ? (row, row.Main is { } main ? [main, .. row.Links] : row.Links) : (null!, []);
    }

    /// <summary>As the page sends it, with what the row shows.</summary>
    private bool Does(FoundPress press, FoundRow row, string plan, FlightMatch? match)
    {
        switch (press)
        {
            case FoundPress.FlyBooking or FoundPress.ItsPlan:
                if (_session.FlyBooking(Tools.VamsysOffline, press == FoundPress.ItsPlan ? row.Plan?.Id : null, (row.From, row.To), At(3)) != CommandResult.Ok) return false;
                return Go(PlanOf(plan), 3, Follows(match)) is not LookNext.Fly || _session.StartFound(Tools.VamsysOffline, At(3)) == CommandResult.Ok;
            case FoundPress.NotItsPlan: return row.Plan is { } shown && _session.NotItsPlan(shown.Id) == CommandResult.Ok;
            case FoundPress.AnotherFlight: return _session.AnotherFlight(At(3)) == CommandResult.Ok;
            case FoundPress.GoOn: return _session.GoesOn(At(3)) is { } asked && _session.StartUnseen(asked, At(3)) == CommandResult.Ok;
            case FoundPress.WithoutAirline: _session.LeaveLook(); return true;
            default: return true;
        }
    }

    [Fact]
    public void A_flown_booking_the_tracker_follows_is_not_offered()
    {
        Flown(said: true);
        List(Route);
        Dispatch(tracker: Follows(FlightMatch.Same));
        Assert.Equal((FoundCase.Tracked, FoundPress.LookAgain), (Question().Case, Question().Main));
        Assert.DoesNotContain(FoundPress.FlyBooking, Question().Links);
    }

    /// <summary>The page draws "Go on" by it, and shows the way to fly that waits.</summary>
    [Fact]
    public void While_the_look_reads_only_a_Dispatch_goes_on_and_says_what_it_starts()
    {
        void SignIn() => _session.AirlineSeen(new(ListsAt.SignedOut, true, true, null, null, null));
        List(Route);
        Dispatch(Plan("vamsys-" + Number));
        SignIn();
        Assert.Equal((true, true, Tools.VamsysOffline), (Found().Starts, Found().GoesOn, Found().Scenario));
        // The Dispatch still goes on after it starts nothing by itself any more.
        Assert.Equal((false, true), (Found(700).Starts, Found(700).GoesOn));
        List(Route);
        Assert.Equal(CommandResult.Ok, Press(null, 3));
        SignIn();
        Assert.Equal((true, false, Tools.VamsysOffline), (Found(4).Starts, Found(4).GoesOn, Found(4).Scenario));
        Assert.Null(_session.GoesOn(At(4)));
        _session.LeaveLook();
        Assert.Null(Found(5)?.Scenario);
    }

    /// <summary>A press starts a flight by itself for ten minutes, however often it is looked again, and not after the pilot went to the bookings.</summary>
    [Theory]
    [InlineData(600, false, true)]
    [InlineData(601, false, false)]
    [InlineData(60, true, false)]
    public void Once_the_booking_is_gone_only_a_press_that_still_counts_starts_the_flight(int gone, bool opened, bool starts)
    {
        List(Route);
        Dispatch(Plan("vamsys-" + Number));
        _session.LookAgain(At(30));
        List(Route, read: 30);
        Go(null, 30);
        if (opened) _session.BookingsOpened();
        Assert.Equal(!opened, Found(31).Starts);
        _session.LookAgain(At(gone));
        List(null, read: gone);
        Assert.Equal(starts, Go(null, gone) is LookNext.Start);
        if (starts) return;
        // The form is free, and says that no booking is open. The next press starts.
        Assert.Equal((0, false, At(gone)), (Found(gone).Rows.Count, Found(gone).Starts, Found(gone).NoBooking));
        Assert.IsType<LookNext.Start>(Dispatch(t: gone + 1));
    }

    /// <summary>A booking whose route is not read, one that was flown, and one that stays: a Dispatch goes on beside each, and books nothing.</summary>
    [Theory]
    [InlineData("unread")]
    [InlineData("flown")]
    [InlineData("stays")]
    public void A_booking_never_holds_the_Dispatch(string booking)
    {
        if (booking == "flown") Flown(said: true);
        List(booking == "unread" ? new(null, null, null, null) : Route);
        Dispatch();
        if (booking != "stays") Assert.Contains(FoundPress.GoOn, Question().Links);
        // Without a Dispatch that waits there is nothing to go on with.
        _session.AnotherFlight(At(3));
        Assert.DoesNotContain(FoundPress.GoOn, Question(4).Links);
        Assert.Null(_session.GoesOn(At(4)));
        Assert.Null(Dispatch(t: 5));
        Assert.Contains(FoundPress.GoOn, Question(6).Links);
        Assert.Equal(CommandResult.Ok, _session.StartUnseen(_session.GoesOn(At(6))!, At(6)));
        AssertNothingBooks(7);
        Reopen();
        AssertNothingBooks(8);
    }

    [Fact]
    public void A_booking_without_a_number_is_not_booked_again()
    {
        List(Route, number: null);
        Dispatch();
        Fly(null, 3);
        Assert.False(_session.BookingWanted(_session.FlightId!));
        AssertNothingBooks(4);
        Reopen();
        Assert.False(_session.BookingWanted(_session.FlightId!));
        AssertNothingBooks(5);
        _session.BookForMe(_session.FlightId!, () => Assert.Fail("There is nothing to look for."), At(6));
        AssertNothingBooks(7);
    }

    [Theory]
    [InlineData("XEXB", false)]
    [InlineData("XEXC", true)]
    public void Only_a_press_on_the_bookings_own_route_is_answered_by_flying_it(string to, bool stays)
    {
        Assert.True(new BookingPressFile(_folder.Path, _log.Add).Add(new("vamsys", "airline.example", "XEXA", to, At(-5))));
        Reopen();
        List(Route);
        Dispatch();
        Fly(null, 3);
        Assert.Equal(stays, new BookingPressFile(_folder.Path, _log.Add).Of("airline.example") is not null);
    }

    /// <summary>Read by the flight, an unproven plan waits for the pilot's yes too.</summary>
    [Fact]
    public void In_the_flight_a_plan_without_proof_is_not_taken()
    {
        List(Route);
        Dispatch();
        Fly(null, 3);
        Assert.Null(ReadInFlight(Plan("vamsys-1"), 5));
        Assert.Equal("900000002", ReadInFlight(Plan("vamsys-" + Number), 6));
    }

    [Fact]
    public void A_press_for_another_booking_than_the_one_held_brings_the_question()
    {
        List(Route);
        Dispatch();
        Assert.Equal(CommandResult.QuestionChanged, Press(null, 3, to: "XEXC"));
        Assert.Null(Go(null, 3));
        Assert.Equal((FoundPress.FlyBooking, "XEXB"), (Question(4).Main, Question(4).To));
    }

    /// <summary>Only the same booking is flown by itself after the second reading.</summary>
    [Theory]
    [InlineData(Number, "XEXB", true)]
    [InlineData("700999", "XEXB", false)]
    [InlineData(Number, "XEXC", false)]
    [InlineData(null, "XEXB", false)]
    public void A_booking_that_changed_brings_the_question_again(string? number, string to, bool flies)
    {
        List(Route);
        // Without a plan, which would tell the two bookings apart as well.
        Dispatch();
        Press(null, 700);
        List(Route with { To = to }, number, read: 700);
        Assert.Equal(flies, Go(null, 700) is LookNext.Fly);
        if (!flies) Assert.NotEmpty(Found(701).Rows);
    }

    [Fact]
    public void Another_flight_leaves_the_booking_and_a_booking_gone_frees_the_form()
    {
        List(Route);
        Dispatch(Plan("vamsys-" + Number));
        Assert.Equal(CommandResult.Ok, _session.AnotherFlight(At(3)));
        Assert.Equal((FoundCase.StaysBooked, FoundPress.OpenBookings), (Question(4).Case, Question(4).Main));
        Assert.Equal([FoundPress.FlyBooking, FoundPress.LookAgain], Question(4).Links);
        Assert.Null(_session.FlightId);
        // The pilot comes back, and it is still there; then it is gone.
        _session.LookAgain(At(60));
        List(Route, read: 60);
        Assert.Null(Go(null, 60));
        Assert.Equal(FoundCase.StaysBooked, Question(61).Case);
        _session.LookAgain(At(90));
        List(null, read: 90);
        Assert.Null(Go(null, 90));
        Assert.Equal((0, At(90)), (Found(91).Rows.Count, Found(91).NoBooking));
    }

    [Fact]
    public void At_the_sites_limit_it_says_when_it_can_look_again_and_goes_by_the_last_reading()
    {
        List(Route);
        _session.LookFirst(Asked(), At(700));
        _session.LookHeld(At(900));
        Go(null, 700);
        Assert.Equal((At(900), At(0)), (Question(701).Again, Question(701).ReadAt));
        List(null);
        _session.LookFirst(Asked(), At(702));
        _session.LookHeld(At(900));
        // An old "none" is no word that there is none now.
        Assert.Null(Go(null, 702));
        Assert.Equal((FoundCase.Unread, At(900)), (Question(703).Case, Question(703).Again));
    }

    [Fact]
    public void A_place_that_does_not_answer_ends_the_look_with_a_question()
    {
        _session.AirlineSeen(new(ListsAt.Reading, true, false, null, null, null));
        _session.LookFirst(Asked(), At(0));
        Assert.Null(_session.NextOfLook(At(59)));
        Assert.Equal((0, At(90)), (Found(59).Rows.Count, Found(59).Until));
        Go(null, 60);
        Assert.Equal((FoundCase.Unread, StepId.Look), (Question(61).Case, _session.Snapshot(At(61)).Steps![0].Step));
        // Read after all: it goes on by itself.
        List(null, read: 62);
        Assert.IsType<LookNext.Start>(Go(null, 62));
    }

    [Fact]
    public void A_flight_the_tracker_follows_is_said_first()
    {
        List(Route);
        Dispatch(Plan("vamsys-" + Number), tracker: new(true, FlightMatch.Same, true, At(1)));
        Assert.Equal((FoundCase.Tracked, FoundPress.FlyBooking, FoundCase.PlanProven), (Question().Case, Question().Main, Found().Rows[1].Case));
        Dispatch(Plan("vamsys-" + Number), 5, tracker: new(true, FlightMatch.Differs, true, At(5)));
        Assert.Equal((FoundPress.LookAgain, null), (Question(6).Main, Question(6).From));
        Assert.Equal(CommandResult.QuestionChanged, Press(null, 6));
        _session.AnotherFlight(At(7));
        Assert.Equal(FoundCase.EndInTracker, Question(8).Case);
    }

    /// <summary>Risk 8: nothing here can cancel or change a booking. What the airline's plugin may press is named one by one.</summary>
    [Fact]
    public void Risk_8_no_press_of_the_airlines_plugin_cancels_or_changes_a_booking()
    {
        var scripts = Directory.GetFiles(Path.Combine(BuildOutputTests.Root(), "src", "WayPoint.Plugins", "Vamsys"), "*.js");
        var pressing = scripts.Where(f => File.ReadAllText(f).Contains(".click()")).Order().ToList();
        // The events have the one button that turns their page.
        Assert.Equal(["booking.js", "events.js", "jumpseat.js", "list.js", "switch.js"], pressing.Select(Path.GetFileName));
        foreach (var file in pressing)
        {
            var text = File.ReadAllText(file);
            Assert.Single(Regex.Matches(text, @"\.click\(\)"));
            Assert.DoesNotMatch(@"\bfetch\(|XMLHttpRequest|\.submit\(|\$wire|Livewire", text);
            if (file.EndsWith("events.js", StringComparison.Ordinal)) continue;
            var never = Regex.Match(text, @"var NEVER = /(.+)/i;").Groups[1].Value;
            Assert.All(["Cancel booking", "Cancel", "Rebook"], w => Assert.Matches(new Regex(never, RegexOptions.IgnoreCase), w));
            Assert.Matches(@"if \((!el \|\| )?NEVER\.test\(nameOf\(el\)\)[^\n]*return false;\s*el\.click\(\);", text);
        }
    }
}
