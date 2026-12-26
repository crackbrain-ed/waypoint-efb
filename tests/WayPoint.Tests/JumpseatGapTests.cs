using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Outside;
using WayPoint.Core.Session;
using static WayPoint.Tests.WindowPressTakenBackTests;

namespace WayPoint.Tests;

/// <summary>1.0.15 A4: between the end of a jumpseat and the worker's turn on it, nothing else at the airline begins.</summary>
public sealed class JumpseatGapTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>The session's channel stands still until it is let go: what is told meanwhile waits in it.</summary>
    private sealed class Held : IDisposable
    {
        private readonly ManualResetEventSlim _go = new();
        private Task _busy = null!;

        public static async Task<Held> Of(Host host)
        {
            var held = new Held();
            var stands = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            held._busy = host.Command((_, _) => { stands.SetResult(); return held._go.Wait(Limit); });
            await stands.Task.WaitAsync(Limit);
            return held;
        }

        public Task Release()
        {
            _go.Set();
            return _busy;
        }

        public void Dispose() => _go.Set();
    }

    private static async Task<JumpseatRoutesTests.Airline> Open(OutsideCalls? outside = null)
    {
        var a = await JumpseatRoutesTests.Airline.Open(read: false, outside: outside);
        a.Airlines = AirlineListStepsTests.Two;
        await a.Host.SetUp();
        await a.Host.Setup("airline", new { value = "airline.example" });
        await a.Read();
        await a.Pages.ForgetChecks(a.Host);
        return a;
    }

    private static JumpseatWindow Window(JumpseatRoutesTests.Airline a) => Plans(a.Host).Jumpseat!;

    private static Task Pressed(JumpseatRoutesTests.Airline a) => a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");

    /// <summary>A4-R1: asked before the worker has the end, each is refused as during the jumpseat. After it each passes.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Dispatch_a_reading_and_a_switch_in_the_gap_are_refused_and_pass_after_it(bool pressed)
    {
        await using var a = await Open();
        await a.Begin();
        if (pressed) await Pressed(a);
        var worker = a.Host.Worker;
        using var held = await Held.Of(a.Host);
        // These are in the channel before the word of the end is.
        var start = worker.StartFlightAsync(new("vamsysOffline", "", ""));
        var read = worker.ReadListsAsync(true);
        var change = worker.SwitchAirlineAsync("902", "Sample Air");
        a.Windows.Single().Request.Hidden!();
        Assert.True(a.Windows.Single().Closed);
        Assert.True(Window(a).Busy);
        await held.Release();
        Assert.Equal((CommandResult.Jumpseating, ListsResult.Jumpseating, ListsResult.Jumpseating), ((await start).Result, (await read).Result, await change));
        await a.Host.Command((_, _) => true);
        Assert.False(Window(a).Busy);
        // What it did is known by the reading that the end itself began.
        if (pressed) await a.Until("done");
        else Assert.Null(await a.View());
        await a.Read();
        Assert.Equal(ListsResult.Ok, await worker.SwitchAirlineAsync("902", "Sample Air"));
        Assert.Equal(CommandResult.Ok, (await worker.StartFlightAsync(new("vamsysOffline", "", ""))).Result);
    }

    /// <summary>A4-R1: a press asked for in the gap is no more than during one that is over: not written down, and its turn is not used.</summary>
    [Fact]
    public async Task A_press_asked_for_in_the_gap_is_refused_and_leaves_nothing_behind()
    {
        var limits = new ManualClock();
        await using var a = await Open(new(null, limits, _ => { }, OutsideLimits.Sites));
        await a.Begin();
        var told = Get<IJumpseatTold>(Running(Window(a)), "Told");
        using var held = await Held.Of(a.Host);
        var may = told.MayPressAsync();
        a.Windows.Single().Request.Hidden!();
        await held.Release();
        Assert.False(await may);
        await a.Host.Command((_, _) => true);
        Assert.Equal((0, "", false), (a.Submits, a.File, Window(a).Busy));
        Assert.Null(Plans(a.Host).Outside!.Until(OutsideSite.VamsysJumpseat));
        Assert.Null(await a.View());
    }

    /// <summary>A4-R2: pressed at the last airline, and the pilot's is another one by the time it ends.</summary>
    [Fact]
    public async Task The_end_of_a_jumpseat_at_another_airline_frees_the_site_too()
    {
        await using var a = await Open();
        a.Works = false;
        await a.Begin();
        await Pressed(a);
        await a.Host.Setup("airline", new { value = "other.example" });
        Assert.True(Window(a).Busy);
        a.Windows.Single().Request.Hidden!();
        await a.Host.Command((_, _) => true);
        Assert.False(Window(a).Busy);
        Assert.Null(await a.View());
    }

    /// <summary>A4-R2: the worker shuts down before its turn on the end.</summary>
    [Fact]
    public async Task Closing_wayPoint_in_the_gap_frees_it()
    {
        var a = await Open();
        await a.Begin();
        var window = Window(a);
        using var held = await Held.Of(a.Host);
        a.Windows.Single().Request.Hidden!();
        Assert.True(window.Busy);
        var closing = a.DisposeAsync().AsTask();
        // Freed by the closing itself: the channel stands for longer than is waited here.
        for (var until = DateTime.UtcNow + Limit / 3; window.Busy && DateTime.UtcNow < until; ) await Task.Delay(10);
        Assert.False(window.Busy);
        await held.Release();
        await closing.WaitAsync(Limit);
    }
}
