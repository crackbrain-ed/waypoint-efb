using System.Text.Json;
using WayPoint.Core.Plans;

namespace WayPoint.Tests;

public class PlanPageScriptTests
{
    private const string Good = """{"ready":true,"signIn":false,"robot":false,"buttons":1,"origin":1.5,"fields":{"orig":"XEXA","dest":null}}""";

    [Fact]
    public void An_answer_is_read()
    {
        var look = PlanPageScript.Parse(Good)!;
        Assert.Equal((true, false, 1, 1.5), (look.Ready, look.SignIn, look.Buttons, look.Origin));
        Assert.Equal("XEXA", look.Fields["orig"]);
        Assert.Null(look.Fields["dest"]);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"ready":"yes","signIn":false,"robot":false,"buttons":1,"origin":1,"fields":{}}""")]
    [InlineData("""{"ready":true,"signIn":false,"robot":false,"buttons":1.5,"origin":1,"fields":{}}""")]
    [InlineData("""{"ready":true,"signIn":false,"robot":false,"buttons":1,"origin":1}""")]
    [InlineData("""{"ready":true,"signIn":false,"robot":false,"buttons":1,"origin":1,"fields":{"orig":7}}""")]
    public void A_wrong_shape_is_nothing(string json) => Assert.Null(PlanPageScript.Parse(json));

    [Fact]
    public void The_robot_sign_is_read_and_a_missing_one_is_refused()
    {
        Assert.True(PlanPageScript.Parse(Good.Replace("\"robot\":false", "\"robot\":true"))!.Robot);
        Assert.Null(PlanPageScript.Parse(Good.Replace("\"robot\":false,", "")));
    }

    [Fact]
    public void Extra_names_are_dropped_and_long_values_cut_so_they_never_match()
    {
        var sent = new string('a', 60);
        var look = PlanPageScript.Parse(JsonSerializer.Serialize(new
        {
            ready = true, signIn = false, robot = false, buttons = 0, origin = 1, fields = new { secret = "hunter2", orig = "A\nB", reg = sent },
        }))!;
        Assert.DoesNotContain("secret", look.Fields.Keys);
        Assert.Equal("AB", look.Fields["orig"]);
        Assert.Equal(40, look.Fields["reg"]!.Length);
        Assert.False(new PlanField("reg", "Reg", sent[..40]).Matches(look.Fields["reg"]!));
    }

    [Theory]
    [InlineData("""{"pressed":true}""", true)]
    [InlineData("""{"pressed":false}""", false)]
    [InlineData("""{"pressed":"true"}""", false)]
    [InlineData("null", false)]
    public void A_press_answer(string json, bool pressed) => Assert.Equal(pressed, PlanPageScript.Pressed(json));
}
