using System.Text.Json;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;

using WayPoint.Tests.Plugins;

namespace WayPoint.Tests;

public class PlanPageScriptTests
{
    private const string Good = """{"ready":true,"signIn":false,"robot":false,"buttons":1,"origin":1.5,"fields":{"orig":"XEXA","dest":null}}""";

    [Fact]
    public void An_answer_is_read()
    {
        var look = SimBriefPlugged.Read(Good)!;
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
    public void A_wrong_shape_is_nothing(string json) => Assert.Null(SimBriefPlugged.Read(json));

    [Fact]
    public void The_robot_sign_is_read_and_a_missing_one_is_refused()
    {
        Assert.True(SimBriefPlugged.Read(Good.Replace("\"robot\":false", "\"robot\":true"))!.Robot);
        Assert.Null(SimBriefPlugged.Read(Good.Replace("\"robot\":false,", "")));
    }

    [Fact]
    public void Extra_names_are_dropped_and_long_values_cut_so_they_never_match()
    {
        var sent = new string('a', 60);
        var look = SimBriefPlugged.Read(JsonSerializer.Serialize(new
        {
            ready = true, signIn = false, robot = false, buttons = 0, origin = 1, fields = new { secret = "hunter2", orig = "A\nB", reg = sent },
        }))!;
        Assert.DoesNotContain("secret", look.Fields.Keys);
        Assert.Equal("AB", look.Fields["orig"]);
        Assert.Equal(40, look.Fields["reg"]!.Length);
        Assert.False(new PlanField("reg", "Reg", sent[..40], PlanningValue.Registration).Matches(look.Fields["reg"]!));
    }

    [Theory]
    [InlineData("""{"pressed":true}""", true)]
    [InlineData("""{"pressed":false}""", false)]
    [InlineData("""{"pressed":"true"}""", false)]
    [InlineData("null", false)]
    public async Task A_press_answer(string json, bool pressed)
    {
        var form = new SimBriefPlugged.Form { Says = json };
        IReadOnlyList<PlanField> sent = [new("orig", "From", "XEXA", PlanningValue.From), new("dest", "To", "XEXB", PlanningValue.To)];
        var said = await SimBriefPlugged.Making.MakeAsync(() => true, sent, sent.ToDictionary(f => f.Name, f => f.Sent), form, default);
        Assert.Equal(pressed, said.Is(out var state) && state == ActState.Done);
        Assert.Equal(PlanPageScript.Pressed(json), pressed);
        Assert.Equal(1, form.Pressed);
    }
}
