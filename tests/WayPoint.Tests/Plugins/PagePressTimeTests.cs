using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>Each press on an open page waits inside the plugin's call for what the page says to it. A slow page is not the plugin's failure; a plugin that never comes back is.</summary>
public sealed class PagePressTimeTests
{
    /// <summary>A form whose page takes its time.</summary>
    private sealed class SlowForm(Task page, TaskCompletionSource began) : IOpenForm
    {
        public async Task<Answer<string>> PressAsync(CancellationToken ct)
        {
            began.TrySetResult();
            await page.WaitAsync(ct);
            return Answer.Of("""{"done":true}""");
        }
    }

    private static readonly string[] Shown = ["callsign", "type", "departure", "destination", "alternate", "level", "offBlock", "route"];

    private readonly TaskCompletionSource _began = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private (Task Call, IEnumerable<string> Log) Press(string which, Task page, ManualClock clock)
    {
        if (which == "file")
        {
            var (registry, log) = TestPlugin.Started([new FilingPluginTests.Files("one")], clock: clock);
            return (NetworkFiling.Of(registry, "one")!.FileAsync(() => true, Shown.ToDictionary(s => s, _ => "X"), new SlowForm(page, _began), default), log);
        }
        if (which == "makePlan")
        {
            var (registry, log) = TestPlugin.Started([new PlanningPluginTests.Makes("one")], clock: clock);
            PlanField[] sent = [new("orig", "From", "XEXA", PlanningValue.From), new("dest", "To", "XEXB", PlanningValue.To)];
            return (PlanMaking.Of(registry, "one")!.MakeAsync(() => true, sent, sent.ToDictionary(f => f.Name, f => f.Sent), new SlowForm(page, _began), default), log);
        }
        var airline = new PressingAirline { Does = (_, ct) => new PressingAirline().Press(new SlowForm(page, _began), ct) };
        var source = airline.At(BookingSite.For(AirlineSite.Parse("airline.example")!), clock: clock)!;
        BookingLook look = new(true, 1, "/dispatch/1/2", false, false, false, [], 0, false, "XEXA", "XEXB", "X-EXMP", 0, null, "11:00", "time", ["UTC"], "Offline", true, true, 1, []);
        OnePress form = new(new object(), clock, () => true, () => true, () => Task.FromResult<PageAnswer?>(null));
        Assert.True(form.Yes(true));
        var call = which == "jumpseat" ? source.JumpseatAsync(() => true, "XEXA", form, default) : which == "switch" ? source.SwitchAsync(() => true, "Sample Air", form, default)
            : source.BookAsync(() => true, new("XEXA", "XEXB", "X-EXMP", null, Support.At(3600), "Offline"), look, form, default);
        return (call, airline.Log);
    }

    public static TheoryData<string> Presses => ["book", "jumpseat", "switch", "file", "makePlan"];

    [Theory]
    [MemberData(nameof(Presses))]
    public async Task A_page_that_answers_late_is_not_the_plugin_s_failure(string which)
    {
        var page = new TaskCompletionSource();
        var clock = new ManualClock();
        var (call, log) = Press(which, page.Task, clock);
        for (var i = 0; i < 2000 && clock.TimersCreated == 0; i++) await Task.Delay(1);
        // The page may take 10 s, and the plugin has a little of its own before and after it.
        clock.Advance(TimeSpan.FromSeconds(12));
        await Task.Delay(50);
        Assert.False(call.IsCompleted);
        page.SetResult();
        await call.WaitAsync(Support.Hung);
        Assert.Empty(log);
    }

    [Theory]
    [MemberData(nameof(Presses))]
    public async Task A_plugin_that_never_comes_back_is_given_up_and_counted(string which)
    {
        var clock = new ManualClock();
        var (call, log) = Press(which, new TaskCompletionSource().Task, clock);
        for (var i = 0; i < 2000 && clock.TimersCreated == 0; i++) await Task.Delay(1);
        await _began.Task.WaitAsync(Support.Hung);
        clock.Advance(TimeSpan.FromSeconds(10) + PluginOutside.Limit);
        await call.WaitAsync(Support.Hung);
        Assert.Contains("no answer in time", Assert.Single(log));
    }
}
