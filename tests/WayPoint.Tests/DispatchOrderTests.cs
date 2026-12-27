using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Booking;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Dispatch books and plans first; the apps and the sim start only once that is seen.</summary>
public sealed class DispatchOrderTests
{
    private sealed class Run
    {
        public SteppedWatch Watch { get; } = new();
        public NotingStarter Starter { get; } = new();
        public ManualClock Clock { get; } = new();
        public StartingParts Parts => new(Watch, Starter, Clock);
    }

    private static async Task<Host> Ready(Run run, string bookPage = "ok")
    {
        var host = await Host.Start(new QuietSource(), starting: run.Parts, bookPage: bookPage);
        await host.SetUp();
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx", "any2gsx", "activeSky" } });
        return host;
    }

    private static async Task Turns(Host host, Run run, int turns = 6)
    {
        for (var i = 0; i < turns; i++)
        {
            run.Clock.Advance(TimeSpan.FromSeconds(1));
            await host.PollStarting();
            await host.StartsAnswered();
            foreach (var tool in run.Starter.Asked.ToList()) run.Watch.Set(tool, true);
        }
    }

    private static async Task<JsonElement> Flight(Host host) => (await host.State()).GetProperty("flight");

    private static async Task<string> Dispatch(Host host, object? request = null) =>
        (await host.Ok("/api/flights", request ?? Calls.Offline)).GetProperty("flight").GetProperty("id").GetString()!;

    [Fact]
    public async Task With_the_plan_missing_nothing_starts_and_nothing_is_asked()
    {
        var run = new Run();
        await using var host = await Ready(run);
        await Dispatch(host);
        await Turns(host, run);
        Assert.Empty(run.Starter.Asked);
        var flight = await Flight(host);
        Assert.True(flight.GetProperty("starting").GetProperty("held").GetBoolean());
        Assert.DoesNotContain(flight.GetProperty("asks").EnumerateArray(), a => a.GetProperty("id").GetString()!.StartsWith("start", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_seen_plan_releases_Active_Sky_and_then_MSFS()
    {
        var run = new Run();
        await using var host = await Ready(run);
        var id = await Dispatch(host);
        await host.Until(Calls.ReadIdle);
        await host.PlanMade(id);
        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        await host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        await Turns(host, run);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], run.Starter.Asked);
        Assert.False((await Flight(host)).GetProperty("starting").GetProperty("held").GetBoolean());
    }

    [Fact]
    public async Task Not_this_time_keeps_the_hold_until_the_pilot_says_start_anyway()
    {
        var run = new Run();
        await using var host = await Ready(run);
        var id = await Dispatch(host);
        var (status, refused) = await host.Post($"/api/flights/{id}/starting/anyway");
        Assert.Equal((System.Net.HttpStatusCode.Conflict, "nothing-held"), (status, refused.Code()));
        await host.Ok($"/api/flights/{id}/asks/makePlan/skip");
        await Held(host, run);
        var starting = (await Flight(host)).GetProperty("starting");
        Assert.Equal(("plan", true), (starting.GetProperty("heldFor").GetString(), starting.GetProperty("skipped").GetBoolean()));
        await host.Ok($"/api/flights/{id}/starting/anyway");
        await Turns(host, run);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], run.Starter.Asked);
    }

    [Fact]
    public async Task Free_flight_starts_at_once()
    {
        var run = new Run();
        await using var host = await Ready(run);
        await Dispatch(host, new { scenario = "justFly", from = "XEXA" });
        await Turns(host, run);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], run.Starter.Asked);
    }

    /// <summary>A dispatch on the airline, its booking booked for by wayPoint in a window that does nothing.</summary>
    private static async Task<(Host Host, string Id)> Airline(Run run, bool bookForMe = true, string to = "XEXB")
    {
        var pages = new ScriptedPages();
        var host = await Host.Start(new PumpedSource(), starting: run.Parts, pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx", "any2gsx", "activeSky" } });
        await host.Setup("airline", new { value = "airline.example" });
        if (bookForMe) await host.Setup("airline/window", new { on = true });
        await pages.ForgetChecks(host);
        var id = await Dispatch(host, new
        {
            scenario = "vamsysOffline", from = "XEXA", to, registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        });
        return (host, id);
    }

    private static async Task Held(Host host, Run run)
    {
        await Turns(host, run);
        Assert.Empty(run.Starter.Asked);
        var flight = await Flight(host);
        Assert.True(flight.GetProperty("starting").GetProperty("held").GetBoolean());
    }

    /// <summary>vAMSYS has the booking and so a plan for it; the pilot's read finds it.</summary>
    private static async Task BookedAndRead(Host host, string id)
    {
        host.Opener.BookingMade("778899", DateTimeOffset.UtcNow);
        await host.Command((s, now) => s.Booked(id, "778899", now));
        await host.Post($"/api/flights/{id}/plan/read", new { reason = "made" });
        await host.Until(Calls.ReadIdle);
    }

    [Fact]
    public async Task On_the_airline_the_booking_then_the_plan_then_the_programs()
    {
        var run = new Run();
        var (host, id) = await Airline(run);
        await using var _ = host;
        await Held(host, run);
        await BookedAndRead(host, id);
        await host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        await Turns(host, run);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], run.Starter.Asked);
    }

    [Theory]
    [InlineData(BookingAt.Refused)]
    [InlineData(BookingAt.SignedOut)]
    [InlineData(BookingAt.NoFlight)]
    [InlineData(BookingAt.CantTell)]
    public async Task A_failed_booking_does_not_start_the_sim(BookingAt stop)
    {
        var run = new Run();
        var (host, id) = await Airline(run);
        await using var _ = host;
        await host.Command((s, now) => { s.Booking(id, new(stop), now); return true; });
        await Held(host, run);
    }

    [Fact]
    public async Task A_failed_plan_does_not_start_the_sim()
    {
        var run = new Run();
        var (host, id) = await Airline(run);
        await using var _ = host;
        // Booked, and no plan of it anywhere.
        await host.Command((s, now) => s.Booked(id, "778899", now));
        await host.Post($"/api/flights/{id}/plan/read", new { reason = "made" });
        await host.Until(Calls.ReadIdle);
        await Held(host, run);
    }

    [Fact]
    public async Task With_booking_switched_off_the_programs_wait_for_the_plan()
    {
        var run = new Run();
        var (host, id) = await Airline(run, bookForMe: false);
        await using var _ = host;
        await Held(host, run);
        host.Opener.BookingMade("778899", DateTimeOffset.UtcNow);
        await host.Post($"/api/flights/{id}/plan/read", new { reason = "made" });
        await host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        await Turns(host, run);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], run.Starter.Asked);
    }

    [Fact]
    public async Task A_plan_to_other_airports_starts_nothing()
    {
        var run = new Run();
        var (host, id) = await Airline(run, to: "XEXD");
        await using var _ = host;
        await BookedAndRead(host, id);
        await Held(host, run);
    }

    [Fact]
    public async Task A_cancelled_flight_releases_nothing()
    {
        var run = new Run();
        await using var host = await Ready(run);
        var id = await Dispatch(host);
        await host.Ok($"/api/flights/{id}/cancel");
        var second = await Dispatch(host);
        await Turns(host, run);
        Assert.NotEqual(id, second);
        Assert.Empty(run.Starter.Asked);
    }

    [Fact]
    public async Task A_held_run_goes_on_after_a_restart_once_the_pilot_says_so()
    {
        var run = new Run();
        using var folder = new TempFolder();
        string id;
        await using (var first = await Host.Start(new QuietSource(), folder: folder, starting: run.Parts))
        {
            await first.SetUp();
            id = await Dispatch(first);
        }
        await using var host = await Host.Start(new QuietSource(), folder: folder, starting: run.Parts);
        await Turns(host, run);
        Assert.Empty(run.Starter.Asked);
        Assert.Equal("none", (await Flight(host)).Ask("startMsfs"));
        await host.Ok($"/api/flights/{id}/asks/makePlan/skip");
        await host.Ok($"/api/flights/{id}/starting/anyway");
        await Turns(host, run);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], run.Starter.Asked);
        Assert.Equal("none", (await Flight(host)).Ask("startMsfs"));
    }

    private static (FixedApps Pc, AppsParts Parts) Pc()
    {
        var pc = new FixedApps(WayPoint.App.Services.KnownApps);
        var sim = new FixedProgramWatch();
        sim.States[ProgramId.Msfs2024] = false;
        return (pc, new(pc, pc, pc, pc, pc, pc, pc, sim, new ManualClock()));
    }

    /// <summary>A flight with no program of wayPoint's in its flow, and one app of the pilot's.</summary>
    private static async Task<(Host Host, FixedApps Pc, string Id)> WithOwnApp(Run run, string moment, string[] ticked)
    {
        var (pc, parts) = Pc();
        var host = await Host.Start(new QuietSource(), starting: run.Parts, apps: parts);
        await host.SetUp();
        await host.Setup("tools", new { ticked });
        await host.Setup("apps/scan", new { });
        await host.Setup("apps/app", new { id = "volanta", on = true, moment });
        var id = await Dispatch(host);
        return (host, pc, id);
    }

    [Fact]
    public async Task Own_apps_alone_start_after_the_plan()
    {
        var run = new Run();
        var (host, pc, id) = await WithOwnApp(run, "onStart", ["gsx"]);
        await using var _ = host;
        await Turns(host, run);
        Assert.Empty(pc.Started);
        await host.PlanMade(id);
        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        await host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        await Turns(host, run);
        Assert.Equal([InventedPc.Volanta], pc.Started);
    }

    [Fact]
    public async Task The_sim_waits_for_the_apps_before_it()
    {
        var run = new Run();
        var (host, pc, id) = await WithOwnApp(run, "beforeSim", ["msfs2024"]);
        await using var _ = host;
        await host.Ok($"/api/flights/{id}/asks/makePlan/skip");
        await host.Ok($"/api/flights/{id}/starting/anyway");
        await Turns(host, run, 1);
        Assert.Empty(run.Starter.Asked);
        Assert.Equal([InventedPc.Volanta], pc.Started);
        await Turns(host, run);
        Assert.Equal([ProgramId.Msfs2024], run.Starter.Asked);
    }
}
