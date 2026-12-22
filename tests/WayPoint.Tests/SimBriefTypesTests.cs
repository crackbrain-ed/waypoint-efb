using WayPoint.Tests.Plugins;
using WayPoint.Core.Aircraft;

namespace WayPoint.Tests;

public sealed class SimBriefTypesTests
{
    private readonly AircraftTypes _types = Plugins.SimBriefPlugged.Types;

    [Theory]
    [InlineData("XTW_2X", "A319", "A319")]
    [InlineData("ANY_OTHER", "XXX, b738 ,YYY", "B738")]
    [InlineData("XTW_2X", "DH8D", "DH8D")]
    public void The_one_tag_that_is_a_type_gives_the_code_whatever_the_add_on(string folder, string tags, string expected) =>
        Assert.Equal(expected, _types.CodeFor(new(folder, tags, null)));

    [Theory]
    [InlineData("A319,A320")]
    [InlineData("X1")]
    [InlineData(null)]
    public void Two_type_tags_or_none_give_nothing(string? tags) => Assert.Null(_types.CodeFor(new("XTW_2X", tags, null)));

    [Fact]
    public void A_valid_designator_comes_first_and_a_bad_one_is_ignored()
    {
        Assert.Equal("XTWN", _types.CodeFor(new("XTW_2X", "A320", "xtwn")));
        Assert.Equal("A320", _types.CodeFor(new("XTW_2X", "A320", "TOO LONG")));
    }

    [Fact]
    public void Every_code_offered_has_the_shape_of_a_type_and_is_there_once()
    {
        Assert.True(_types.Codes.Count > 200);
        Assert.All(_types.Codes, c => Assert.Equal(c, FlightPick.ParseType(c)));
        Assert.Equal(_types.Codes.Distinct().Count(), _types.Codes.Count);
    }
}
