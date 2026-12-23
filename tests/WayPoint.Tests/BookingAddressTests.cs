using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

public sealed class BookingAddressTests
{
    private const string Base = "https://airline.example/phoenix/flight-center/";

    [Theory]
    [InlineData(Base + "routes", BookingPageKind.Routes)]
    [InlineData(Base + "routes/?page=2", BookingPageKind.Routes)]
    [InlineData(Base + "dispatch/12/34", BookingPageKind.Dispatch)]
    [InlineData(Base + "dispatch/12", BookingPageKind.Other)]
    [InlineData(Base + "booking/AB-12", BookingPageKind.Booking)]
    [InlineData(Base + "booking/a_b", BookingPageKind.Other)]
    [InlineData(Base + "booking/1/edit", BookingPageKind.Other)]
    [InlineData("https://vamsys.io/select", BookingPageKind.AirlineChoice)]
    [InlineData("https://airline.example/login", BookingPageKind.Other)]
    public void A_page_is_known_by_its_path(string address, BookingPageKind kind) => Assert.Equal(kind, VamsysPages.Paths.Kind(new(address)));

    [Fact]
    public void The_log_form_has_no_host_and_no_id()
    {
        Assert.Equal("778899", VamsysPages.Paths.Number(new(Base + "booking/778899/")));
        Assert.Null(VamsysPages.Paths.Number(new(Base + "booking/" + new string('1', 33))));
        Assert.Equal("/phoenix/flight-center/booking/…", VamsysPages.Paths.Shown(new(Base + "booking/778899?x=1")));
        Assert.Equal("/phoenix/flight-center/dispatch/…/…", VamsysPages.Paths.Shown(new(Base + "dispatch/12/34")));
        Assert.Equal("another page", VamsysPages.Paths.Shown(new("https://airline.example/pilot/secret-name")));
    }

    [Fact]
    public void Only_the_airlines_host_and_the_sign_in_host_may_load()
    {
        var site = BookingSite.For(AirlineSite.Parse("https://airline.example/pilots")!);
        Assert.Equal("https://airline.example/phoenix/flight-center/routes", VamsysPages.At(site)!.Place!.Flights.AbsoluteUri);
        foreach (var allowed in new[] { "https://airline.example/x", "https://vamsys.io/login" })
            Assert.Equal(PageVerdict.Load, VamsysPages.At(site)!.Place!.Rules.Page(new(allowed), clicked: false));
        foreach (var refused in new[]
        {
            "http://airline.example/", "https://airline.example:8443/", "https://www.airline.example/", "https://airline.example.evil.example/",
            "https://user@vamsys.io/", "https://other.example/", "https://vamsys.io.evil.example/", "http://127.0.0.1:1234/",
        })
            Assert.NotEqual(PageVerdict.Load, VamsysPages.At(site)!.Place!.Rules.Page(new(refused), clicked: false));
        // Saved at the sign-in's own address, there is no second host.
        var shared = VamsysPages.At(BookingSite.For(AirlineSite.Parse("vamsys.io/select")!))!.Place!.Rules;
        Assert.Equal(PageVerdict.Load, shared.Page(new("https://vamsys.io/x"), clicked: false));
        Assert.NotEqual(PageVerdict.Load, shared.Page(new("https://airline.example/x"), clicked: false));
    }
}
