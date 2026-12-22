using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class PegasusScriptTests
{
    private static string Path_(string name) => Path.Combine(Path.GetDirectoryName(ExamplePath)!, "pegasus", name + ".jsonl");

    private static readonly TrackedFlight Flight = new("EXA001", "XEXA", "XEXB");
    private static TrackerLook Look(ScriptedTracker script, TrackedFlight? flight) => script.LookAsync(null, flight, default).Result;
    private static TrackerLook Look(ScriptedTracker script) => Look(script, Flight);

    private static PressResult Press(ScriptedTracker script, TrackerStep step) =>
        script.PressAsync(step, Look(script), null, Flight, () => true, default).Result.Result;

    [Fact]
    public void A_press_writes_the_line_that_log_report_and_window_then_show()
    {
        var replay = TimeSpan.Zero;
        var clock = new ManualClock();
        var script = new ScriptedTracker(Path_("handled"), () => replay, clock);
        var log = new PegasusReader(script);
        Assert.True(Look(script).Step == TrackerStep.Continue);
        Assert.Equal(PressResult.Pressed, Press(script, TrackerStep.Continue));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(TrackerHandling.NothingLeft(Look(script)));
        replay = TimeSpan.FromSeconds(10);
        log.Read("f");
        replay = TimeSpan.FromSeconds(2840);
        Assert.Contains(TrackerSign.Completed, log.Read("f").Signs);
        Assert.True(Look(script) is { Completes: true } done && done.Button(TrackerStep.Complete) == ControlState.Enabled);
        Assert.Equal(PressResult.NotPressed, Press(script, TrackerStep.Submit));
        Assert.Equal(PressResult.Pressed, Press(script, TrackerStep.Complete));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(Look(script).ReportReady);
        Assert.Equal(PressResult.Pressed, Press(script, TrackerStep.Submit));
        Assert.Equal([TrackerSign.ReportSending], log.Read("f").Signs);
        Assert.Equal(PegasusVerdict.SendUnproven, PegasusOn.Verdict(script));
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.True(TrackerHandling.NothingLeft(Look(script)));
        Assert.Equal([TrackerStep.Continue, TrackerStep.Complete, TrackerStep.Submit], script.Presses);
    }

    [Fact]
    public void The_fixture_readers_take_no_line_that_a_press_writes()
    {
        var now = TimeSpan.Zero;
        var log = new PegasusReader(new FixtureProgramLog(Path_("handled"), () => now));
        log.Read("f");
        now = TimeSpan.FromSeconds(5000);
        Assert.DoesNotContain(TrackerSign.ReportSending, log.Read("f").Signs);
        // The fixture has no tracking line any more (a press writes it), so the report is not told; above all it is not "sent".
        Assert.NotEqual(PegasusVerdict.SendUnproven, PegasusOn.Verdict(new FixtureProgramLog(Path_("handled"), () => now)));
    }

    public static TheoryData<string> Scripts => new(ScriptedTracker.Names.ToArray());

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Every_script_parses_and_its_pages_are_known_pages(string name)
    {
        var script = new ScriptedTracker(Path_(name), () => TimeSpan.FromSeconds(3000));
        var look = Look(script);
        Assert.NotNull(look.Shape);
        // Its line in the log is one the core lets through.
        Assert.True(LookWords.Are(look.Words), look.Words);
        Assert.True(File.ReadLines(Path_(name)).All(l => l.Trim().StartsWith('{')));
    }

    [Fact]
    public void Handled_follows_notice_select_pilot_booking()
    {
        var clock = new ManualClock();
        var script = new ScriptedTracker(Path_("handled"), () => TimeSpan.Zero, clock);
        var pages = new List<bool> { Look(script).Step == TrackerStep.Continue };
        foreach (var control in new[] { TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next })
        {
            Assert.Equal(PressResult.Pressed, Press(script, control));
            clock.Advance(TimeSpan.FromSeconds(1));
            pages.Add(true);
        }
        Assert.True(Look(script).Step == TrackerStep.Start);
        Assert.Equal(FlightMatch.Same, Look(script).Booking);
        // Without a flight of wayPoint's own nothing can be matched.
        Assert.Equal(FlightMatch.Unknown, Look(script, null).Line);
        Assert.All(pages, Assert.True);
    }

    [Fact]
    public void A_script_without_window_lines_is_in_the_tray() =>
        Assert.Equal(WindowReach.TrayOnly, Look(new(Path_("example"), () => TimeSpan.FromSeconds(3000))).Reach);
}
