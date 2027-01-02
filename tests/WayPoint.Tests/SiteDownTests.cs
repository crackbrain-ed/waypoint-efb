using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The airline's site answers its pages with 500: what is said, when it is asked again, and that nothing is pressed a second time.</summary>
public sealed class SiteDownTests : IPageWindowHost, IBookingJobTold
{
    private const string Center = "https://airline.example/phoenix/flight-center/", Fault = "vAMSYS has a fault. wayPoint tries again at ";

    private sealed class Window(SiteDownTests site, Uri start) : IPageWindow
    {
        private int _document = 1;
        private bool _down = site._down;
        public Uri Address = start;
        public int Fronts, Goes;
        public bool Closed;

        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null) => Task.FromResult(Answer(command));
        private PageAnswer? Answer(string command)
        {
            if (Closed || _down) return Closed ? null : new(_document, Address, null) { Down = true };
            if (!command.Contains("\"do\":\"press\"")) return new(_document, Address, JsonSerializer.Serialize(site._page(Address), JsonSerializerOptions.Web));
            // The press brings another page, and that one has the fault.
            (_down, site._presses) = (true, site._presses + 1);
            return new(_document++, Address, """{"done":true}""");
        }

        public void Go(Uri address)
        {
            site.Loaded(address);
            (Address, _document, _down, Goes) = (address, _document + 1, site._down, Goes + 1);
        }
        public void Front() => Fronts++;
        public void Hide() { }
        public void Close() => Closed = true;
    }

    private readonly AirlineListStepsTests.Still _clock = new();
    private readonly List<Window> _windows = [];
    private readonly Dictionary<string, int> _asked = [];
    private readonly OutsideCalls _calls;
    private readonly OutsidePages _gate;
    private readonly BookingSite _site = BookingSite.For(AirlineSite.Parse("airline.example")!);
    private readonly List<SessionState> _sessions = [];
    private readonly AirlineListWindow _lists;
    private Func<Uri, object> _page = ScriptedPages.EmptyList;
    private bool _down = true;
    private int _presses;
    private BookingStep? _step;
    private string? _number;

    public SiteDownTests()
    {
        _calls = new(null, _clock, _ => { }, OutsideLimits.Sites);
        _gate = new(this, _calls, _clock);
        _lists = new(_gate, _clock, VamsysPages.At, session: _sessions.Add);
    }

    private int Loaded(Uri page) => _asked[page.AbsolutePath] = _asked.GetValueOrDefault(page.AbsolutePath) + 1;
    public Func<bool> MayShow { get; set; } = () => true;
    public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
    {
        Loaded(request.Start);
        _windows.Add(new(this, request.Start));
        return _windows[^1];
    }
    public void Dispose() { }

    public void Step(BookingStep step) => _step = step;
    public Task<DateTimeOffset?> MayPressAsync(BookingValues read) => Task.FromResult<DateTimeOffset?>(_clock.Now);
    public void NotMade(DateTimeOffset recorded, bool noPart) => Assert.Fail("The press was made.");
    public void Booked(string number) => _number = number;
    public void NoWindow() => Assert.Fail("There is a window.");
    public void At(string icao) { }
    public bool? GoesOn { get; set; } = true;

    private async Task Look(int seconds, Func<Task> look)
    {
        for (var i = 0; i < seconds; i++)
        {
            _clock.Now += TimeSpan.FromSeconds(1);
            await look();
        }
    }
    private Task Lists(int seconds) => Look(seconds, _lists.LookAsync);

    /// <summary>As the program goes on after a fault while somebody looks.</summary>
    private Task ListsByThemselves(int seconds) => Look(seconds, () =>
    {
        if (!_lists.FaultOver(out var flight)) return _lists.LookAsync();
        if (flight is null) _lists.Read(_site, again: true, quiet: true);
        else _lists.ReadAircraft(_site, flight);
        return _lists.LookAsync();
    });

    /// <summary>Other windows of wayPoint's take turns at the site; none given: until only so many are left this hour.</summary>
    private void Others(int? turns = null, int left = 0)
    {
        for (var i = 0; turns is { } n ? i < n : _gate.Until(new(Center + "routes"), left) is not { Why: OutsideWhy.Count }; i++)
        {
            _calls.Take(OutsideSite.VamsysPage);
            _clock.Now += TimeSpan.FromSeconds(3);
        }
    }

    private BookingWindow Booking(bool lookOnly)
    {
        var window = new BookingWindow(_gate, _clock, VamsysPages.At);
        window.Book(new("f1", _site, new("XEXA", "XEXB", "X-EXMP", null, new(2026, 12, 17, 11, 0, 0, TimeSpan.Zero), "Offline"), lookOnly, this));
        return window;
    }

    private static JsonNode SignIn(Uri address) =>
        JsonNode.Parse(JsonSerializer.Serialize(ScriptedPages.EmptyList(address)).Replace("\"signIn\":false", "\"signIn\":true").Replace("\"listRead\":true", "\"listRead\":false"))!;

    private static BookingLook Page(Uri address, bool booked)
    {
        var (form, list) = (address.AbsolutePath.Contains("/dispatch"), address.AbsolutePath.EndsWith("/routes"));
        return new(true, 1, address.AbsolutePath, false, false, list, list ? ["XEXA"] : [], list && !booked ? 1 : 0, false, form || booked && !list ? "XEXA" : null, form || booked && !list ? "XEXB" : null, form ? "X-EXMP" : null,
            0, null, form ? "11:00" : null, form ? "time" : null, form ? ["UTC"] : [], form ? "Offline" : null, form, form, form ? 1 : 0, []) { AdditionalBooking = booked && list };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_a_fault_on_the_press_the_booking_is_looked_for_and_never_pressed_again_also_after_a_restart(bool restart)
    {
        var (booked, pressed) = (false, 1);
        (_down, _page) = (false, address => Page(address, booked));
        var window = Booking(lookOnly: false);
        await Look(3, window.LookAsync);
        _windows[^1].Go(new(Center + "dispatch/12/34"));
        await Look(20, window.LookAsync);
        Assert.Equal((pressed, BookingAt.CantTell, true, true), (_presses, _step!.At, _step.Shown!.StartsWith(Fault, StringComparison.Ordinal), _windows[^1].Closed));
        _down = true;
        if (restart) { window.Stop(); window = Booking(lookOnly: true); }
        await Look(600, window.LookAsync);
        // The site is back, and its list may not show the booking yet.
        _down = false;
        await Look(900, window.LookAsync);
        Assert.Equal((pressed, BookingAt.CantTell, true, null), (_presses, _step.At, _step.Looked, _step.Again));
        booked = true;
        _windows[^1].Go(new(Center + "booking/424242"));
        await Look(3, window.LookAsync);
        Assert.Equal((pressed, "424242", 0), (_presses, _number, _windows.Sum(w => w.Fronts)));
    }

    [Fact]
    public async Task Before_the_press_the_job_waits_without_a_window_and_goes_on_by_itself_while_somebody_looks()
    {
        _page = address => Page(address, false);
        var window = Booking(lookOnly: false);
        await Look(1, window.LookAsync);
        Assert.Equal((BookingAt.Limited, Fault + "08:02Z.", true), (_step!.At, _step.Shown, _windows[^1].Closed));
        // The same press again asks the site for nothing.
        window.Stop();
        window = Booking(lookOnly: false);
        Assert.Equal((BookingAt.Limited, 1, true), (_step.At, _windows.Count, window.WaitsForSite));
        (_down, GoesOn) = (false, null);
        await Look(70, window.LookAsync);
        Assert.Equal((1, true), (_windows.Count, window.Busy));
        GoesOn = true;
        await Look(5, window.LookAsync);
        Assert.Equal((BookingAt.FormOpening, 0, 2, false), (_step.At, _windows.Sum(w => w.Fronts), _windows.Count, window.WaitsForSite));
    }

    [Fact]
    public async Task A_wait_that_is_over_books_nothing_and_says_so_with_the_press_that_is_there()
    {
        var window = Booking(lookOnly: false);
        await Look(1, window.LookAsync);
        (_down, GoesOn) = (false, false);
        await Look(70, window.LookAsync);
        Assert.Equal((1, false), (_windows.Count, window.Busy));
        var ask = new PlanFlow("f1", new(Tools.VamsysOffline, "XEXA", "XEXB", _clock.Now), [], plugins: Plugins.SimBriefPlugged.Quiet) { BooksInWindow = true, Booking = _step }.Asks().Single(a => a.Id == "makePlan");
        Assert.Equal(("vAMSYS had a fault, so wayPoint stopped and booked nothing. Press Open vAMSYS again, or book in your browser.", "Open vAMSYS again", false), (ask.Line, ask.Open, ask.CanRetry));
    }

    [Fact]
    public async Task A_later_fault_met_by_another_window_moves_the_time_of_the_lists_once()
    {
        _lists.Read(_site, again: true);
        await Lists(61);
        var (window, changes) = (Booking(lookOnly: false), 0);
        await Look(1, window.LookAsync);
        _lists.Changed = () => changes++;
        for (var i = 0; i < 3; i++) _lists.Read(_site, again: true, quiet: true);
        Assert.Equal((1, false, Fault + "08:04Z."), (changes, _lists.FaultOver(out _), _lists.View.Limit));
    }

    [Theory]
    [InlineData(false, ListsAt.Ready, SessionState.SignedIn)]
    [InlineData(true, ListsAt.SignedOut, SessionState.SignedOut)]
    public async Task A_fault_says_nothing_of_the_sign_in_and_goes_once_the_site_is_back(bool signedOut, ListsAt then, SessionState session)
    {
        _down = false;
        _lists.Read(_site, again: true);
        await Lists(10);
        var before = _lists.View;
        _down = true;
        _sessions.Clear();
        _lists.Read(_site, again: true);
        await Lists(1);
        var view = _lists.View;
        Assert.Equal((ListsAt.Limited, before.ReadAt, true, 0, 0, true), (view.At, view.ReadAt, view.Limit!.StartsWith(Fault, StringComparison.Ordinal), _sessions.Count, _windows.Sum(w => w.Fronts), _windows[^1].Closed));
        Assert.False(_lists.FaultOver(out _));
        await Lists(60);
        Assert.True(_lists.FaultOver(out var flight) && flight is null);
        (_down, _page) = (false, address => signedOut ? SignIn(address) : ScriptedPages.EmptyList(address));
        _lists.Read(_site, again: true, quiet: true);
        await Lists(10);
        Assert.Equal((then, null, false, null), (_lists.View.At, _lists.View.Limit, _lists.FaultOver(out _), _gate.Until(_windows[^1].Address)));
        Assert.Equal(session, _sessions[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task After_a_fault_and_then_wayPoints_own_limit_the_lists_are_read_again_by_themselves(bool back)
    {
        _lists.Read(_site, again: true);
        await Lists(1);
        Others(left: AirlineEventsWindow.KeptForBooking);
        await ListsByThemselves(5);
        Assert.Equal((1, false), (_windows.Count, _lists.FaultOver(out _)));
        Assert.EndsWith("which is its own limit. It can read again at 09:00Z.", _lists.View.Limit);
        _down = !back;
        await ListsByThemselves(3000);
        Assert.Equal(1, _windows.Count);
        await ListsByThemselves(3600);
        if (!back) Assert.InRange(_windows.Count, 3, 9);
        else Assert.Equal((2, ListsAt.Ready), (_windows.Count, _lists.View.At));
    }

    [Fact]
    public async Task After_a_fault_on_a_flights_aircraft_they_are_read_again_once_by_themselves_though_the_flights_were_read()
    {
        _down = false;
        _lists.Read(_site, again: true);
        await Lists(10);
        _down = true;
        _lists.ReadAircraft(_site, new("XEXB", null, null));
        await Lists(1);
        Assert.Equal((ListsAt.Ready, ListsAt.Limited, 2), (_lists.View.At, _lists.View.Fleet!.At, _windows.Count));
        _down = false;
        await ListsByThemselves(3600);
        Assert.Equal((3, false), (_windows.Count, _lists.View.Fleet!.At == ListsAt.Limited));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WayPoints_own_limit_alone_has_nothing_read_by_itself_also_when_a_fault_was_over_before(bool fault)
    {
        if (fault)
        {
            _lists.Read(_site, again: true);
            await Lists(1);
            _down = false;
            await ListsByThemselves(70);
            Assert.Equal(ListsAt.Ready, _lists.View.At);
        }
        Others();
        if (fault) _lists.ReadAircraft(_site, new("XEXB", null, null));
        else _lists.Read(_site, again: true);
        Assert.EndsWith("which is its own limit. It can read again at 09:00Z.", _lists.View.Limit);
        var windows = _windows.Count;
        await ListsByThemselves(3700);
        Assert.Equal(windows, _windows.Count);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task An_error_page_the_gate_holds_back_is_opened_anew_once_the_gate_opens_and_not_under_the_pilots_hands(bool left, bool books)
    {
        var start = new Uri(Center + "routes");
        SiteSessions sessions = new(_gate, _clock, _ => new("Sign in", start, new([start]), "", """{"do":"look"}""", _ => Task.FromResult<(SessionState?, bool)>((SessionState.SignedOut, false))));
        BookingWindow booking = new(_gate, _clock, VamsysPages.At);
        if (books) _page = address => Page(address, false);
        Func<Task> look = books ? booking.LookAsync : () => sessions.LookAsync("airline");
        Others(turns: 45);
        if (books) booking.Book(new("f1", _site, BookingValues.None, false, this) { ByHand = true });
        else sessions.SignIn("airline");
        await Look(1, look);
        Others();
        await Look(600, look);
        Assert.Equal(0, _windows[^1].Goes);
        _down = false;
        // By themselves, and they type from here on.
        if (left) _windows[^1].Go(start);
        await Look(3600, look);
        Assert.Equal((1, start, false), (_windows[^1].Goes, _windows[^1].Address, _windows[^1].Closed));
    }

    [Fact]
    public async Task A_site_that_is_down_for_an_hour_is_asked_a_few_times_whoever_asks_and_presses()
    {
        var booking = Booking(lookOnly: false);
        AirlineEventsWindow events = new(_gate, _clock, VamsysPages.At);
        for (var i = 0; i < 720; i++)
        {
            await Look(5, async () => { await _lists.LookAsync(); await booking.LookAsync(); await events.LookAsync(); });
            if (i % 3 == 0) _lists.Read(_site, again: true);
            else if (i % 3 == 1) events.Read(_site, again: true);
            else if (booking.Until(_site, false) is not null) (booking, _) = (Booking(lookOnly: false), 0);
        }
        // At 0, 1, 3, 7, 15, 30 and 45 minutes, for the flights and the booking together and for the events.
        Assert.All(_asked.Values, times => Assert.InRange(times, 5, 8));
        Assert.Equal((2, EventsAt.Limited), (_asked.Count, events.View.At));
    }

    [Fact]
    public async Task The_sign_in_window_opens_its_start_anew_once_and_never_under_the_pilots_hands()
    {
        var start = new Uri(Center + "routes");
        SiteSessions sessions = new(_gate, _clock, _ => new("Sign in", start, new([start]), "", """{"do":"look"}""", _ => Task.FromResult<(SessionState?, bool)>((SessionState.SignedOut, false))));
        Task LookAsync() => sessions.LookAsync("airline");
        sessions.Check("airline", now: true);
        await Look(1, LookAsync);
        Assert.Equal(("cantTell", true), (sessions.View()!["airline"], _windows[^1].Closed));
        for (var i = 0; i < 20; i++) sessions.Check("airline", now: true);
        _clock.Now += TimeSpan.FromSeconds(5);
        sessions.SignIn("airline");
        await Look(50, LookAsync);
        Assert.Equal((0, 2, "cantTell"), (_windows[^1].Goes, _windows.Count, sessions.View()!["airline"]));
        // The pilot is back at the form by themselves before the wait is over.
        _down = false;
        _windows[^1].Go(start);
        var goes = _windows[^1].Goes;
        await Look(300, LookAsync);
        Assert.Equal((goes, "signedOut", false), (_windows[^1].Goes, sessions.View()!["airline"], _windows[^1].Closed));
        // Their form is answered with a fault: that page is left once.
        _down = true;
        _windows[^1].Go(new(Center + "login"));
        await Look(5, LookAsync);
        _down = false;
        goes = _windows[^1].Goes;
        await Look(600, LookAsync);
        Assert.Equal((goes + 1, start), (_windows[^1].Goes, _windows[^1].Address));
    }
}
