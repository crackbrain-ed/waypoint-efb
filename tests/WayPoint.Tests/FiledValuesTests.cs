using WayPoint.Core.Network;
using WayPoint.Core.Plans;

namespace WayPoint.Tests;

public sealed class FiledValuesTests
{
    private const string Fpl = "(FPL-XAMPLE1-IS\n-XTWN/M-SDE2FGIRWY/S\n-XEXA1003\n-N0420F250 DCT\n-XEXB0035 XEXC\n-RMK/INVENTED)";

    private static FilingText Text(string extra = "") =>
        FilingText.Parse(new("https://my.vatsim.net/pilots/flightplan?raw=" + Uri.EscapeDataString(Fpl) + extra))!;

    [Theory]
    [InlineData("PBN/A1B1 SEL/ABCD RMK/TCAS", "ABCD")]
    [InlineData("SEL/ABCD", "ABCD")]
    [InlineData("SEL/ABC RMK/TCAS", null)]
    [InlineData("SEL/ABCDE", null)]
    [InlineData("RMK/NOSEL", null)]
    [InlineData(null, null)]
    public void The_SELCAL_comes_from_the_filed_remarks(string? remarks, string? code) =>
        Assert.Equal(code, (Text() with { Remarks = remarks }).Selcal);

    private static PlanSummary Plan(double? endurance = null, int? pax = 120) => new(
        "1", null, DateTimeOffset.Parse("2026-01-10T10:00:00Z"), false, new("XEXA", null, null), new("XEXB", null, null), null,
        "XAMPLE1", "XTWN", "X-EXMP", null, new(null, null, null, null, null, null) { EnduranceSeconds = endurance }, new(null, null, null), pax, []);

    [Fact]
    public void Endurance_from_link_fuel_time() =>
        Assert.Equal("0215", FiledValues.From(Text("&fuel_time=0215"), Plan(3600)).Fields["endurance"]);

    [Fact]
    public void Endurance_falls_back_to_plan_times() =>
        Assert.Equal("0230", FiledValues.From(Text(), Plan(9000)).Fields["endurance"]);

    [Fact]
    public void Pob_from_pax_count() => Assert.Equal("120", FiledValues.From(Text(), Plan()).Fields["pob"]);

    [Fact]
    public void Missing_endurance_is_null()
    {
        var fields = FiledValues.From(Text(), Plan(pax: null)).Fields;
        Assert.Null(fields["endurance"]);
        Assert.Null(fields["pob"]);
    }
}
