using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The moment between a switch of the airline and the reading that follows it: vAMSYS has one window, and nothing stays busy.</summary>
public sealed class AirlineSwitchGapTests
{
    /// <summary>One window: the pages of the list's own tests, whose press on a card is answered and leads to the picked airline.</summary>
    private sealed class Page(AirlineListStepsTests.Window inner, PageRequest request, Action<PageEnd> ended) : IPageWindow
    {
        public readonly AirlineListStepsTests.Window Inner = inner;
        public PageRequest Request => request;
        public Action<PageEnd> Ended => ended;
        /// <summary>Nothing comes of the press.</summary>
        public bool Silent, Down;

        public async Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            if (Down && Inner.Acts.Contains("pick")) return new(2, Inner.Address, null) { Down = true };
            var answer = await Inner.AskAsync(command, acts, document);
            if (!acts || Inner.Acts[^1] != "pick" || answer is null) return answer;
            if (!Silent)
            {
                Inner.Pilot = "EXB0001";
                Inner.Move("routes");
            }
            return answer with { Json = """{"done":true}""" };
        }

        public void Go(Uri address) => Inner.Go(address);
        public void Front() => Inner.Front();
        public void Hide() => Inner.Hide();
        public void Close() => Inner.Close();
    }

    /// <summary>The program's window for the lists on a clock and a site of the test's, and what is done in the moment a switch is over.</summary>
    private sealed class Reading : IPageWindowHost
    {
        public readonly ManualClock Clock = new();
        public readonly List<Page> Opened = [];
        public readonly AirlineListWindow Lists;
        public readonly BookingSite Site = BookingSite.For(AirlineSite.Parse("airline.example")!);
        public readonly List<AirlineSwitchAt> Told = [];
        /// <summary>The airline the header shows.</summary>
        public string Pilot = "EXA0000";
        public OutsideHold? Held;
        /// <summary>What the pages of the next windows tell of notices that stand before them.</summary>
        public object? Notices;
        /// <summary>How the next windows end before they are open; or they fail.</summary>
        public PageEnd? Ends;
        public bool Fails;
        /// <summary>The most windows that were open at once.</summary>
        public int Most;
        public Action? InTheGap;
        public bool? BusyInTheGap, BusyWhenTold;
        public int OpenedInTheGap;

        public Reading()
        {
            Lists = new(this, Clock, VamsysPages.At);
            Lists.Changed = () =>
            {
                if (BusyInTheGap is not null || Told.Count == 0) return;
                (BusyInTheGap, OpenedInTheGap) = (Lists.Busy, Opened.Count);
                InTheGap?.Invoke();
            };
        }

        public Func<bool> MayShow { get; set; } = () => true;
        public OutsideHold? Until(Uri start, int keep = 0) => Held;
        public void Dispose() { }

        public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
        {
            if (Fails) throw new InvalidOperationException("Invented failure.");
            var page = new Page(new(request.Start) { Pilot = Pilot, Airlines = AirlineListStepsTests.Two, Notices = Notices, ListRead = Notices is null, Rows = Notices is null ? ["XEXB"] : [] }, request, ended);
            Opened.Add(page);
            if (Ends is { } end)
            {
                page.Close();
                ended(end);
            }
            Most = Math.Max(Most, Opened.Count(p => !p.Inner.Closed));
            return page;
        }

        public Page Window => Opened[^1];

        // The wall clock alone: the window's own watch never runs, so every look is the test's.
        public async Task Look(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                Clock.SetWall(Clock.GetUtcNow().AddSeconds(1));
                await Lists.LookAsync();
            }
        }

        /// <summary>The flights are read, then a switch to the other airline is made up to its end.</summary>
        public async Task<Reading> Switched(AirlineSwitchAt at = AirlineSwitchAt.Done, Action? inTheGap = null, bool down = false)
        {
            Assert.Null(Lists.Read(Site, again: false));
            await Look(8);
            Assert.Equal((ListsAt.Ready, false), (Lists.View.At, Lists.Busy));
            InTheGap = inTheGap;
            if (at == AirlineSwitchAt.Already) Pilot = "EXB0001";
            Lists.Switch(Site, "902", null, said =>
            {
                // Told first: the view does not say it yet, and nobody was told that it changed.
                if (Told.Count == 0) BusyWhenTold = Lists.Busy && BusyInTheGap is null;
                Told.Add(said);
                // From here on the site is at the picked airline.
                if (at != AirlineSwitchAt.BookingOpen) Pilot = "EXB0001";
            });
            var window = Window;
            (window.Silent, window.Down, window.Inner.Open) = (at == AirlineSwitchAt.NotConfirmed && !down, down, at == AirlineSwitchAt.BookingOpen);
            for (var i = 0; i < 20 && Told.Count == 0; i++)
            {
                await Look(1);
                // Pressed, and the window is gone before the header said anything.
                if (window.Silent && window.Inner.Acts.Contains("pick")) window.Ended(PageEnd.Crashed);
            }
            Assert.Equal(at, Told[0]);
            Assert.NotNull(BusyInTheGap);
            return this;
        }

        /// <summary>Nothing is left busy, and the pilot's next press reads.</summary>
        public async Task ReadsAgain()
        {
            Assert.False(Lists.Busy);
            Assert.All(Opened, p => Assert.True(p.Inner.Closed));
            (Held, Ends, Fails) = (null, null, false);
            var opened = Opened.Count;
            Assert.Null(Lists.Read(Site, again: true));
            Assert.Equal((true, opened + 1), (Lists.Busy, Opened.Count));
            await Look(8);
            Assert.Equal((ListsAt.Ready, false, 1), (Lists.View.At, Lists.Busy, Lists.View.Flights.Count));
            Assert.Equal(1, Most);
        }
    }

    private static readonly OutsideHold Hold = new(OutsideWhy.Count, Support.T0.AddHours(1), TimeSpan.FromHours(1), "Invented limit.");
    private static readonly RowKey Flight = new("XEXB", "XAMPLEB", "10:05");

    [Theory]
    [InlineData(AirlineSwitchAt.Done)]
    [InlineData(AirlineSwitchAt.Already)]
    [InlineData(AirlineSwitchAt.NotConfirmed)]
    [InlineData(AirlineSwitchAt.NotConfirmed, true)]
    public async Task From_a_switch_to_the_reading_after_it_the_window_is_busy_all_the_time(AirlineSwitchAt at, bool down = false)
    {
        var r = await new Reading().Switched(at, down: down);
        Assert.Equal((true, true), (r.BusyWhenTold, r.BusyInTheGap));
        // The switch's window was the last one then; now the reading's is open.
        Assert.Equal((2, 3, true), (r.OpenedInTheGap, r.Opened.Count, r.Lists.Busy));
        await r.Look(8);
        Assert.Equal((ListsAt.Ready, false, "Sample Air", at), (r.Lists.View.At, r.Lists.Busy, r.Lists.View.Airline.Name, r.Lists.View.Airline.Switch!.At));
        Assert.Equal([at], r.Told);
        Assert.Equal(at == AirlineSwitchAt.Already ? 0 : 1, r.Opened.Sum(p => p.Inner.Acts.Count(a => a == "pick")));
        await r.ReadsAgain();
    }

    [Fact]
    public async Task A_switch_with_no_reading_after_it_is_over_at_once()
    {
        var r = await new Reading().Switched(AirlineSwitchAt.BookingOpen);
        Assert.Equal((false, 2), (r.BusyInTheGap, r.Opened.Count));
        Assert.Equal((ListsAt.Ready, 1), (r.Lists.View.At, r.Lists.View.Flights.Count));
        await r.ReadsAgain();
    }

    // Each way the reading after a switch may never come: none leaves the window busy.

    [Fact]
    public async Task The_limit_reached_says_so_and_frees_the_window()
    {
        var r = new Reading();
        await r.Switched(inTheGap: () => r.Held = Hold);
        Assert.True(r.BusyInTheGap);
        Assert.Equal((ListsAt.Limited, ListsAt.Limited, Hold, 2), (r.Lists.View.At, r.Lists.Ended, r.Lists.Held, r.Opened.Count));
        await r.ReadsAgain();
    }

    [Theory]
    [InlineData("EXB0001", "Sample Air")]
    [InlineData("EXC0002", null)]
    public async Task A_switch_to_an_airline_with_notices_to_read_never_leaves_the_old_one_named(string header, string? name)
    {
        Reading r = new();
        await r.Switched(inTheGap: () =>
        {
            // Nothing says yet which airline it is, and the old one is not claimed.
            Assert.Equal((null, 0), (r.Lists.View.Airline.Name, r.Lists.View.Airline.List!.Count(c => c.Current)));
            (r.Notices, r.Pilot, r.InTheGap) = (new { said = true, listed = true, unread = 2 }, header, null);
        });
        await r.Look(20);
        var view = r.Lists.View;
        Assert.Equal((ListsAt.NoticesFirst, 2, false, name), (view.At, view.Notices, r.Lists.Busy, view.Airline.Name));
        // Before the press a booking was looked for, so there is no airline left to name.
        Assert.Equal((false, null), (view.Airline.Switch!.BookingNotLooked, view.Airline.Switch.Left));
        Assert.Equal((AirlineSwitchAt.Done, name is null ? 0 : 1), (view.Airline.Switch!.At, view.Airline.List!.Count(c => c.Current)));
        Assert.Equal((3, 0), (r.Opened.Count, r.Window.Inner.Goes));
    }

    [Fact]
    public async Task A_switch_made_from_before_the_notices_says_that_no_booking_was_looked_for()
    {
        Reading r = new();
        r.Lists.Read(r.Site, again: false);
        await r.Look(8);
        r.Notices = new { said = true, listed = true, unread = 2 };
        r.Lists.Switch(r.Site, "902", null, r.Told.Add);
        await r.Look(20);
        Assert.Equal([AirlineSwitchAt.Done], r.Told);
        Assert.Equal(new AirlineSwitch(AirlineSwitchAt.Done, "Sample Air") { BookingNotLooked = true, Left = "Example Air" }, r.Lists.View.Airline.Switch);
        Assert.Equal(["pick"], r.Opened[1].Inner.Acts);
        Assert.Empty(r.Window.Inner.Acts);
    }

    [Theory]
    [InlineData(PageEnd.NotAvailable, ListsAt.NoWindow)]
    [InlineData(PageEnd.Crashed, ListsAt.NoAnswer)]
    [InlineData(PageEnd.Limited, ListsAt.Limited)]
    public async Task A_window_that_ends_as_it_opens_says_so_and_frees_the_window(PageEnd end, ListsAt said)
    {
        var r = new Reading();
        await r.Switched(inTheGap: () => r.Ends = end);
        Assert.True(r.BusyInTheGap);
        Assert.Equal((said, said), (r.Lists.View.At, r.Lists.Ended));
        await r.ReadsAgain();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failure_before_the_window_is_open_frees_it(bool told)
    {
        var r = new Reading();
        // The one who is told fails, or the opening itself.
        await r.Switched(inTheGap: () => _ = told ? throw new InvalidOperationException("Invented failure.") : r.Fails = true);
        Assert.True(r.BusyInTheGap);
        Assert.Equal((ListsAt.NoAnswer, 2), (r.Lists.View.At, r.Opened.Count));
        await r.ReadsAgain();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stopped_or_forgotten_in_that_moment_no_window_opens_after_it(bool forget)
    {
        var r = new Reading();
        // A booking, a sign-in or a jumpseat takes the site; or the airline in the settings is another one.
        await r.Switched(inTheGap: () =>
        {
            if (forget) r.Lists.Forget();
            else r.Lists.Stop();
        });
        Assert.Equal((2, false, ListsAt.None), (r.Opened.Count, r.Lists.Busy, r.Lists.View.At));
        Assert.Equal(forget ? null : AirlineSwitchAt.Done, r.Lists.View.Airline.Switch?.At);
        await r.ReadsAgain();
    }

    [Fact]
    public async Task The_closed_window_of_the_switch_does_not_end_the_reading_after_it()
    {
        var r = new Reading();
        await r.Switched(inTheGap: () =>
        {
            // The pilot closes it, and its end is told late.
            r.Window.Request.Hidden!();
            r.Window.Ended(PageEnd.Crashed);
        });
        Assert.Equal((true, 3), (r.Lists.Busy, r.Opened.Count));
        await r.Look(8);
        Assert.Equal(ListsAt.Ready, r.Lists.View.At);
        await r.ReadsAgain();
    }

    // What the pilot asks for in that moment.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Flights_asked_for_in_that_moment_are_the_ones_read_after_the_switch(bool again)
    {
        var r = new Reading();
        OutsideHold? held = Hold;
        await r.Switched(inTheGap: () => held = r.Lists.Read(r.Site, again));
        Assert.Null(held);
        // One reading serves both.
        Assert.Equal((3, true), (r.Opened.Count, r.Lists.Busy));
        await r.Look(8);
        Assert.Equal((ListsAt.Ready, "Sample Air"), (r.Lists.View.At, r.Lists.View.Airline.Name));
        await r.ReadsAgain();
    }

    [Fact]
    public async Task Aircraft_asked_for_in_that_moment_wait_for_the_flights_and_are_offered_again()
    {
        var r = new Reading();
        await r.Switched(AirlineSwitchAt.Already, () => r.Lists.ReadAircraft(r.Site, Flight));
        Assert.Equal((3, true, ListsAt.None), (r.Opened.Count, r.Lists.Busy, r.Lists.View.Fleet!.At));
        await r.Look(8);
        Assert.Equal((ListsAt.Ready, false, ListsAt.None), (r.Lists.View.At, r.Lists.Busy, r.Lists.View.Fleet!.At));
        r.Lists.ReadAircraft(r.Site, Flight);
        Assert.Equal((4, ListsAt.Reading, 1), (r.Opened.Count, r.Lists.View.Fleet!.At, r.Most));
    }

    [Fact]
    public async Task Aircraft_held_from_before_are_served_in_that_moment_too()
    {
        var r = new Reading();
        r.Lists.Read(r.Site, again: false);
        await r.Look(8);
        r.Lists.ReadAircraft(r.Site, Flight);
        await r.Look(4);
        r.Window.Inner.Move("dispatch/12/101");
        r.Window.Inner.Aircraft = ["X-AMPA | XTWN"];
        await r.Look(10);
        Assert.Equal((ListsAt.Ready, 2), (r.Lists.View.Fleet!.At, r.Opened.Count));
        FleetView? served = null;
        await r.Switched(AirlineSwitchAt.Already, () =>
        {
            r.Lists.ReadAircraft(r.Site, Flight);
            served = r.Lists.View.Fleet;
        });
        Assert.Equal((ListsAt.Ready, "X-AMPA"), (served!.At, Assert.Single(served.Aircraft).Registration));
        Assert.Equal((4, true), (r.Opened.Count, r.Lists.Busy));
        await r.Look(8);
        await r.ReadsAgain();
    }

    [Fact]
    public async Task Change_airline_in_that_moment_takes_the_place_of_the_reading()
    {
        var r = new Reading();
        await r.Switched(inTheGap: () => r.Lists.Choose(r.Site));
        // The pilot's window alone, in front, on the choice page.
        Assert.Equal((3, 1, true), (r.Opened.Count, r.Most, r.Lists.Busy));
        Assert.Equal((PageTitles.ChooseAirline, 1, false), (r.Window.Request.Title, r.Window.Inner.Fronts, r.Window.Inner.Closed));
        await r.Look(3);
        r.Window.Inner.Move("routes");
        await r.Look(8);
        Assert.Equal((ListsAt.Ready, "Sample Air"), (r.Lists.View.At, r.Lists.View.Airline.Name));
        await r.ReadsAgain();
    }

    [Fact]
    public async Task Another_switch_in_that_moment_is_made_and_the_flights_are_read_after_it()
    {
        var r = new Reading();
        await r.Switched(inTheGap: () => r.Lists.Switch(r.Site, "902", null, r.Told.Add));
        Assert.Equal((3, 1, true), (r.Opened.Count, r.Most, r.Lists.Switching));
        await r.Look(16);
        Assert.Equal([AirlineSwitchAt.Done, AirlineSwitchAt.Already], r.Told);
        Assert.Equal((4, ListsAt.Ready), (r.Opened.Count, r.Lists.View.At));
        await r.ReadsAgain();
    }

    [Fact]
    public async Task The_window_asked_for_in_that_moment_comes_to_the_front_once_it_is_open()
    {
        var r = new Reading();
        var shown = false;
        await r.Switched(inTheGap: () => shown = r.Lists.Show());
        Assert.Equal((true, true, 1), (shown, r.Lists.Shown, r.Window.Inner.Fronts));
        // The pilot closes it: it is only put away, and the reading goes on.
        r.Window.Request.Hidden!();
        Assert.Equal((false, true), (r.Lists.Shown, r.Lists.Busy));
        await r.Look(8);
        await r.ReadsAgain();
    }

    // Through the program: the events that are due after the switch.

    private static object Says(Uri address) => new
    {
        ready = true, origin = 1, path = address.AbsolutePath, signIn = false, robot = false, listRead = true, more = false, pageSize = false, mark = "1",
        rows = new[]
        {
            new { to = "XEXB", from = "XEXA", flight = "XMP12", @operator = "Example Air", types = "XTWN", departs = "10:05", arrives = "12:05", duration = "2:00", days = "Daily", zones = new[] { "UTC" } },
        },
        from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(),
        pilot = "EXA0000", airlines = address.AbsolutePath == "/select" ? AirlineListStepsTests.Two : null,
        // A press is made and nothing comes of it: the switch ends as not confirmed.
        done = true, cards = Array.Empty<object>(), lines = new[] { "Events" },
    };

    [Fact]
    public async Task The_events_due_after_a_switch_wait_for_the_reading_that_follows_it()
    {
        var clock = new ManualClock();
        var pages = new ScriptedPages { Says = Says };
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true, listsClock: clock, windows: pages.Clock);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await pages.ForgetChecks(host);

        async Task<string?> At() => (await host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("at").GetString();
        async Task Looks(Func<Task<bool>> done)
        {
            for (var looks = 0; !await done(); looks++)
            {
                Assert.True(looks < 200, $"not done after {looks} looks: {await At()}");
                clock.Advance(AirlineListWindow.Every);
                await host.Lists.LookAsync();
            }
            // The worker's turn on what was told last.
            await host.Command((_, _) => true);
        }
        List<string> Open() => pages.Windows.Where(w => !w.Closed).Select(w => w.Request.Start.AbsolutePath == VamsysPages.Events ? "events" : "lists").ToList();

        await host.Post("/api/airline/read", new { again = false });
        await Looks(async () => await At() == "ready");
        // The first reading's events are at work; the switch takes the site from them, so they are due again.
        Assert.Equal(["events"], Open());
        (bool Turned, bool Busy, List<string> Open)? gap = null;
        var told = host.Lists.Changed;
        host.Lists.Changed = () =>
        {
            told();
            if (gap is not null || host.Lists.View.Airline.Switch is not { At: AirlineSwitchAt.NotConfirmed }) return;
            // The worker has its turn on this before the next reading is opened, as it may in the program.
            var turned = host.Command((_, _) => true).Wait(Support.Hung);
            gap = (turned, host.Lists.Busy, Open());
        };
        await host.Post("/api/airline/switch", new { id = "902", name = "Sample Air" });
        await Looks(() => Task.FromResult(gap is not null));
        Assert.True(gap!.Value.Turned, "the worker had no turn before the next reading");
        Assert.Equal(("", true), (string.Join(',', gap.Value.Open), gap.Value.Busy));
        Assert.Equal(["lists"], Open());
        // The reading is over: now the events are read, once.
        var before = pages.Windows.Count;
        await Looks(async () => await At() == "ready" && !host.Lists.Busy);
        Assert.Equal(["events"], Open());
        Assert.Equal(before + 1, pages.Windows.Count);
    }
}
