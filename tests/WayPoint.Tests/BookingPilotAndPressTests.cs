using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>
/// The booking runner on the real window and the invented form, with something else changing the page: the pilot, or
/// the site while the press is being recorded.
/// </summary>
[Collection(WebView2Tests.Pilot)]
public sealed class BookingPilotAndPressTests
{
    private static readonly DateTimeOffset Today = new(2026, 1, 10, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Puts commands of the test's own in front of the booking script.</summary>
    private sealed class Meddling(IPageWindowHost inner) : IPageWindowHost
    {
        public IPageWindow? Window;
        public Func<bool> MayShow { get => inner.MayShow; set => inner.MayShow = value; }

        public IPageWindow Open(PageRequest request, Action<PageEnd> ended) => Window = inner.Open(request with
        {
            Script = """
                function (command) {
                  var one = function (s) { return document.querySelector(s); };
                  if (command.do === 'meddle') {
                    var acts = {
                      zone: function () { one('#time').setAttribute('aria-label', 'Departure time (UTC+2)'); },
                      kind: function () { one('#time').type = 'text'; },
                      field: function () { one('#after input[type=text]').value = 'XAMPLE2'; },
                      day: function () { one('#day').value = '2020-01-01'; },
                      network: function () { one('#network').firstElementChild.textContent = 'VATSIM'; },
                      ready: function () { one('#after > span').textContent = 'Checking the flight'; },
                      alert: function () { one('[role=alert]').textContent = 'The slot has gone'; },
                      open: function () { var p = document.createElement('p'); p.textContent = 'Additional Booking'; document.body.appendChild(p); },
                      header: function () { one('header.app-header').remove(); },
                      none: function () { },
                      submit: function () { one('button[type=submit]').click(); },
                      pick: function () { one('tbody a[href]').click(); }
                    };
                    acts[command.what]();
                    return { done: true };
                  }
                  return (
                """ + request.Script + """
                  )(command);
                }
                """,
        }, ended);

        public Task<PageAnswer?> Meddle(string what) => Window!.AskAsync($$"""{"do":"meddle","what":"{{what}}"}""", acts: true);
        public void Dispose() { }
    }

    private sealed class Told : IBookingJobTold
    {
        public void At(string icao) { }
        public readonly List<BookingAt> Steps = [];
        public Func<Task> Recording = () => Task.CompletedTask;
        public string? Number;

        public void Step(BookingStep step) { lock (Steps) Steps.Add(step.At); }
        public async Task<bool> MayPressAsync(BookingValues read)
        {
            await Recording();
            return true;
        }
        public void Booked(string number) => Number = number;
        public void NoWindow() { }
        public bool Said(BookingAt at) { lock (Steps) return Steps.Contains(at); }
        public string All() { lock (Steps) return string.Join(',', Steps); }
    }

    private static async Task Book(string mode, Func<Meddling, Told, FakeBookingPages, Task> run, string to = "XEXB", RowKey? row = null, string? pilot = null, Action<string>? log = null)
    {
        using var ui = new UiThread();
        var folder = new TempFolder();
        try
        {
            await using var pages = new FakeBookingPages(Path.Combine(AppContext.BaseDirectory, "fixtures", "vamsys-page"), mode, () => Today, (_, _) => { }, QuickClock.Times);
            using var real = new WebViewPageHost(folder.Path, ui.Post, new RecordingUrlOpener(), localOnly: true) { MayShow = () => true };
            var host = new Meddling(real);
            var window = new BookingWindow(host, new QuickClock(), site =>
            {
                var origin = pages.Start();
                return new(new PageRules([origin]), new Uri(origin, site.Start.PathAndQuery));
            }, log, today: () => Today);
            var told = new Told();
            var values = new BookingValues("XEXA", to, "X-EXMP", null, Today.AddHours(2), false, row);
            window.Book(new("f1", BookingSite.For(AirlineSite.Parse("airline.example")!), values, false, told) { Pilot = pilot });
            try { await run(host, told, pages); }
            finally
            {
                window.Stop();
                ui.Stop();
            }
        }
        finally { Remove(folder); }
    }

    /// <summary>The browser holds its profile folder for a moment after its window is closed.</summary>
    private static void Remove(TempFolder folder)
    {
        for (var i = 0; i < 40; i++)
        {
            try { folder.Dispose(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(250); }
        }
    }

    private static async Task Until(Func<bool> done, Told told)
    {
        var until = DateTime.UtcNow.AddSeconds(90);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, "timed out after " + told.All());
            await Task.Delay(50);
        }
    }

    /// <summary>A class of its own, so it runs in another lane.</summary>
    [Collection(WebView2Tests.Changes)]
    public sealed class WhileThePageChanges
    {
        [RuntimeTheory]
        [InlineData("zone")]
        [InlineData("kind")]
        [InlineData("field")]
        [InlineData("day")]
        [InlineData("network")]
        [InlineData("ready")]
        [InlineData("alert")]
        [InlineData("open")]
        [InlineData("none")]
        public Task A_page_that_changes_between_look_and_press_gets_no_click(string what) => Book("ok", async (host, told, pages) =>
        {
            // A change that did not take place would prove nothing.
            told.Recording = async () => Assert.NotNull(await host.Meddle(what));
            if (what == "none")
            {
                // The control: with nothing changed the same way does click.
                await Until(() => told.Number is not null, told);
                Assert.Equal(1, pages.Created);
                return;
            }
            await Until(() => told.Said(BookingAt.NotPressed), told);
            await QuickClock.Passes(1.5);
            Assert.Equal(0, pages.Created);
            Assert.DoesNotContain("Create Booking", pages.Presses);
        });
    }

    [RuntimeTheory]
    [InlineData("EXB0001", "none", false, null)]
    [InlineData("EXA0000", "none", true, null)]
    [InlineData("EXA0000", "header", true, "vAMSYS window: airline not checked")]
    [InlineData(null, "none", true, "vAMSYS window: airline not checked")]
    public async Task Another_airlines_username_stops_the_press_and_one_that_can_not_be_read_does_not(string? pilot, string meddle, bool books, string? logged)
    {
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        // The same flight, by its row and callsign, stands in the list of both.
        await Book("ok", async (host, told, pages) =>
        {
            told.Recording = async () => Assert.NotNull(await host.Meddle(meddle));
            await Until(() => told.Number is not null || told.Said(BookingAt.OtherAirline) || told.Said(BookingAt.NotPressed), told);
            await QuickClock.Passes(1);
            Assert.Equal((books ? 1 : 0, books, !books), (pages.Created, told.Number is not null, told.Said(BookingAt.OtherAirline)));
            Assert.Equal(books, pages.Presses.Contains("Create Booking"));
        }, row: new("XEXB", "XAMPLE101", "10:05"), pilot: pilot, log: log.Enqueue);
        Assert.Equal(logged, log.FirstOrDefault(l => l.Contains("airline not")));
        Assert.DoesNotContain(log, l => l.Contains("EXA0000") || l.Contains("EXB0001"));
    }

    [RuntimeFact]
    public Task The_chosen_row_on_the_second_page_is_dispatched() => Book("two-pages", async (_, told, pages) =>
    {
        await Until(() => pages.Created == 1, told);
        // The page is turned once, and the row of that page alone is opened.
        Assert.Equal(["Next", "Dispatch"], pages.Presses.Where(p => p is "Next" or "Dispatch" or "Preview" or "Jumpseat"));
    }, "XEXC", new("XEXC", "XAMPLE103", "14:30"));

    [RuntimeFact]
    public Task A_chosen_row_in_several_places_stops() => Book("two-flights", async (_, told, pages) =>
    {
        await Until(() => told.Said(BookingAt.SeveralFlights), told);
        Assert.Equal(0, pages.Created);
        Assert.DoesNotContain("Dispatch", pages.Presses);
    }, row: new("XEXB", null, "10:05"));

    [RuntimeTheory]
    [InlineData("signed-out", BookingAt.SignedOut, "submit")]
    [InlineData("choose-airline", BookingAt.ChooseAirline, "submit")]
    [InlineData("two-flights", BookingAt.SeveralFlights, "pick")]
    public Task It_goes_on_after_the_pilot_has_done_their_part(string mode, BookingAt stop, string does) => Book(mode, async (host, told, pages) =>
    {
        await Until(() => told.Said(stop), told);
        Assert.Equal(0, pages.Created);
        await host.Meddle(does);
        await Until(() => told.Number is not null, told);
        Assert.Equal(1, pages.Created);
        Assert.Single(pages.Presses, p => p == "Create Booking");
    });
}
