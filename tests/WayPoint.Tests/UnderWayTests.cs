using System.Net;
using WayPoint.Core.Network;
using WayPoint.Core.Updates;
using static WayPoint.Tests.WindowPressTakenBackTests;

namespace WayPoint.Tests;

/// <summary>1.0.15 C1-R1: what the end of wayPoint would cut, and so keeps a closed window's wayPoint running.</summary>
public sealed class UnderWayTests
{
    private static Task<bool> Asked(Host host) => host.Worker.UnderWayAsync();
    private static readonly object Offline = new { scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00" };

    private sealed class Nobody : IFilingJobTold
    {
        public void Step(FilingStep step) { }
        public Task<bool> MayPressAsync() => Task.FromResult(false);
        public bool SwitchedOn => false;
        public void NoWindow() { }
    }

    [Fact]
    public async Task A_flight_from_Dispatch_until_it_is_cancelled()
    {
        await using var host = await Host.Start(new PumpedSource());
        await host.SetUp();
        Assert.False(await Asked(host));
        var id = (await host.Ok("/api/flights", new { scenario = "justFly", from = "XEXA" })).GetProperty("flight").GetProperty("id").GetString();
        Assert.True(await Asked(host));
        await host.Ok($"/api/flights/{id}/cancel", new { });
        Assert.False(await Asked(host));
    }

    /// <summary>"Update and restart" was pressed: a close would throw the download away.</summary>
    [Fact]
    public async Task An_update_only_while_it_is_fetched()
    {
        await using var host = await Host.Start(new PumpedSource());
        foreach (var state in Enum.GetValues<UpdateState>())
        {
            host.Hub.Update = new(state, "9.9.9", InApp: true);
            Assert.Equal(state == UpdateState.Installing, await Asked(host));
        }
    }

    [Fact]
    public async Task An_interrupted_flight()
    {
        await using var host = await Host.Start(new InterruptedSource());
        await host.Until(s => s.GetProperty("flight") is { ValueKind: System.Text.Json.JsonValueKind.Object } f && f.GetProperty("status").GetString() == "interrupted");
        Assert.True(await Asked(host));
    }

    [Fact]
    public async Task A_booking_that_waits_for_the_airline()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Ok("/api/flights", Offline);
        Assert.True(Plans(host).Booking!.Busy);
        Assert.True(await Asked(host));
    }

    /// <summary>The pilot may be booking in it.</summary>
    [Fact]
    public async Task The_airlines_window_without_a_flight_while_it_is_open()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        Assert.False(await Asked(host));
        await host.Ok("/api/airline/open");
        Assert.True(await Asked(host));
        Plans(host).Booking!.Stop();
        Assert.False(await Asked(host));
    }

    /// <summary>No flight is open in this test, so only the filing's own job can say it.</summary>
    [Fact]
    public async Task A_filing_at_work()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages);
        Assert.False(await Asked(host));
        var filing = (FilingWindow)Plans(host).Filing!;
        Uri form = new("https://my.vatsim.net/pilots/flightplan");
        filing.File(new("f", "p", form, null, true, new Nobody()) { On = VatsimForm.On });
        Assert.True(await Asked(host));
        filing.Stop();
        Assert.False(await Asked(host));
    }

    [Fact]
    public async Task A_jumpseat_until_a_reading_says_what_it_did()
    {
        await using var a = await JumpseatRoutesTests.Airline.Open();
        Assert.False(await Asked(a.Host));
        await a.Begin();
        Assert.True(await Asked(a.Host));
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        Assert.True(await Asked(a.Host));
        // The jumpseat's own window is over, and the reading of where it went goes on.
        a.Slow = true;
        await a.Until("reading");
        await a.Host.Command((_, _) => true);
        Assert.False(Plans(a.Host).Jumpseat!.Busy);
        Assert.True(await Asked(a.Host));
        a.Slow = false;
        await a.Until("done");
        await a.Ready();
        Assert.False(await Asked(a.Host));
    }

    [Fact]
    public async Task A_switch_of_the_airline_and_no_plain_reading()
    {
        await using var a = await JumpseatRoutesTests.Airline.Open(read: false);
        a.Airlines = AirlineListStepsTests.Two;
        await a.Host.SetUp();
        await a.Host.Setup("airline", new { value = "airline.example" });
        await a.Read();
        await a.Pages.ForgetChecks(a.Host);
        await a.Host.Post("/api/airline/read", new { again = true });
        Assert.True(a.Host.Lists.Busy);
        // It is read again at the next start, and nothing is pressed for it.
        Assert.False(await Asked(a.Host));
        await a.Ready();
        Assert.Equal(HttpStatusCode.Accepted, (await a.Host.Post("/api/airline/switch", new { id = "902", name = "Sample Air" })).Status);
        Assert.True(await Asked(a.Host));
    }
}
