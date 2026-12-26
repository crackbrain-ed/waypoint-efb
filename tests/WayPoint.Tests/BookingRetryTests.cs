using WayPoint.Core.Booking;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A second try after a press that was not made: a press only after a look that found no booking.</summary>
public sealed class BookingRetryTests
{
    private const string Base = "https://airline.example/phoenix/flight-center/";
    private const string Routes = Base + "routes", Form = Base + "dispatch/1/2", Booked = Base + "booking/900";
    private static readonly BookingSite Site = BookingSite.For(AirlineSite.Parse("airline.example")!);
    private static readonly BookingValues Values = new("XEXA", "XEXB", "X-EXMP", null, At(3600), "Offline");

    private static BookingLook Blank => new(true, 1, "", false, false, false, [], 0, false, null, null, null, 0, null, null, null, [], null, false, false, 0, []);
    private static BookingLook List => Blank with { ListRead = true, Departures = ["XEXA"], Matches = 1 };
    private static BookingLook Filled => Blank with
    {
        From = "XEXA", To = "XEXB", Aircraft = "X-EXMP XTWN", Time = "11:00", TimeKind = "time", Zones = ["UTC"],
        Network = Values.Network, NetworkOffered = true, ReadyToDispatch = true, Buttons = 1,
    };

    private sealed class Retry
    {
        private readonly BookingSteps _steps = new(VamsysPages.Paths, Values, lookOnly: false, checkFirst: true);
        private double _t;
        private string _address = "";
        private int _document;
        public List<BookingNext> Asked { get; } = [];
        public BookingAt At => _steps.Step.At;

        public Retry Show(string address, BookingLook look, double seconds = 4)
        {
            if (address != _address) (_address, _document) = (address, _document + 1);
            var uri = new Uri(address);
            for (var end = _t + seconds; _t < end; _t += 0.5)
            {
                var next = _steps.Look(look with { Path = uri.AbsolutePath, Origin = _document }, uri, _document, Support.At(_t));
                if (next is BookingNext.Nothing) continue;
                Asked.Add(next);
                if (next is BookingNext.Act) _steps.Acted(true, Support.At(_t));
                if (next is BookingNext.Press or BookingNext.Finished) break;
            }
            return this;
        }
    }

    [Fact]
    public void A_press_known_not_made_is_made_once_after_a_look()
    {
        var retry = new Retry().Show(Routes, List, 1);
        Assert.Empty(retry.Asked);
        retry.Show(Routes, List).Show(Form, Filled);
        Assert.Single(retry.Asked.OfType<BookingNext.Press>());
    }

    [Fact]
    public void A_form_opened_by_hand_before_the_look_is_clear_is_left_alone()
    {
        var retry = new Retry().Show(Form, Filled, 20);
        Assert.Empty(retry.Asked);
    }

    [Fact]
    public void An_existing_booking_is_not_booked_again()
    {
        var retry = new Retry().Show(Routes, List with { AdditionalBooking = true }).Show(Routes, List).Show(Form, Filled);
        Assert.Empty(retry.Asked);
        Assert.Equal(BookingAt.AlreadyBooked, retry.At);
    }

    [Fact]
    public void Another_booking_page_stops_too()
    {
        var retry = new Retry().Show(Booked, Blank with { From = "XEXC", To = "XEXD" }).Show(Routes, List);
        Assert.Empty(retry.Asked);
        Assert.Equal(BookingAt.AlreadyBooked, retry.At);
    }

    [Fact]
    public void This_flights_booking_page_is_taken_as_booked()
    {
        var retry = new Retry().Show(Booked, Blank with { From = "XEXA", To = "XEXB" });
        Assert.Equal("900", Assert.IsType<BookingNext.Finished>(Assert.Single(retry.Asked)).Number);
    }
}

/// <summary>The retry through the program: what is in the file, and what the page is told.</summary>
public sealed class BookingRetryHostTests
{
    private static readonly object Offline = new
    {
        scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
    };

    private static async Task<(Host Host, ScriptedPages Pages, string Id)> Stopped(TempFolder? folder = null)
    {
        var pages = new ScriptedPages();
        var host = await Host.Start(new PumpedSource(), folder: folder, pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = true });
        await pages.ForgetChecks(host);
        var id = (await host.Ok("/api/flights", Offline)).GetProperty("flight").GetProperty("id").GetString()!;
        pages.Window.Ended(WayPoint.Core.Pages.PageEnd.Crashed);
        await host.Until(s => Ask(s).GetProperty("window").GetString() == "stopped");
        return (host, pages, id);
    }

    private static System.Text.Json.JsonElement Ask(System.Text.Json.JsonElement state) =>
        state.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan");

    [Fact]
    public async Task A_stop_offers_Try_again_and_it_opens_a_new_window()
    {
        var (host, pages, id) = await Stopped();
        await using var _ = host;
        Assert.True(Ask(await host.State()).GetProperty("canRetry").GetBoolean());
        var state = await host.Ok($"/api/flights/{id}/booking/retry");
        Assert.Equal("working", Ask(state).GetProperty("window").GetString());
        Assert.Equal(2, pages.Windows.Count);
    }

    [Fact]
    public async Task While_wayPoint_books_a_retry_is_refused()
    {
        var (host, pages, id) = await Stopped();
        await using var _ = host;
        await host.Ok($"/api/flights/{id}/booking/retry");
        var (status, body) = await host.Post($"/api/flights/{id}/booking/retry");
        Assert.Equal((System.Net.HttpStatusCode.Conflict, "booking-busy"), (status, body.Code()));
    }
}
