using System.Collections.Immutable;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;
using WayPoint.Tests.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

/// <summary>vAMSYS and VATSIM: the plan vAMSYS dispatched is filed only when it is the booking's, and what differs is said.</summary>
public sealed class FilingMatchTests
{
    private const string Id = "0123456789abcdef0123";
    private static readonly StartInfo Online = new(Tools.VamsysVatsim, "XEXA", "XEXB", At(0));
    private static readonly string[] Flow = [ProgramId.SimBrief, ProgramId.ActiveSky, ProgramId.Msfs2024, ProgramId.Gsx, ProgramId.Any2Gsx];
    /// <summary>Booked from the airline's list: the row names the flight, the picker the aircraft.</summary>
    private static readonly FlightPick Pick = new("X-EXMP", null, null, At(3600), new RowKey("XEXB", "XAMPLE101", "10:05"));

    /// <summary>The plan vAMSYS made for the booking, with the booked flight's airline and number.</summary>
    private static PlanSummary Dispatched(string number = "101") =>
        Plans.Read("vamsys.json", "vamsys-778899").Plan with { Airline = "XAMPLE", FlightNumber = number };

    private static PlanFlow Read(PlanSummary plan)
    {
        var flow = new PlanFlow(Id, Online, Flow, Pick, null, null, plugins: BuiltIns());
        flow.Read(new SimBriefRead.Got(plan, "{}"), At(40));
        flow.Skip(AskId.LoadAtOrigin, At(41));
        return flow;
    }

    [Fact]
    public void The_booked_flights_plan_passes_and_its_filing_carries_every_value_from_the_plan()
    {
        var plan = Dispatched();
        var flow = Read(plan);
        Assert.NotNull(flow.Plan);
        Assert.Null(flow.BookingDifference);
        Assert.True(flow.FilingChecksPass);
        // The VATSIM form is filled from the plan's own link: nothing comes from the pilot.
        var text = VatsimForm.Text(VatsimForm.Address(plan.FilingLink)!)!;
        var filed = FiledValues.From(text, plan).Fields;
        Assert.Equal(("XAMPLE1", "XTWN", "XEXA", "XEXB", "XEXC"), (filed["callsign"], filed["type"], filed["departure"], filed["destination"], filed["alternate"]));
        Assert.Equal(("N0420", "F250", "1003", "0035", "120"), (filed["speed"], filed["level"], filed["offBlock"], filed["eet"], filed["pob"]));
        Assert.Equal("SDE2FGIRWY", filed["equipment"]);
        Assert.Contains("RMK/INVENTED", filed["remarks"]);
    }

    [Theory]
    [InlineData("callsign")]
    [InlineData("registration")]
    public void A_plan_that_is_not_the_bookings_is_not_filed_and_what_differs_is_said(string what)
    {
        var plan = what switch
        {
            "callsign" => Dispatched("102"),
            _ => Dispatched() with { Registration = "X-OTHR" },
        };
        var flow = Read(plan);
        Assert.NotNull(flow.Plan);
        var differs = flow.BookingDifference!;
        Assert.False(flow.FilingChecksPass);
        Assert.Equal(what, differs.Field);
        Assert.False(differs.CantCompare);
        // The session stops the filing with the difference; the ask says it in one line.
        flow.Filing = new(FilingAt.ChecksDiffer, differs.Field, differs.Planned, differs.Booked);
        var line = flow.Asks().Single(a => a.Id == "submitFiling").Line;
        Assert.StartsWith("wayPoint did not file: the plan has ", line);
        Assert.Contains($", the booking {differs.Booked}.", line);
    }

    /// <summary>Within wayPoint's own limit its window can't open, so the pilot's own way is the button; after the press nothing files again.</summary>
    [Fact]
    public void Within_the_limit_the_filing_is_the_pilots()
    {
        AskView Filing(FilingAt at, bool pressed = false)
        {
            var flow = Read(Dispatched());
            (flow.Filing, flow.FilingPressed) = (new(at, Shown: "wayPoint has asked myVATSIM as often as it may for now. Try again at 08:54Z."), pressed);
            return flow.Asks().Single(x => x.Id == "submitFiling");
        }
        var limited = Filing(FilingAt.Limited);
        Assert.Equal(("stopped", "File it myself", true, false), (limited.Window, limited.Open, limited.CanRetry, limited.MayBeFiled));
        Assert.Equal("wayPoint did not file. wayPoint has asked myVATSIM as often as it may for now. Try again at 08:54Z. "
            + "Press File it myself to file it now, or Look at the form after that time.", limited.Line);
        var unknown = Filing(FilingAt.CantTell, pressed: true);
        Assert.Equal(("Look at myVATSIM", false, true), (unknown.Open, unknown.CanRetry, unknown.MayBeFiled));
    }

    [Fact]
    public void The_callsign_matches_by_the_ATC_callsign_too_and_what_cant_be_compared_does_not_block()
    {
        var byCallsign = Read(Plans.Read("vamsys.json", "vamsys-778899").Plan with { Callsign = "XAMPLE101", Airline = null, FlightNumber = null });
        Assert.Null(byCallsign.BookingDifference);
        var none = Read(Plans.Read("vamsys.json", "vamsys-778899").Plan with { Callsign = null, Airline = null, FlightNumber = null });
        Assert.Null(none.BookingDifference);
    }

    /// <summary>The fields of the invented myVATSIM page, as its script would read them: by name, the value.</summary>
    private static Dictionary<string, string?> FormOf(string html)
    {
        Dictionary<string, string?> fields = [];
        foreach (var (field, _, _) in FilingPageScript.Fields.Concat(FilingPageScript.More))
        {
            var input = FilingPageScript.Named.TryGetValue(field, out var name)
                ? System.Text.RegularExpressions.Regex.Match(html, $"<input id=\"{name}\" name=\"{name}\" value=\"([^\"]*)\">") : null;
            fields[field] = input is { Success: true } ? System.Net.WebUtility.HtmlDecode(input.Groups[1].Value) : null;
        }
        return fields;
    }

    [Theory]
    [InlineData("ok", "XAMPLE101", true)]
    [InlineData("ok", "XAMPLE102", false)]
    [InlineData("differs-speed", "XAMPLE101", false)]
    public async Task Booked_on_the_invented_vamsys_then_its_plan_then_the_invented_vatsim_form_filled_from_it(
        string filingMode, string bookedRow, bool presses)
    {
        // 1. The booking on the invented vAMSYS pages, for the row the pilot picked.
        string? number = null;
        await using var vamsys = new WayPoint.App.FakeBookingPages(Path.Combine(AppContext.BaseDirectory, "fixtures", "vamsys-page"), "ok",
            () => T0, (n, _) => number = n);
        using (var http = new HttpClient { BaseAddress = vamsys.Start() })
            (await http.PostAsync("/phoenix/flight-center/dispatch/12/" + bookedRow[6..], null)).Dispose();
        Assert.NotNull(number);

        // 2. The plan vAMSYS makes for it, as SimBrief gives it back.
        var simbrief = new FixtureSimBriefSource(Path.Combine(AppContext.BaseDirectory, "fixtures", "simbrief"), () => null,
            booked: () => (number!, T0.AddSeconds(30)), bookedFlight: () => vamsys.BookedFlight);
        var id = new SimBriefIdentity(SimBriefIdKind.Username, "example-pilot");
        var plan = Assert.IsType<SimBriefRead.Got>(await simbrief.ReadLatestAsync(id, default)).Plan;
        Assert.Equal("vamsys-" + number, plan.StaticId);

        // 3. The match check against the booking the pilot made from the list's first row.
        var flow = Read(plan);
        Assert.NotNull(flow.Plan);
        var matches = flow.BookingDifference is null;
        Assert.Equal(bookedRow == "XAMPLE101", matches);
        if (!matches)
        {
            Assert.Equal(("callsign", "XAMPLE101"), (flow.BookingDifference!.Field, flow.BookingDifference.Booked));
            Assert.False(presses);
            return;
        }

        // 4. The invented myVATSIM form opened with the plan's link, and the check before the press.
        var address = VatsimForm.Address(plan.FilingLink)!;
        var text = VatsimForm.Text(address)!;
        await using var vatsim = new WayPoint.App.FakeFilingPage(Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim-page"), filingMode, () => T0);
        using var page = new HttpClient { BaseAddress = vatsim.Start() };
        var form = FormOf(await page.GetStringAsync("/pilots/flightplan" + address.Query));
        Assert.Equal(("XAMPLE1", presses ? "420" : "100", "0035"), (form["callsign"], form["speed"], form["eet"]));
        var steps = new FilingSteps(address, text, filed: FiledValues.From(text, plan));
        FilingLook Look() => new(true, false, false, 1, 0, 1, 1, form.ToImmutableDictionary());
        steps.Look(Look(), address, 1, T0);
        var next = steps.Look(Look(), address, 1, T0.AddSeconds(11));
        if (presses)
        {
            var press = Assert.IsType<FilingNext.Press>(next);
            Assert.Equal("420", press.Values["speed"]);
        }
        else Assert.Equal((FilingAt.Differs, "cruise speed"), (steps.Step.At, steps.Step.Label));
    }
}
