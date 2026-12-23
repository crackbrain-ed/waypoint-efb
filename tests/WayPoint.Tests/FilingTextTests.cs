using WayPoint.Tests.Plugins;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;

namespace WayPoint.Tests;

public sealed class FilingTextTests
{
    private const string Whole =
        "(FPL-XAMPLE1-IS\n-XTWN/M-SDE2FGIRWY/S\n-XEXA1003\n-N0420F250 XAMPL1A XAAAB DCT XAAAC XAMPL2B\n-XEXB0035 XEXC XEXD\n-PBN/A1B1 REG/XX-EXA RMK/TCAS - INVENTED)";

    private static Uri Link(string fpl) => new("https://my.vatsim.net/pilots/flightplan?raw=" + Uri.EscapeDataString(fpl).Replace("%20", "+"));

    private static PlanSummary Plan() => new(
        "1", null, DateTimeOffset.Parse("2026-01-10T10:00:30Z"), false, new("XEXA", null, null), new("XEXB", null, null),
        "XEXC", "XAMPLE1", "XTWN", "XX-EXA", 25000,
        new(DateTimeOffset.Parse("2026-01-10T10:03:00Z"), null, null, null, null, null) { SchedOut = DateTimeOffset.Parse("2026-01-10T10:05:00Z") },
        new(null, null, null), 120, [])
    {
        Route = "XAMPL1A XAAAB DCT XAAAC XAMPL2B",
    };

    [Fact]
    public void A_whole_flight_plan_is_read_and_hyphens_in_field_18_do_no_harm()
    {
        var text = VatsimForm.Text(Link(Whole));
        Assert.Equal(new FilingText("XAMPLE1", "XTWN", "XEXA", "1003", "F250", "XAMPL1A XAAAB DCT XAAAC XAMPL2B", "XEXB", "XEXC")
        {
            Rules = "IS", Equipment = "SDE2FGIRWY", Transponder = "S", Speed = "N0420", Eet = "0035",
            Remarks = "PBN/A1B1 REG/XX-EXA RMK/TCAS - INVENTED",
        }, text);
    }

    [Fact]
    public void Parses_equipment_transponder_speed_eet_remarks()
    {
        var text = VatsimForm.Text(Link(Whole))!;
        Assert.Equal(("SDE2FGIRWY", "S", "N0420", "0035"), (text.Equipment, text.Transponder, text.Speed, text.Eet));
    }

    [Fact]
    public void Remarks_optional() =>
        Assert.Null(VatsimForm.Text(Link(Whole[..Whole.IndexOf("\n-PBN", StringComparison.Ordinal)] + ")"))!.Remarks);

    [Fact]
    public void Endurance_is_the_links_fuel_time()
    {
        Assert.Equal("0215", VatsimForm.Text(new(Link(Whole) + "&fuel_time=0215"))!.Endurance);
        Assert.Null(VatsimForm.Text(new(Link(Whole) + "&fuel_time=abc"))!.Endurance);
    }

    [Fact]
    public void No_alternate_is_null() =>
        Assert.Null(VatsimForm.Text(Link(Whole.Replace(" XEXC XEXD", "")))!.Alternate);

    [Theory]
    [InlineData("invented")]
    [InlineData("(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 DCT)")]
    [InlineData("(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA10\n-N0420F250 DCT\n-XEXB0035\n-0)")]
    [InlineData("(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-F250 DCT\n-XEXB0035\n-0)")]
    [InlineData("(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250\n-XEXB0035\n-0)")]
    [InlineData("(FPL--IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 DCT\n-XEXB0035\n-0)")]
    public void Anything_missing_or_malformed_is_null(string fpl) => Assert.Null(VatsimForm.Text(Link(fpl)));

    [Fact]
    public void Two_raw_values_or_none_are_null()
    {
        Assert.Null(VatsimForm.Text(new Uri(Link(Whole) + "&raw=x")));
        Assert.Null(VatsimForm.Text(new Uri("https://my.vatsim.net/pilots/flightplan")));
    }

    [Theory]
    [InlineData("matching")]
    [InlineData("matching-seconds")]
    [InlineData("differs")]
    [InlineData("older")]
    [InlineData("made-again")]
    [InlineData("vamsys")]
    public void Every_example_plan_carries_a_text_that_agrees_with_it(string name)
    {
        var plan = WayPoint.Tests.Plugins.SimBriefPlugged.Plan(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "fixtures", "simbrief", name + ".json")).Replace("{static_id}", "x"));
        var text = VatsimForm.Text(VatsimForm.Address(plan.FilingLink)!)!;
        Assert.Null(FilingText.AgainstPlan(text, plan));
    }

    private static FilingText Good => VatsimForm.Text(Link(Whole))!;

    [Fact]
    public void A_text_that_agrees_with_the_plan_is_nothing_to_say()
    {
        Assert.Null(FilingText.AgainstPlan(Good, Plan()));
        Assert.Null(FilingText.AgainstPlan(Good with { OffBlock = "1005" }, Plan()));
        // Seconds dropped or rounded.
        var seconds = Plan() with { Times = new(DateTimeOffset.Parse("2026-01-10T10:02:40Z"), null, null, null, null, null) };
        Assert.Null(FilingText.AgainstPlan(Good with { OffBlock = "1002" }, seconds));
        Assert.Null(FilingText.AgainstPlan(Good, seconds));
    }

    [Theory]
    [InlineData("departure", "departure")]
    [InlineData("arrival", "arrival")]
    [InlineData("alternate", "alternate")]
    [InlineData("level", "level")]
    [InlineData("aircraft", "aircraft")]
    [InlineData("route", "route")]
    [InlineData("callsign", "callsign")]
    [InlineData("offBlock", "off block")]
    public void Each_field_different_from_the_plan_is_named(string field, string named)
    {
        var text = field switch
        {
            "departure" => Good with { Departure = "XEXD" },
            "arrival" => Good with { Destination = "XEXD" },
            "alternate" => Good with { Alternate = null },
            "level" => Good with { Level = "F350" },
            "aircraft" => Good with { Type = "XONE" },
            "route" => Good with { Route = "XAAAB XAAAF" },
            "callsign" => Good with { Callsign = "XAMPLE2" },
            _ => Good with { OffBlock = "1004" },
        };
        var difference = FilingText.AgainstPlan(text, Plan())!;
        Assert.Equal(named, difference.Field);
        Assert.NotEqual("", difference.Filed);
        Assert.NotEqual("", difference.Planned);
        Assert.False(difference.CantCompare);
    }

    [Fact]
    public void A_text_without_an_alternate_tells_that_there_is_none()
    {
        Assert.Null(FilingText.AgainstPlan(Good with { Alternate = null }, Plan() with { Alternate = "" }));
        Assert.Equal(new("alternate", "XEXC", "no alternate"), FilingText.AgainstPlan(Good, Plan() with { Alternate = "" }));
        // The plan that says nothing of one is not said to differ.
        Assert.Equal(new("alternate", "XEXC", "nothing", CantCompare: true), FilingText.AgainstPlan(Good, Plan() with { Alternate = null }));
        Assert.Equal(new("alternate", "no alternate", "nothing", CantCompare: true), FilingText.AgainstPlan(Good with { Alternate = null }, Plan() with { Alternate = null }));
    }

    [Fact]
    public void A_route_that_cannot_be_compared_stops_without_saying_differs()
    {
        var difference = FilingText.AgainstPlan(Good with { Route = "DCT" }, Plan() with { Route = null })!;
        Assert.True(difference.CantCompare);
        Assert.Equal("route", difference.Field);
    }
}
