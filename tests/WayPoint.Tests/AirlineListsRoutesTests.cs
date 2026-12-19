using System.Net;

namespace WayPoint.Tests;

/// <summary>The reading through the program, with windows that only record what was opened.</summary>
public sealed class AirlineListsRoutesTests
{
    private static async Task<(Host Host, ScriptedPages Pages)> WithAirline()
    {
        var pages = new ScriptedPages();
        var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await pages.ForgetChecks(host);
        return (host, pages);
    }

    private static async Task Read(Host host)
    {
        var (status, _) = await host.Post("/api/airline/read", new { again = false });
        Assert.Equal(HttpStatusCode.Accepted, status);
    }

    [Fact]
    public async Task A_check_or_a_sign_in_while_reading_opens_no_second_window()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        await Read(host);
        await host.Ok("/api/sessions/check");
        await host.Command((_, _) => true);
        Assert.Single(pages.Windows, w => w.Request.Title.Contains("vAMSYS"));
        await host.Post("/api/sessions/vamsys/sign-in", new { });
        await host.Command((_, _) => true);
        // One window per site: the check opens none, and a sign-in takes the place of the reading.
        Assert.Single(pages.Windows, w => w.Request.Title.Contains("vAMSYS") && !w.Closed);
    }

    [Fact]
    public async Task Dispatch_ends_a_reading_and_none_begins_while_a_flight_is_open()
    {
        var (host, pages) = await WithAirline();
        await using var _ = host;
        await Read(host);
        await host.Ok("/api/flights", new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        });
        Assert.True(pages.Windows[0].Closed);
        var (status, body) = await host.Post("/api/airline/read", new { again = true });
        Assert.Equal((HttpStatusCode.Conflict, "flight-open"), (status, body.Code()));
    }

    [Fact]
    public async Task Without_an_airline_nothing_is_read()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        var (status, body) = await host.Post("/api/airline/read", new { again = false });
        Assert.Equal((HttpStatusCode.Conflict, "setup-needed"), (status, body.Code()));
        Assert.Empty(pages.Windows);
    }
}
