using WayPoint.Core.Sim;

namespace WayPoint.Tests;

public class AircraftTextTests
{
    [Theory]
    [InlineData("ATCCOM.AC_MODEL_XTWN.0.text", "XTWN")]
    [InlineData("atccom.ac_model_XTWN.0.TEXT", "XTWN")]
    [InlineData(" XTWN ", "XTWN")]
    [InlineData("B7", "B7")]
    [InlineData("A320", "A320")]
    public void A_model_gives_a_type(string model, string expected) =>
        Assert.Equal((expected, null), AircraftText.AircraftType(model));

    [Theory]
    [InlineData("A-320 CFM SL")]
    [InlineData("A")]
    [InlineData("ABCDE")]
    [InlineData("3XYZ")]
    [InlineData("xtwn")]
    [InlineData("ATCCOM.AC_MODEL_xtwn.0.text")]
    [InlineData("Airliner")]
    public void A_text_that_is_not_a_type_is_refused(string model) =>
        Assert.Equal((null, AircraftText.NotUsable), AircraftText.AircraftType(model));

    [Fact]
    public void Not_read_and_empty_are_told_apart()
    {
        Assert.Equal((null, AircraftText.NotRead), AircraftText.AircraftType(null));
        Assert.Equal((null, AircraftText.Empty), AircraftText.Registration(""));
        Assert.Equal((null, AircraftText.Empty), AircraftText.Registration("   "));
        Assert.Equal(("X-EXMP", null), AircraftText.Registration(" X-EXMP "));
    }

    [Theory]
    [InlineData("XMP", "XMP", null)]
    [InlineData("Example Airways", null, "notUsable")]
    [InlineData("xmp", null, "notUsable")]
    [InlineData("XMPL", null, "notUsable")]
    public void The_airline_is_three_capitals(string text, string? value, string? reason) =>
        Assert.Equal((value, reason), AircraftText.AirlineCode(text));

    [Theory]
    [InlineData("1", "1", null)]
    [InlineData("1234", "1234", null)]
    [InlineData("12345", null, "notUsable")]
    [InlineData("12A", null, "notUsable")]
    public void The_number_is_one_to_four_digits(string text, string? value, string? reason) =>
        Assert.Equal((value, reason), AircraftText.Number(text));
}
