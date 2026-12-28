using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>
/// Every line of the plan, booking and filing asks that names a press, and every button they name. The page takes the name of the
/// button under a line out of it: its test goes over this list (<c>dispatchRun.test.ts</c>), so a new sentence is looked at there too.
/// </summary>
public sealed class PinnedAskPressesTests
{
    private const string Limit = "The site was opened too often. wayPoint may open it again at 10:20Z.";

    private static PlanAnswer.Got TooOld => AirlinePlanTests.Older() is var got ? got with { Plan = got.Plan with { MadeAt = At(-3600 * 14) } } : null!;
    private readonly SortedSet<string> _lines = new(StringComparer.Ordinal), _buttons = new(StringComparer.Ordinal);

    private void Hold(PlanFlow flow, AskId id)
    {
        if (flow.Asks().SingleOrDefault(a => a.Id == AskIds.Shown(id)) is not { } ask) return;
        if (ask.Line.Contains("Press ")) _lines.Add(ask.Line);
        if (ask.Open is { } open) _buttons.Add(open);
    }

    /// <summary>The pilot's press of "it is made", at each of its ends: not pressed, on its way, an older plan, one that is too old, none.</summary>
    private void Reads(Func<PlanFlow> made)
    {
        foreach (var end in new Action<PlanFlow>[]
        {
            _ => { }, f => f.Checking(), f => f.Read(AirlinePlanTests.Older(), At(5)), f => f.Read(TooOld, At(5)), f => f.Read(new PlanAnswer.NotFound(), At(5)), f => f.Read(new PlanAnswer.UnknownPilot(), At(5)),
        })
            foreach (var off in new[] { false, true })
            {
                var flow = made();
                end(flow);
                flow.PlannerOff = off;
                Hold(flow, AskId.MakePlan);
            }
    }

    private void Making()
    {
        MakingStep?[] steps = [null, .. Enum.GetValues<MakingAt>().Select(at => new MakingStep(at, at == MakingAt.Limited ? null : "To", "XEXB", at == MakingAt.Limited ? Limit : "XEXC"))];
        foreach (var step in steps)
            foreach (var press in new[] { "none", "this run", "in the file", "given back" })
                Reads(() =>
                {
                    var flow = new PlanFlow("f1", new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), [], plugins: SimBriefPlugged.Quiet) { OpensWindow = true, GivenBack = press == "given back" };
                    if (press == "in the file") flow.Restore(null, [new EventRow(1, At(1), EventKind.PlanPressed, "{}", 0)]);
                    else if (press != "none") flow.Press(At(1));
                    flow.PageOpened();
                    flow.Making = step;
                    return flow;
                });
    }

    private void Booking()
    {
        BookingStep Of(BookingAt at) => new(at, "Network", "Offline", at == BookingAt.Limited ? Limit : at == BookingAt.Refused ? "This aircraft is in maintenance." : "VATSIM");
        BookingStep?[] steps = [null, .. Enum.GetValues<BookingAt>().Select(Of), Of(BookingAt.NotPressed) with { NoPart = true }, Of(BookingAt.NoRuntime) with { NoPart = true },
            Of(BookingAt.CantTell) with { Looked = true }, Of(BookingAt.CantTell) with { InBrowser = true }];
        BookingPress earlier = new("vamsys", "example.test", "XEXC", "XEXD", At(-9000));
        foreach (var step in steps)
            foreach (var mine in new[] { true, false })
                foreach (var (pressed, before, note, said) in new[] { (false, null, PressNote.Read, false), (false, null, PressNote.Read, true), (true, null, PressNote.Read, false), (true, earlier, PressNote.Read, false), (true, null, PressNote.CantOpen, false), (true, null, PressNote.CantRead, false) })
                    Reads(() => new("f1", new(Tools.VamsysOffline, "XEXA", "XEXB", At(0)), [], plugins: SimBriefPlugged.Quiet)
                    {
                        BooksInWindow = mine, Booking = step, BookPressed = pressed, EarlierPress = before, PressNote = note, PilotBooked = said,
                    });
    }

    private void Filing()
    {
        FilingStep?[] steps = [null, .. Enum.GetValues<FilingAt>().Select(at => new FilingStep(at, "route", "XAAAB", at == FilingAt.Limited ? Limit : "XAAAC")), new(FilingAt.TextDiffers, "?route", "XAAAB", "XAAAC"), new(FilingAt.ChecksDiffer)];
        foreach (var scenario in new[] { Tools.SimBriefVatsim, Tools.VamsysVatsim })
            foreach (var step in steps)
                foreach (var pressed in new[] { false, true })
                {
                    var flow = new PlanFlow("f1", new(scenario, "XEXA", "XEXB", At(0)), [], plugins: BuiltIns());
                    flow.Read(Plans.Read("matching.json", scenario == Tools.SimBriefVatsim ? SimBriefAddress.StaticId("f1") : "vamsys-900001"), At(40));
                    Assert.Contains(flow.Asks(), a => a.Id == "submitFiling");
                    (flow.Filing, flow.FilingPressed) = (step, pressed);
                    Hold(flow, AskId.SubmitFiling);
                }
    }

    [Fact]
    public void Every_line_that_names_a_press_and_every_button()
    {
        Making();
        Booking();
        Filing();
        PinnedFile.Check("ask-presses", new JsonObject
        {
            ["lines"] = new JsonArray(_lines.Select(l => (JsonNode)l).ToArray()), ["buttons"] = new JsonArray(_buttons.Select(b => (JsonNode)b).ToArray()),
        });
    }
}
