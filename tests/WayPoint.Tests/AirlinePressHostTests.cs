using System.Net;
using System.Reflection;
using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using static WayPoint.Tests.WindowPressTakenBackTests;

namespace WayPoint.Tests;

/// <summary>
/// K23, risk 1, through the program: what a press on the airline's pages was allowed by is judged again after each piece of the
/// session's work until the page has it. The press is held right after its yes.
/// </summary>
public sealed class AirlinePressHostTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
    private static StoredFlight? Flight(FlightSession s) => (StoredFlight?)typeof(FlightSession).GetField("_flight", Any)!.GetValue(s);
    private static Task<bool> Change(Host host, Action<StoredFlight> change) => host.Command((s, _) => { change(Flight(s)!); return true; });

    private static Core.Outside.OutsideCalls Limits(TimeProvider clock) => new(null, clock, _ => { }, OutsideLimits.Sites);

    private sealed class HeldBooking(IBookingJobTold inner, HeldYes yes) : IBookingJobTold
    {
        public void Step(BookingStep step) => inner.Step(step);
        public Task<DateTimeOffset?> MayPressAsync(BookingValues read) => yes.Hold(inner.MayPressAsync(read));
        public void NotMade(DateTimeOffset recorded, bool noPart) => inner.NotMade(recorded, noPart);
        public void Booked(string number) => inner.Booked(number);
        public void At(string icao) => inner.At(icao);
        public void NoWindow() => inner.NoWindow();
        public void NoPart() => inner.NoPart();
        public bool SwitchedOn => inner.SwitchedOn;
    }

    /// <summary>A flight whose form is filled in, and whose booking was allowed its press.</summary>
    private sealed class Booking : IAsyncDisposable
    {
        public readonly ScriptedPages Pages = new();
        public Host Host = null!;
        public string Id = "";
        public readonly HeldYes Yes = new();
        public ScriptedWindow Window = null!;
        public BookingWindow Of => (BookingWindow)Plans(Host).Booking!;
        public int Presses { get { lock (Window.Commands) return Window.Commands.Count(c => c == "press!"); } }

        public static async Task<Booking> Open()
        {
            var b = await Dispatched();
            b.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
            var running = Running(b.Of);
            var job = Get<BookingJob>(running, "Job");
            Set(running, "Job", job with { Told = new HeldBooking(job.Told, b.Yes) });
            await b.Yes.Reached(b.Pages.Clock, b.Of.LookAsync);
            Assert.Equal(0, b.Presses);
            return b;
        }

        /// <summary>A flight whose window has just opened.</summary>
        public static async Task<Booking> Dispatched()
        {
            var b = new Booking();
            b.Pages.Says = address => b.Form(address);
            b.Host = await Host.Start(new PumpedSource(), pages: b.Pages, booksForMe: true, windows: b.Pages.Clock,
                outside: Limits(b.Pages.Clock));
            await b.Host.SetUp();
            await b.Host.Setup("airline", new { value = "airline.example" });
            await b.Pages.ForgetChecks(b.Host);
            await b.Dispatch();
            b.Window = Assert.Single(b.Pages.Windows);
            return b;
        }

        /// <summary>"I've booked it", whether or not the planner can be asked now.</summary>
        public Task Made() => Host.Post($"/api/flights/{Id}/plan/read", new { reason = "made" });
        public Task<JsonElement> BookForMe() => Host.Ok($"/api/flights/{Id}/plan/open", new { book = true });
        public int Acts { get { return Pages.Windows.Sum(w => { lock (w.Commands) return w.Commands.Count(c => c.EndsWith('!')); }); } }

        /// <summary>What the page answers to an act or a press, whether its list can be read and shows an open booking, and whether it says the airline was switched.</summary>
        public bool Does = true, Lists, SignShown, Switched, Robot;
        public int AllPresses => Pages.Windows.Sum(w => { lock (w.Commands) return w.Commands.Count(c => c == "press!"); });

        /// <summary>The step told last, once the session has it.</summary>
        public async Task<BookingStep?> Said() => await Host.Command((s, _) => s.BookingStepOf(Id));
        public Task<JsonElement> Again() => Host.Ok($"/api/flights/{Id}/booking/retry");
        public Task<JsonElement> LookAt() => Host.Ok($"/api/flights/{Id}/plan/open");
        public async Task<(string Line, bool MayBeBooked)> Ask()
        {
            var ask = (await Host.State()).GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan");
            return (ask.GetProperty("line").GetString()!, ask.TryGetProperty("mayBeBooked", out var may) && may.GetBoolean());
        }

        public async Task Dispatch(string from = "XEXA", string to = "XEXB") => Id = (await Host.Dispatched(new
        {
            scenario = "vamsysOffline", from, to, registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        })).GetProperty("flight").GetProperty("id").GetString()!;

        /// <summary>"No booking there", with the press as the ask has it.</summary>
        public async Task<(HttpStatusCode Status, string? Code)> None()
        {
            var ask = (await Host.State()).GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan");
            var (status, body) = await Host.Post($"/api/flights/{Id}/booking/none", new { press = ask.TryGetProperty("openPress", out var open) ? open.GetProperty("at").GetString() : null });
            return (status, status == HttpStatusCode.OK ? null : body.Code());
        }

        public Task<JsonElement> Cancel() => Host.Ok($"/api/flights/{Id}/cancel");

        private object Form(Uri at)
        {
            var form = at.AbsolutePath.Contains("/dispatch/");
            var codes = form || at.AbsolutePath.Contains("/booking/");
            var list = Lists && at.AbsolutePath.EndsWith("/routes", StringComparison.Ordinal);
            return new
            {
                ready = true, origin = 1, path = at.AbsolutePath, signIn = false, additionalBooking = SignShown, changed = Switched, listRead = list, departures = list ? new[] { "XEXA" } : [], matches = list ? 1 : 0, more = false,
                from = codes ? "XEXA" : null, to = codes ? "XEXB" : null, aircraft = form ? "X-EXMP" : null, aircraftOptions = 0, callsign = (string?)null, time = form ? "11:00" : null,
                timeKind = form ? "time" : null, zones = form ? new[] { "UTC" } : [], network = form ? "Offline" : null, networkOffered = form, readyToDispatch = form, buttons = form ? 1 : 0,
                messages = Array.Empty<string>(), robot = Robot, pageSizeOffered = false, pageMark = "", done = Does, rows = Array.Empty<object>(),
            };
        }

        public Task<BookingRecord?> Record() => Host.Command((s, _) => Flight(s)!.State.Booking);
        public Core.Outside.OutsideHold? BookingHold => Plans(Host).Outside!.Until(OutsideSite.VamsysBooking);
        public Task<BookingAt?> At() => Host.Command((s, _) => s.BookingStepOf(Id)?.At);

        public async Task Looks(int count)
        {
            for (var i = 0; i < count; i++)
            {
                Pages.Clock.Advance(ManualClock.Look);
                await Of.LookAsync();
            }
        }

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }

    /// <summary>Points 2 and 3: it is in the file before it goes out, goes out once, and what has nothing to do with it does not stop it.</summary>
    [Fact]
    public async Task A_booking_still_wanted_is_written_down_and_pressed_once()
    {
        await using var b = await Booking.Open();
        Assert.NotNull((await b.Record())!.PressedAt);
        await b.Host.Setup("vatsim/window", new { on = false });
        await b.Host.Worker.ClearMessagesAsync(b.Id);
        await b.Yes.GoOn();
        await b.Looks(20);
        Assert.Equal((1, BookingAt.Pressed), (b.Presses, await b.At()));
        Assert.NotNull((await b.Record())!.PressedAt);
        // Pressed, it is not taken back by what changes after it.
        await Change(b.Host, f => f.State.Pick = f.State.Pick! with { Registration = "X-EXMQ" });
        Assert.NotNull((await b.Record())!.PressedAt);
    }

    /// <summary>Point 3: a fact it was judged by goes after the yes. Nothing is pressed, and since that is certain the flight has its press again, after a look for a booking.</summary>
    [Theory]
    [InlineData("moved", BookingAt.Moved)]
    [InlineData("registration", BookingAt.NotPressed)]
    [InlineData("time", BookingAt.NotPressed)]
    [InlineData("to", BookingAt.NotPressed)]
    [InlineData("callsign", BookingAt.NotPressed)]
    public async Task A_booking_is_taken_back_when_a_fact_goes(string goes, BookingAt said)
    {
        await using var b = await Booking.Open();
        await Change(b.Host, f =>
        {
            var pick = f.State.Pick!;
            switch (goes)
            {
                case "moved": f.Active = true; break;
                case "registration": f.State.Pick = pick with { Registration = "X-EXMQ" }; break;
                case "time": f.State.Pick = pick with { DepartureTime = pick.DepartureTime.AddMinutes(5) }; break;
                case "callsign": f.State.Pick = pick with { Callsign = "XMP999" }; break;
                default: f.Start = f.Start! with { To = "XEXC" }; break;
            }
        });
        await b.Yes.GoOn();
        await b.Looks(20);
        Assert.Equal((0, said), (b.Presses, await b.At()));
        var record = (await b.Record())!;
        Assert.Equal((null, true), (record.PressedAt, record.RetryAt is not null));
        Assert.Null(b.BookingHold);
    }

    /// <summary>An earlier press may have booked. Taking back a later one says nothing of the first.</summary>
    [Fact]
    public async Task A_second_press_taken_back_leaves_the_first_one_standing()
    {
        await using var b = await Booking.Open();
        await Change(b.Host, f =>
        {
            f.State.Booking = f.State.Booking! with { Again = true };
            f.Active = true;
        });
        await b.Yes.GoOn();
        await b.Looks(10);
        Assert.Equal(0, b.Presses);
        Assert.NotNull((await b.Record())!.PressedAt);
    }

    /// <summary>Point 3, for the ask and the pilot's switch, with the page at the form: the window goes with the press still in hand, so it is certain that nothing was booked, and that is what is written down.</summary>
    [Theory]
    [InlineData("notNow")]
    [InlineData("switch")]
    [InlineData("airline")]
    public async Task A_booking_nobody_wants_any_more_is_not_pressed(string how)
    {
        await using var b = await Booking.Open();
        if (how == "notNow") await b.Host.Worker.SkipAskAsync(b.Id, WayPoint.Core.Plans.AskId.MakePlan);
        else if (how == "switch") await b.Host.Setup("airline/window", new { on = false });
        else await b.Host.Setup("airline", new { value = "other.example" });
        Assert.True(b.Window.Closed);
        await b.Yes.GoOn();
        await b.Looks(10);
        Assert.Equal(0, b.Presses);
        var record = (await b.Record())!;
        Assert.Equal((null, true), (record.PressedAt, record.RetryAt is not null));
        // Nothing went out, so no turn was used.
        Assert.Null(b.BookingHold);
    }

    /// <summary>Once the page has the press nothing takes it back: the record and the turn stay.</summary>
    [Fact]
    public async Task A_booking_ended_after_its_press_stays_pressed()
    {
        await using var b = await Booking.Open();
        await b.Yes.GoOn();
        Assert.Equal(1, b.Presses);
        await b.Host.Setup("airline/window", new { on = false });
        await b.Host.Command((_, _) => true);
        Assert.NotNull((await b.Record())!.PressedAt);
        Assert.NotNull(b.BookingHold);
    }

    /// <summary>The airline is switched off after the press: the window stays, the booking is read to its number, and nothing is pressed again.</summary>
    [Fact]
    public async Task A_booking_already_pressed_is_read_to_its_number_after_the_airline_is_switched_off()
    {
        await using var b = await Booking.Open();
        await b.Yes.GoOn();
        await b.Looks(2);
        Assert.Equal((1, BookingAt.Pressed), (b.Presses, await b.At()));
        await Plugins.PluginSwitchHostTests.Use(b.Host, "vamsys", false);
        await b.Host.Command((_, _) => true);
        Assert.False(b.Window.Closed);
        Assert.Null((await b.Record())!.Number);
        b.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/booking/778899"));
        await b.Looks(4);
        for (var i = 0; i < 200 && (await b.Record())?.Number is null; i++) await Task.Delay(20);
        Assert.Equal("778899", (await b.Record())!.Number);
        Assert.Equal((1, 1), (b.Presses, b.Pages.Windows.Count));
    }

    /// <summary>Its turn is given back once: told a second time, the step takes no other press's turn, neither a booking's nor a jumpseat's.</summary>
    [Theory]
    [InlineData(BookingAt.NotPressed, true)]
    [InlineData(BookingAt.NoticesFirst, false)]
    public async Task The_same_step_told_twice_gives_back_no_other_press_s_turn(BookingAt at, bool noPart)
    {
        await using var b = await Booking.Open();
        var calls = Plans(b.Host).Outside!;
        var told = Get<BookingJob>(Running(b.Of), "Job").Told;
        BookingStep step = new(at) { NoPart = noPart, NotMade = (await b.Record())!.PressedAt };
        Assert.NotNull(b.BookingHold);
        // The step is told of a press that is over.
        Assert.True(b.Of.TakeBack());
        told.Step(step);
        await b.Host.Command((_, _) => true);
        Assert.Null(b.BookingHold);
        Assert.False(calls.Take(OutsideSite.VamsysJumpseat).No);
        Assert.False(calls.Take(OutsideSite.VamsysBooking).No);
        told.Step(step);
        await b.Host.Command((_, _) => true);
        Assert.NotNull(calls.Until(OutsideSite.VamsysJumpseat));
        Assert.NotNull(b.BookingHold);
        // And once more by the window itself.
        await b.Yes.GoOn();
        await b.Host.Command((_, _) => true);
        Assert.Equal(0, b.Presses);
        Assert.NotNull(b.BookingHold);
    }

    /// <summary>Risk 3, X37 and X32: the number of the booking stays between the window and the flight's own file.</summary>
    [Fact]
    public async Task The_booking_s_number_reaches_no_other_page_answer_or_log_line()
    {
        await using var b = await Booking.Open();
        await b.Yes.GoOn();
        await b.Looks(4);
        b.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/booking/778899"));
        await b.Looks(4);
        for (var i = 0; i < 200 && (await b.Record())?.Number is null; i++) await Task.Delay(20);
        Assert.Equal("778899", (await b.Record())!.Number);
        await b.Host.Http.PostAsync($"/api/flights/{b.Id}/plan/read", null);
        var state = (await b.Host.State()).ToString();
        foreach (var said in b.Host.Log.Append(state).Concat(b.Host.Opener.Opened.Select(u => u.AbsoluteUri)).Concat(b.Pages.Windows.Select(w => w.Request.Start.AbsoluteUri)))
            Assert.DoesNotContain("778899", said);
    }

    // ---- The open press (A1) ----

    private static BookingStep Looked => new(BookingAt.CantTell) { Looked = true };

    /// <summary>A1-R1: the airline shows the first booking late, or never. However often "Try again" is pressed, wayPoint has pressed once.</summary>
    [Fact]
    public async Task Try_again_after_a_press_without_an_answer_only_looks()
    {
        await using var b = await Booking.Open();
        b.Lists = true;
        await b.Yes.GoOn();
        await b.Looks(130);
        Assert.Equal((new BookingStep(BookingAt.CantTell), 1), (await b.Said(), b.AllPresses));
        var pressed = (await b.Record())!;
        for (var i = 0; i < 3; i++)
        {
            await b.Again();
            await b.Looks(20);
            Assert.Equal((Looked, 1), (await b.Said(), b.AllPresses));
            // Also where the pilot opens the form in that window.
            b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
            await b.Looks(40);
            Assert.Equal((pressed, 1), (await b.Record(), b.AllPresses));
        }
        Assert.Equal(4, b.Pages.Windows.Count);
        Assert.All(b.Pages.Windows.Skip(1), w => Assert.Equal(["look"], w.Commands.Distinct()));
        // The booking that shows late is found, and that alone ends it.
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/booking/778899"));
        await b.Looks(4);
        for (var i = 0; i < 200 && (await b.Record())?.Number is null; i++) await Task.Delay(20);
        Assert.Equal(("778899", 1), ((await b.Record())!.Number, b.AllPresses));
    }

    /// <summary>A1-R2: a look that finds the site at another airline, a closed window and the limit say nothing of the press.</summary>
    [Fact]
    public async Task No_look_gives_the_press_back()
    {
        await using var b = await Booking.Open();
        b.Lists = true;
        await b.Yes.GoOn();
        await b.Looks(130);
        var pressed = (await b.Record())!;
        async Task Stands(BookingStep step)
        {
            Assert.Equal((step, pressed, true, 1), (await b.Said(), await b.Record(), (await b.Ask()).MayBeBooked, b.AllPresses));
        }
        b.Switched = true;
        await b.Again();
        await b.Looks(4);
        await Stands(new(BookingAt.OtherAirline));
        b.Switched = false;
        await b.Again();
        b.Pages.Window.Request.Hidden!();
        await Stands(new(BookingAt.CantTell));
        b.Pages.Limit = new(Core.Outside.OutsideWhy.Gap, Support.At(600), TimeSpan.FromMinutes(10), "Later.");
        await b.Again();
        await Stands(new(BookingAt.CantTell));
        b.Pages.Limit = null;
        await b.Again();
        await b.Looks(20);
        await Stands(Looked);
    }

    /// <summary>A1-R8: the page says that it did not click. The record goes back at that moment, and after a look there is exactly one press.</summary>
    [Fact]
    public async Task A_press_the_page_did_not_make_is_made_once_after_a_look()
    {
        await using var b = await Booking.Open();
        (b.Lists, b.Does) = (true, false);
        await b.Yes.GoOn();
        Assert.Equal((BookingAt.NotPressed, null, 1), (await b.At(), (await b.Record())!.PressedAt, b.AllPresses));
        Assert.False((await b.Ask()).MayBeBooked);
        b.Does = true;
        await b.Again();
        await b.Looks(3);
        Assert.Equal(["look"], b.Pages.Window.Commands.Distinct());
        await b.Looks(12);
        Assert.Contains("dispatch!", b.Pages.Window.Commands);
        // The floor between two bookings holds for the second one too, and is no part of this.
        b.Pages.Clock.Advance(TimeSpan.FromHours(1));
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
        await b.Looks(30);
        Assert.Equal((BookingAt.Pressed, 1), (await b.At(), b.Pages.Window.Commands.Count(c => c == "press!")));
        await b.Looks(130);
        await b.Again();
        await b.Looks(40);
        Assert.Equal((Looked, 2), (await b.Said(), b.AllPresses));
    }

    /// <summary>"Book again" at a booking that is gone: a look first, then one press. Booked there after all, nothing is pressed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Risk_1_book_again_looks_once_more_and_books_once(bool there)
    {
        await using var b = await Booking.Dispatched();
        b.Host.Opener.BookingMade("778899", await b.Host.Command((_, now) => now.AddSeconds(1)));
        await b.Host.Command((s, now) => s.Booked(b.Id, "778899", now));
        await b.Made();
        await b.Host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        await Change(b.Host, f => f.State.Standing = new([StandingLook.TrackerStart], BookingStands.Gone, ListsAt.Ready));
        b.Lists = true;
        var presses = await Task.WhenAll(b.Host.Post($"/api/flights/{b.Id}/booking/again"), b.Host.Post($"/api/flights/{b.Id}/booking/again"));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], presses.Select(p => p.Item1).Order());
        await b.Looks(3);
        Assert.Equal((2, "look"), (b.Pages.Windows.Count, Assert.Single(b.Pages.Window.Commands.Distinct())));
        if (there)
        {
            b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/booking/778899"));
            await b.Looks(20);
            for (var i = 0; i < 200 && (await b.Record())?.Number is null; i++) await Task.Delay(20);
        }
        else
        {
            await b.Looks(12);
            b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
            await b.Looks(30);
            Assert.Equal((BookingAt.Pressed, 1), (await b.At(), b.AllPresses));
            // The old plan answers no press: whatever became of it, the next flight only looks.
            await b.Host.Ok($"/api/flights/{b.Id}/booking/without");
            Assert.Equal((true, "seen"), ((await b.Record())!.PressedAt is not null, (await b.Host.State()).GetProperty("flight").Ask("makePlan")));
            await b.Cancel();
            await b.Dispatch();
            Assert.NotNull(await b.Host.Command((s, _) => s.OpenPress));
            return;
        }
        await b.Host.Command((_, _) => true);
        var flight = b.Host.Latest.Flight!;
        Assert.Equal((BookingStands.Stands, false, 0), (flight.BookingStanding!.At, flight.BookingStanding.Asks, b.AllPresses));
        Assert.Equal(("778899", "seen"), ((await b.Record())!.Number, (await b.Host.State()).GetProperty("flight").Ask("makePlan")));
    }

    /// <summary>
    /// The window goes right after the yes, and "Try again" has opened a look by the time the old job says that it pressed nothing. The
    /// flight has its press again, and the step of the look stays.
    /// </summary>
    [Fact]
    public async Task A_job_that_is_over_gives_its_press_back_and_says_no_step()
    {
        await using var b = await Booking.Open();
        b.Window.Request.Hidden!();
        Assert.Equal((new BookingStep(BookingAt.CantTell), true), (await b.Said(), (await b.Ask()).MayBeBooked));
        await b.Again();
        Assert.Equal(BookingAt.Opening, await b.At());
        await b.Yes.GoOn();
        for (var i = 0; i < 500 && (await b.Record())!.PressedAt is not null; i++) await Task.Delay(10);
        Assert.Equal((null, BookingAt.Opening, 0), ((await b.Record())!.PressedAt, await b.At(), b.AllPresses));
    }

    /// <summary>A1.9: only the job that pressed can say what became of it, so nothing takes its window until it has ended. A look has a window of its own.</summary>
    [Fact]
    public async Task A_look_waits_for_the_job_that_pressed_and_never_takes_over_its_window()
    {
        await using var b = await Booking.Open();
        b.Lists = true;
        // Allowed, and not handed to the page yet.
        await ReadAgainTests.Refused(b.Host, "booking-busy");
        await b.LookAt();
        Assert.Equal((1, false), (b.Pages.Windows.Count, b.Window.Closed));
        await b.Yes.GoOn();
        await b.Looks(4);
        Assert.Equal((1, BookingAt.Pressed), (b.AllPresses, await b.At()));
        var (status, body) = await b.Host.Post($"/api/flights/{b.Id}/booking/retry");
        Assert.Equal((HttpStatusCode.Conflict, "booking-busy"), (status, body.Code()));
        var fronts = b.Window.Fronts;
        await b.LookAt();
        Assert.Equal((1, false, fronts + 1, BookingAt.Pressed), (b.Pages.Windows.Count, b.Window.Closed, b.Window.Fronts, await b.At()));
        await b.Looks(130);
        Assert.Equal(new BookingStep(BookingAt.CantTell), await b.Said());
        await b.LookAt();
        Assert.Equal((2, true, 1), (b.Pages.Windows.Count, b.Window.Closed, b.Pages.Window.Fronts));
        await b.Looks(20);
        Assert.Equal((Looked, 0, 1), (await b.Said(), b.Pages.Window.Hides, b.AllPresses));
    }

    /// <summary>
    /// A2a-R1: no sign of the booking on any page, and the flight is cancelled. The next Dispatch, on the same route or another, only
    /// looks. The late booking is found, which ends it, and the flight after that is booked.
    /// </summary>
    [Theory]
    [InlineData("XEXA", "XEXB")]
    [InlineData("XEXC", "XEXD")]
    public async Task A_cancelled_flight_s_press_is_looked_for_by_the_next_and_never_repeated(string from, string to)
    {
        await using var b = await Booking.Open();
        b.Lists = true;
        await b.Yes.GoOn();
        await b.Looks(130);
        await b.Cancel();
        await b.Dispatch(from, to);
        for (var i = 0; i < 3; i++)
        {
            await b.Looks(20);
            b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
            await b.Looks(40);
            Assert.Equal((Looked, 1, true), (await b.Said(), b.AllPresses, (await b.Ask()).MayBeBooked));
            await b.Again();
        }
        Assert.All(b.Pages.Windows.Skip(1), w => Assert.DoesNotContain(w.Commands, c => c.EndsWith('!')));
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/booking/778899"));
        await b.Looks(4);
        Assert.Null(await b.Host.Command((s, _) => s.OpenPress));
        Assert.Equal((from == "XEXA" ? "778899" : null, 1), ((await b.Record())?.Number, b.AllPresses));
        await b.Cancel();
        await b.Dispatch();
        Assert.False(Get<BookingJob>(Running(b.Of), "Job").LookOnly);
        // Neither the note nor what is said of it: the log has no site, route or time of a press.
        Assert.DoesNotContain(b.Host.Log, l => l.Contains("airline.example") || l.Contains("XEXA") || l.Contains("778899"));
    }

    /// <summary>A2a-R4: the flight is cancelled between the yes and the page. Nothing went out, so nothing is kept, and the next flight has its press.</summary>
    [Fact]
    public async Task A_flight_cancelled_before_the_page_had_the_press_leaves_nothing_behind()
    {
        await using var b = await Booking.Open();
        await b.Cancel();
        await b.Yes.GoOn();
        for (var i = 0; i < 500 && await b.Host.Command((s, _) => s.CanStart) is false; i++) await Task.Delay(10);
        await b.Host.Command((_, _) => true);
        Assert.Equal(0, b.AllPresses);
        await b.Dispatch();
        Assert.False(Get<BookingJob>(Running(b.Of), "Job").LookOnly);
        b.Pages.Clock.Advance(TimeSpan.FromHours(1));
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
        await b.Looks(30);
        Assert.Equal((BookingAt.Pressed, 1), (await b.At(), b.AllPresses));
    }

    /// <summary>A1.5: with "Book for me" off the look is made all the same; with the airline off the look ends and its site opens in the browser.</summary>
    [Fact]
    public async Task The_switches_leave_a_look_and_only_the_airline_ends_it()
    {
        await using var b = await Booking.Open();
        b.Lists = true;
        await b.Yes.GoOn();
        await b.Looks(2);
        await b.Host.Setup("airline/window", new { on = false });
        Assert.True(b.Window.Closed);
        await b.LookAt();
        await b.Host.Command((_, _) => true);
        var look = b.Pages.Window;
        Assert.Equal((2, false), (b.Pages.Windows.Count, look.Closed));
        await b.Looks(20);
        Assert.Equal((Looked, 1), (await b.Said(), b.AllPresses));
        Assert.EndsWith("so wayPoint books nothing. Look again in a few minutes. Press No booking there only if none comes.", (await b.Ask()).Line);
        await Plugins.PluginSwitchHostTests.Use(b.Host, "vamsys", false);
        await b.Host.Command((_, _) => true);
        Assert.True(look.Closed);
        await b.LookAt();
        Assert.Equal((2, 1), (b.Pages.Windows.Count, b.Host.Opener.Opened.Count));
        Assert.EndsWith("Look in vAMSYS in your browser. Press No booking there only if it shows none.", (await b.Ask()).Line);
        Assert.NotNull((await b.Record())!.PressedAt);
    }

    /// <summary>Without wayPoint's own browser the site opens in the pilot's, and the words name what is there.</summary>
    [Fact]
    public async Task Without_a_runtime_an_open_press_is_looked_for_in_the_browser()
    {
        await using var b = await Booking.Open();
        await b.Yes.GoOn();
        await b.Looks(130);
        b.Pages.Unavailable = true;
        await b.Again();
        await b.Host.Command((_, _) => true);
        Assert.Equal((1, 1), (b.Host.Opener.Opened.Count, b.AllPresses));
        var (line, may) = await b.Ask();
        Assert.EndsWith("so your flight may already be booked. Look in vAMSYS in your browser. Press No booking there only if it shows none.", line);
        Assert.True(may);
    }

    // ---- "No booking there" (A2b) ----

    /// <summary>A2b-R1: while the job that pressed waits for the answer, or for the robot check after it, the word is refused and nothing goes.</summary>
    [Fact]
    public async Task The_word_is_refused_while_the_press_is_in_flight()
    {
        await using var b = await Booking.Open();
        b.Lists = true;
        await b.Yes.GoOn();
        await b.Looks(4);
        var pressed = await b.Record();
        Assert.Equal((BookingAt.Pressed, (HttpStatusCode.Conflict, "booking-busy")), (await b.At(), await b.None()));
        b.Robot = true;
        await b.Looks(20);
        Assert.Equal((BookingAt.RobotCheck, (HttpStatusCode.Conflict, "booking-busy")), (await b.At(), await b.None()));
        Assert.Equal((pressed, false, 1), (await b.Record(), b.Window.Closed, b.AllPresses));
    }

    /// <summary>
    /// A2b-R3 and R4: the look that waits is stopped, and what it still says is not heard. The next job looks first. While the airline shows a
    /// booking it presses nothing; once none shows it presses once.
    /// </summary>
    [Fact]
    public async Task After_the_word_the_old_job_is_over_and_the_next_one_looks_before_its_one_press()
    {
        await using var b = await Booking.Open();
        b.Lists = true;
        await b.Yes.GoOn();
        await b.Looks(130);
        b.Robot = true;
        await b.Again();
        await b.Looks(20);
        Assert.Equal(BookingAt.RobotCheck, await b.At());
        var look = b.Pages.Window;
        var told = Get<BookingJob>(Running(b.Of), "Job").Told;
        Assert.Equal((HttpStatusCode.OK, null), await b.None());
        Assert.True(look.Closed);
        told.Step(new(BookingAt.AlreadyBooked));
        told.Step(new(BookingAt.SignedOut));
        told.NoWindow();
        Assert.Null(await told.MayPressAsync(BookingValues.None));
        Assert.Equal((null, null), (await b.Said(), (await b.Record())!.PressedAt));
        Assert.Empty(b.Host.Opener.Opened);
        Assert.Equal((HttpStatusCode.Conflict, "question-changed"), await b.None());
        (b.Robot, b.SignShown) = (false, true);
        b.Pages.Clock.Advance(TimeSpan.FromHours(1));
        await b.LookAt();
        await b.Looks(20);
        Assert.Equal((BookingAt.AlreadyBooked, 1), (await b.At(), b.AllPresses));
        b.SignShown = false;
        await b.Again();
        await b.Looks(12);
        Assert.Contains("dispatch!", b.Pages.Window.Commands);
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
        await b.Looks(30);
        Assert.Equal((BookingAt.Pressed, 2), (await b.At(), b.AllPresses));
        await b.Looks(130);
        await b.Again();
        await b.Looks(40);
        Assert.Equal((Looked, 2), (await b.Said(), b.AllPresses));
    }

    /// <summary>A2b-R4: at the sign of a booking there is no such word. Closing the page after a look keeps it.</summary>
    [Fact]
    public async Task The_word_is_not_there_at_the_sign_of_a_booking_and_stays_when_the_page_is_closed()
    {
        await using var b = await Booking.Open();
        (b.Lists, b.SignShown) = (true, true);
        await b.Yes.GoOn();
        await b.Looks(130);
        await b.Again();
        await b.Looks(20);
        Assert.Equal((BookingAt.AlreadyBooked, (HttpStatusCode.Conflict, "question-changed")), (await b.At(), await b.None()));
        Assert.NotNull((await b.Record())!.PressedAt);
        b.SignShown = false;
        await b.LookAt();
        await b.Again();
        await b.LookAt();
        await b.Looks(20);
        b.Pages.Window.Request.Hidden!();
        Assert.Equal((Looked, (HttpStatusCode.OK, (string?)null)), (await b.Said(), await b.None()));
        var (status, body) = await b.Host.Post($"/api/flights/{b.Id}/booking/none");
        Assert.Equal((HttpStatusCode.BadRequest, "bad-request"), (status, body.Code()));
    }

    // ---- "I've booked it" (B2) ----

    /// <summary>
    /// B2-R2: after "I've booked it" no press but "Book it for me" books. Opening the airline only looks, with the sign of a booking, without it
    /// and with one that comes late; only once that look shows none does "Book it for me" book, and it looks first.
    /// </summary>
    [Theory]
    [InlineData("shown")]
    [InlineData("none")]
    [InlineData("late")]
    public async Task B2_R2_After_Ive_booked_it_only_Book_it_for_me_books_and_it_looks_first(string sign)
    {
        await using var b = await Booking.Dispatched();
        // The job that would have booked is still at it: it goes with the word.
        await b.Looks(2);
        var told = Get<BookingJob>(Running(b.Of), "Job").Told;
        await b.Made();
        Assert.True(b.Window.Closed);
        Assert.Null(await told.MayPressAsync(BookingValues.None));
        Assert.True((await b.Record())!.PilotBooked);
        (b.Lists, b.SignShown) = (true, sign == "shown");
        b.Pages.Clock.Advance(TimeSpan.FromHours(1));
        // Before the look has ended "Book it for me" is not there, and one from an old page only looks too.
        await b.BookForMe();
        await b.LookAt();
        Assert.Equal(2, b.Pages.Windows.Count);
        Assert.Equal(("Looking in vAMSYS.", true), await b.Ask());
        await b.Looks(20);
        if (sign == "late")
        {
            Assert.Equal(Looked, await b.Said());
            b.SignShown = true;
            // Also when it comes between the look and the press.
            await b.BookForMe();
            await b.Looks(20);
        }
        if (sign != "none")
        {
            Assert.Equal(BookingAt.AlreadyBooked, await b.At());
            await b.LookAt();
            await b.Again();
            await b.Looks(20);
            Assert.Equal((BookingAt.AlreadyBooked, 0, 0), (await b.At(), b.AllPresses, b.Acts));
            await b.Made();
            b.SignShown = false;
            await b.Again();
            await b.Looks(20);
        }
        Assert.Equal((Looked, 0, 0), (await b.Said(), b.AllPresses, b.Acts));
        Assert.Equal("vAMSYS shows no booking. Once you press, wayPoint looks again and books once, if none is there.", (await b.Ask()).Line);
        // Not on the airline's form either.
        await b.LookAt();
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
        await b.Looks(30);
        Assert.Equal((0, 0), (b.AllPresses, b.Acts));
        await b.Again();
        await b.Looks(20);
        Assert.Equal(Looked, await b.Said());

        await b.BookForMe();
        Assert.False((await b.Record())!.PilotBooked);
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
        await b.Looks(20);
        Assert.Equal((0, 0), (b.AllPresses, b.Acts));
        b.Pages.Window.Load(b.Pages.Window.Request.Start);
        await b.Looks(12);
        Assert.Contains("dispatch!", b.Pages.Window.Commands);
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
        await b.Looks(30);
        Assert.Equal((BookingAt.Pressed, 1), (await b.At(), b.AllPresses));
    }

    /// <summary>B2-R2: a press of wayPoint's without an answer, then "I've booked it", then "No booking there": opening the airline and "Try again" still only look.</summary>
    [Fact]
    public async Task B2_R2_After_No_booking_there_Ive_booked_it_still_holds_the_press_back()
    {
        await using var b = await Booking.Open();
        b.Lists = true;
        await b.Yes.GoOn();
        await b.Looks(130);
        await b.Made();
        await b.Again();
        await b.Looks(40);
        Assert.Equal((Looked, (HttpStatusCode.OK, (string?)null)), (await b.Said(), await b.None()));
        b.Pages.Clock.Advance(TimeSpan.FromHours(1));
        await b.LookAt();
        await b.Looks(20);
        await b.Again();
        await b.Looks(20);
        Assert.Equal((Looked, 1), (await b.Said(), b.AllPresses));
        Assert.DoesNotContain("dispatch!", b.Pages.Window.Commands);
        await b.BookForMe();
        await b.Looks(12);
        Assert.Contains("dispatch!", b.Pages.Window.Commands);
        b.Pages.Window.Load(new(b.Window.Request.Start, "/phoenix/flight-center/dispatch/12/34"));
        await b.Looks(30);
        Assert.Equal((BookingAt.Pressed, 2), (await b.At(), b.AllPresses));
    }

    /// <summary>B2-R2: the word comes after the press was allowed and before the page has it. It is not made, and the next job only looks.</summary>
    [Fact]
    public async Task B2_R2_A_press_allowed_just_before_Ive_booked_it_is_not_made()
    {
        await using var b = await Booking.Open();
        await b.Made();
        await b.Yes.GoOn();
        await b.Looks(20);
        Assert.Equal((0, null, true), (b.AllPresses, (await b.Record())!.PressedAt, (await b.Record())!.PilotBooked));
        Assert.Equal("You said it is booked. wayPoint books nothing.", (await b.Ask()).Line);
        b.Lists = true;
        await b.LookAt();
        await b.Looks(20);
        Assert.Equal((Looked, 0), (await b.Said(), b.AllPresses));
    }

    /// <summary>Without "I've booked it" the same press books, as before.</summary>
    [Fact]
    public async Task Without_Ive_booked_it_opening_the_airline_books()
    {
        await using var b = await Booking.Dispatched();
        b.Window.Ended(WayPoint.Core.Pages.PageEnd.Crashed);
        await b.Host.Command((_, _) => true);
        b.Lists = true;
        await b.LookAt();
        await b.Looks(12);
        Assert.Contains("dispatch!", b.Pages.Window.Commands);
    }

    // ---- The jumpseat ----

    private static async Task<(JumpseatRoutesTests.Airline Airline, HeldYes Yes)> Jumpseat()
    {
        var limits = new ManualClock();
        var a = await JumpseatRoutesTests.Airline.Open(outside: Limits(limits));
        await a.Begin();
        var window = Plans(a.Host).Jumpseat!;
        var yes = new HeldYes();
        var running = Running(window);
        Set(running, "Told", new HeldJumpseat(Get<IJumpseatTold>(running, "Told"), yes));
        await yes.Reached(a.Pages.Clock, window.LookAsync);
        Assert.NotEqual("", a.File);
        return (a, yes);
    }

    private static void Fly(FlightSession s) => typeof(FlightSession).GetField("_flight", Any)!.SetValue(s,
        new StoredFlight { Id = "invented", Source = "real", Status = FlightStatus.Open, StartedAt = Support.At(0), Active = true });

    /// <summary>K23.2: a flight is under way since the yes. Nothing was pressed, so the record goes too, and nothing is said.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_jumpseat_is_taken_back_once_a_flight_is_under_way(bool flies)
    {
        var (a, yes) = await Jumpseat();
        await using var _ = a;
        await a.Host.Command((s, _) => { if (flies) Fly(s); return true; });
        await yes.GoOn();
        Assert.Equal(flies ? 0 : 1, a.Submits);
        // Two real presses stay 2 minutes apart; one that never went out is no press.
        Assert.Equal(!flies, Plans(a.Host).Outside!.Until(OutsideSite.VamsysJumpseat) is not null);
        if (!flies) return;
        Assert.Equal("", a.File);
        Assert.True(a.Windows.Single().Closed);
        Assert.False((await a.Host.State()).TryGetProperty("jumpseat", out var _));
    }

    // ---- The switch ----

    /// <summary>The pilot pressed another of their airlines, and its window has not looked yet.</summary>
    private static async Task<JumpseatRoutesTests.Airline> Switching()
    {
        var a = await JumpseatRoutesTests.Airline.Open(read: false);
        a.Pilot = "EXA0000";
        a.Airlines = new { cards = new[] { new { id = "901", name = "Example Air", prefix = "EXA", pilot = "EXA0000" }, new { id = "902", name = "Sample Air", prefix = "EXB", pilot = "EXB0001" } } };
        await a.Host.SetUp();
        await a.Host.Setup("airline", new { value = "airline.example" });
        await a.Read();
        a.Pages.Forget();
        Assert.Equal(HttpStatusCode.Accepted, (await a.Host.Post("/api/airline/switch", new { id = "902", name = "Sample Air" })).Item1);
        return a;
    }

    /// <summary>Cut short by wayPoint's own work: only one whose press was asked for says that the press could not be made.</summary>
    [Theory]
    [InlineData(false, AirlineSwitchAt.NoAnswer)]
    [InlineData(true, AirlineSwitchAt.NotPressed)]
    public async Task A_switch_cut_short_claims_a_press_only_once_it_was_asked_for(bool asked, AirlineSwitchAt said)
    {
        await using var a = await Switching();
        var lists = a.Host.Lists;
        var yes = new HeldYes();
        if (asked)
        {
            var running = Running(lists);
            var may = Get<Func<Task<bool>>>(running, "MayPress");
            Set(running, "MayPress", new Func<Task<bool>>(() => yes.Hold(may())));
            await yes.Reached(a.Pages.Clock, lists.LookAsync);
        }
        lists.Stop();
        Assert.Equal(said, lists.View.Airline!.Switch!.At);
        if (asked) await yes.GoOn();
        Assert.All(a.Pages.Windows, w => Assert.Equal(0, JumpseatRoutesTests.Airline.Count(w, "pick!")));
    }

    /// <summary>The last press the core had for itself: judged at its yes and until the page has it, as the others are.</summary>
    [Theory]
    [InlineData("nothing")]
    [InlineData("flight")]
    [InlineData("off")]
    [InlineData("airline")]
    public async Task A_switch_is_taken_back_when_what_it_was_judged_by_goes(string goes)
    {
        await using var a = await Switching();
        var lists = a.Host.Lists;
        var running = Running(lists);
        var asked = Get<Func<Task<bool>>>(running, "MayPress");
        var yes = new HeldYes();
        Set(running, "MayPress", new Func<Task<bool>>(() => yes.Hold(asked())));
        await yes.Reached(a.Pages.Clock, lists.LookAsync);
        // The one of the events, read after the flights, may have opened late.
        var window = Assert.Single(a.Pages.Windows, w => ReferenceEquals(w, Get<object>(running, "Window")));
        switch (goes)
        {
            case "flight": await a.Host.Command((s, _) => { Fly(s); return true; }); break;
            case "off": await a.Host.Setup("airline/window", new { on = false }); break;
            case "airline": await a.Host.Setup("airline", new { value = "other.example" }); break;
            default: await a.Host.Command((_, _) => true); break;
        }
        await yes.GoOn();
        Assert.Equal(goes == "nothing" ? 1 : 0, JumpseatRoutesTests.Airline.Count(window, "pick!"));
        // Without a press it is not said that one may have been made.
        if (goes == "flight") Assert.Equal(AirlineSwitchAt.NotPressed, lists.View.Airline!.Switch!.At);
    }
}
