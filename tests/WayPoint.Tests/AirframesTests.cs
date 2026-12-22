using WayPoint.Core.Plans;

namespace WayPoint.Tests;

/// <summary>The pilot's saved SimBrief airframes, as the type list of the planning page names them.</summary>
public sealed class AirframesTests
{
    private static readonly string[] Types = ["B738", "DH8D", "E190"];

    [Theory]
    [InlineData("X-EXMP B738 (winglets)", "X-EXMP", "B738")]
    [InlineData("b738 - x-exmp", "X-EXMP", "B738")]
    [InlineData("My airframe", null, null)]
    // Two of a kind, and which one is meant can't be told.
    [InlineData("X-EXMP X-EXMQ B738 E190", null, null)]
    // No hyphen: not told apart from any other word.
    [InlineData("N1234X DH8D", null, "DH8D")]
    public void A_registration_and_a_type_are_read_only_when_one_token_says_them(string text, string? registration, string? type)
    {
        var airframe = Airframes.Parse("1000_2000", text, Types)!;
        Assert.Equal((text.Trim(), registration, type), (airframe.Name, airframe.Registration, airframe.AircraftType));
    }

    [Theory]
    [InlineData("B738", "Boeing 737-800")]
    [InlineData("", "Pick a type")]
    [InlineData("1000&x=1", "X-EXMP")]
    [InlineData("1000_2000", "  ")]
    public void A_plain_type_and_an_odd_option_are_no_airframe(string value, string text) =>
        Assert.Null(Airframes.Parse(value, text, Types));

    [Fact]
    public void A_look_gives_the_options_cut_and_a_wrong_shape_is_no_look()
    {
        const string start = """{"ready":true,"signIn":false,"robot":false,"buttons":1,"origin":1,"fields":{}""";
        var look = Plugins.SimBriefPlugged.Read(start + $$""","airframes":[{"value":"1000_2000","text":"{{new string('a', 90)}}"}]}""")!;
        Assert.Equal(60, Assert.Single(look.Airframes).Text.Length);
        Assert.Empty(Plugins.SimBriefPlugged.Read(start + "}")!.Airframes);
        Assert.Null(Plugins.SimBriefPlugged.Read(start + ""","airframes":[{"value":1}]}"""));
        Assert.Null(Plugins.SimBriefPlugged.Read(start + ""","airframes":"none"}"""));
    }
}
