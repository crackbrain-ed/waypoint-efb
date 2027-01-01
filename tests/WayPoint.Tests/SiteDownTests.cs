using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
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

        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            if (Closed) return Task.FromResult<PageAnswer?>(null);
            if (_down) return Task.FromResult<PageAnswer?>(new(_document, Address, null) { Down = true });
            using var asked = JsonDocument.Parse(command);
            if (asked.RootElement.GetProperty("do").GetString() != "press") return Task.FromResult<PageAnswer?>(new(_document, Address, JsonSerializer.Serialize(site._page(Address), JsonSerializerOptions.Web)));
            site._presses++;
            // The press brings another page, and that one has the fault.
            _down = true;
            return Task.FromResult<PageAnswer?>(new(_document++, Address, """{"done":true}"""));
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
        _gate = new(this, new(null, _clock, _ => { }, OutsideLimits.Sites), _clock);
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

    private async Task Look(int seconds, Func<Task> look)
    {
        for (var i = 0; i < seconds; i++)
        {
            _clock.Now += TimeSpan.FromSeconds(1);
            await look();
        }
    }

    private Task Lists(int seconds) => Look(seconds, _lists.LookAsync);

    private BookingWindow Booking(bool lookOnly)
    {
        var window = new BookingWindow(_gate, _clock, VamsysPages.At);
        window.Book(new("f1", _site, new("XEXA", "XEXB", "X-EXMP", null, new(2026, 12, 17, 11, 0, 0, TimeSpan.Zero), "Offline"), lookOnly, this));
        return window;
    }

    private static JsonNode SignIn(Uri address)
    {
        var page = JsonSerializer.SerializeToNode(ScriptedPages.EmptyList(address))!;
        (page["signIn"], page["listRead"]) = (true, false);
        return page;
    }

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
        _page = address => Page(address, booked);
        _down = false;
        var window = Booking(lookOnly: false);
        await Look(3, window.LookAsync);
        _windows[^1].Go(new(Center + "dispatch/12/34"));
        await Look(20, window.LookAsync);
        Assert.Equal((pressed, BookingAt.CantTell, true), (_presses, _step!.At, _step.Shown!.StartsWith(Fault, StringComparison.Ordinal)));
        Assert.True(_windows[^1].Closed);
        _down = true;
        if (restart)
        {
            window.Stop();
            window = Booking(lookOnly: true);
        }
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
    public async Task Before_the_press_the_job_waits_without_a_window_and_goes_on_by_itself()
    {
        _page = address => Page(address, false);
        var window = Booking(lookOnly: false);
        await Look(1, window.LookAsync);
        Assert.Equal((BookingAt.Limited, Fault + "08:02Z.", true), (_step!.At, _step.Shown, _windows[^1].Closed));
        // The same press again asks the site for nothing.
        window.Stop();
        window = Booking(lookOnly: false);
        Assert.Equal((BookingAt.Limited, 1), (_step.At, _windows.Count));
        _down = false;
        await Look(70, window.LookAsync);
        Assert.Equal((BookingAt.FormOpening, 0, 2), (_step.At, _windows.Sum(w => w.Fronts), _windows.Count));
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
        _sessions.Clear();
        _down = true;
        _lists.Read(_site, again: true);
        await Lists(1);
        var view = _lists.View;
        Assert.Equal((ListsAt.Limited, before.ReadAt, true, 0, 0), (view.At, view.ReadAt, view.Limit!.StartsWith(Fault, StringComparison.Ordinal), _sessions.Count, _windows.Sum(w => w.Fronts)));
        Assert.True(_windows[^1].Closed);
        Assert.False(_lists.FaultOver(out _));
        await Lists(60);
        Assert.True(_lists.FaultOver(out var flight) && flight is null);
        (_down, _page) = (false, address => signedOut ? SignIn(address) : ScriptedPages.EmptyList(address));
        _lists.Read(_site, again: true, quiet: true);
        await Lists(10);
        Assert.Equal((then, null, false), (_lists.View.At, _lists.View.Limit, _lists.FaultOver(out _)));
        Assert.Equal(session, _sessions[^1]);
        Assert.Null(_gate.Until(_windows[^1].Address));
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
        Assert.Equal(2, _asked.Count);
        Assert.Equal(EventsAt.Limited, events.View.At);
        Assert.InRange((_gate.Until(_site.Start)?.In ?? TimeSpan.Zero).TotalMinutes, 0, 15);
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
        Assert.Single(_windows);
        _clock.Now += TimeSpan.FromSeconds(5);
        sessions.SignIn("airline");
        await Look(50, LookAsync);
        Assert.Equal((0, "cantTell"), (_windows[^1].Goes, sessions.View()!["airline"]));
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
