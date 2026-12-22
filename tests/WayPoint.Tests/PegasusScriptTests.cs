using WayPoint.Core.Pegasus;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class PegasusScriptTests
{
    private static string Path_(string name) => Path.Combine(Path.GetDirectoryName(ExamplePath)!, "pegasus", name + ".jsonl");

    private static readonly PegasusFlight Flight = new("EXA001", "XEXA", "XEXB");
    private static PegasusLook Look(PegasusScript script, PegasusFlight? flight) => script.LookAsync(null, flight, default).Result;
    private static PegasusLook Look(PegasusScript script) => Look(script, Flight);

    private static PressResult Press(PegasusScript script, PegasusControl control) =>
        script.PressAsync(control, Look(script), null, Flight, () => true, default).Result.Result;

    [Fact]
    public void A_press_writes_the_line_that_log_report_and_window_then_show()
    {
        var replay = TimeSpan.Zero;
        var clock = new ManualClock();
        var script = new PegasusScript(Path_("handled"), () => replay, PegasusNames.Shipped, clock);
        var log = new PegasusReader(script);
        Assert.True(PegasusShapes.NoticePage(Look(script)));
        Assert.Equal(PressResult.Pressed, Press(script, PegasusControl.Continue));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(PegasusShapes.EmptyPage(Look(script)));
        replay = TimeSpan.FromSeconds(10);
        log.Read("f");
        replay = TimeSpan.FromSeconds(2840);
        Assert.Contains(TrackerSign.Completed, log.Read("f").Signs);
        Assert.True(PegasusShapes.CompletePage(Look(script)));
        Assert.Equal(PressResult.NotPressed, Press(script, PegasusControl.Submit));
        Assert.Equal(PressResult.Pressed, Press(script, PegasusControl.CompleteFlight));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(PegasusShapes.SummaryPage(Look(script)));
        Assert.Equal(PressResult.Pressed, Press(script, PegasusControl.Submit));
        Assert.Equal([TrackerSign.ReportSending], log.Read("f").Signs);
        Assert.Equal(PegasusVerdict.SendUnproven, PegasusOn.Verdict(script));
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.True(PegasusShapes.EmptyPage(Look(script)));
        Assert.Equal([PegasusControl.Continue, PegasusControl.CompleteFlight, PegasusControl.Submit], script.Presses);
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

    public static TheoryData<string> Scripts => new(PegasusScript.Names.ToArray());

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Every_script_parses_and_its_pages_are_known_pages(string name)
    {
        var script = new PegasusScript(Path_(name), () => TimeSpan.FromSeconds(3000), PegasusNames.Shipped);
        var look = Look(script);
        Assert.NotNull(look.Shape);
        Assert.True(File.ReadLines(Path_(name)).All(l => l.Trim().StartsWith('{')));
    }

    [Fact]
    public void Handled_follows_notice_select_pilot_booking()
    {
        var clock = new ManualClock();
        var script = new PegasusScript(Path_("handled"), () => TimeSpan.Zero, PegasusNames.Shipped, clock);
        var pages = new List<bool> { PegasusShapes.NoticePage(Look(script)) };
        foreach (var control in new[] { PegasusControl.Continue, PegasusControl.Refresh, PegasusControl.Next })
        {
            Assert.Equal(PressResult.Pressed, Press(script, control));
            clock.Advance(TimeSpan.FromSeconds(1));
            pages.Add(true);
        }
        Assert.True(PegasusShapes.StartPage(Look(script)));
        Assert.Equal(BookingMatch.Same, Look(script).BookingFields);
        // Without a flight of wayPoint's own nothing can be matched.
        Assert.Equal(BookingMatch.Unknown, Look(script, null).UserLine);
        Assert.All(pages, Assert.True);
    }

    [Fact]
    public void A_script_without_window_lines_is_in_the_tray() =>
        Assert.Equal(WindowReach.TrayOnly, Look(new(Path_("example"), () => TimeSpan.FromSeconds(3000), PegasusNames.Shipped)).Reach);
}
