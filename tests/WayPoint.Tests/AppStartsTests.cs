using WayPoint.Core.Apps;

namespace WayPoint.Tests;

/// <summary>The apps that start with wayPoint, and what is told of every app's start: no clock and no IO.</summary>
public sealed class AppStartsTests
{
    private readonly AppStarts _starts = new();
    private readonly List<PilotApp> _apps = [];

    private PilotApp Add(string id, AppMoment moment = AppMoment.WithWayPoint)
    {
        var app = new PilotApp(id, id, $@"C:\Invented\{id}.exe", "hash", true, moment, false);
        _apps.Add(app);
        return app;
    }

    private IReadOnlyList<string> Step(params string[] leaving) => _starts.Step(_apps, leaving.ToHashSet());

    [Fact]
    public void With_wayPoint_fires_once_and_not_for_one_switched_on_later()
    {
        Add("a");
        _starts.WayPointStarted();
        Assert.Equal(["a"], Step());
        _starts.Answered("a", AppStartResult.Started, null, new(1, 1, "a"));
        Add("b");
        Assert.Empty(Step());
    }

    [Fact]
    public void An_app_of_a_flight_is_never_started_here()
    {
        Add("a", AppMoment.OnStart);
        _starts.WayPointStarted();
        Assert.Empty(Step());
    }

    [Fact]
    public void One_on_its_way_out_waits_and_one_switched_off_is_not_started()
    {
        Add("a");
        var b = Add("b");
        _starts.WayPointStarted();
        Assert.Empty(Step("a", "b"));
        _apps[1] = b with { On = false };
        Assert.Equal(["a"], Step());
        Assert.Empty(Step());
    }

    [Fact]
    public void One_notice_per_app_and_switching_it_off_removes_it()
    {
        var app = Add("a");
        _starts.Answered("a", AppStartResult.Refused, null, null);
        _starts.Answered("a", AppStartResult.NeedsAdmin, null, null);
        Assert.Equal("needsAdmin", Assert.Single(_starts.Notices).Why);
        _apps[0] = app with { On = false };
        _starts.Keep(_apps, null);
        Assert.Empty(_starts.Notices);
    }

    [Fact]
    public void A_question_for_a_flight_goes_with_the_flight()
    {
        Add("a");
        Add("b");
        _starts.Answered("a", AppStartResult.Changed, "new", null, "one");
        _starts.Answered("b", AppStartResult.Changed, "new", null);
        _starts.Keep(_apps, "one");
        Assert.Equal(2, _starts.Notices.Count);
        _starts.Keep(_apps, "two");
        Assert.Equal("b", Assert.Single(_starts.Notices).Id);
    }

    [Fact]
    public void Answers_to_a_notice()
    {
        Add("a");
        _starts.Answered("a", AppStartResult.Changed, "new", null);
        var key = Assert.Single(_starts.Notices).Key;
        Assert.True(_starts.Answer("other", true).Over);
        Assert.Equal(new AppAnswer(false, "a", "new"), _starts.Answer(key, true));
        Assert.True(_starts.Answer(key, true).Over);
        _starts.Answered("a", AppStartResult.Changed, "newer", null);
        Assert.Equal(new AppAnswer(false, "a"), _starts.Answer(Assert.Single(_starts.Notices).Key, false));
        Assert.Empty(_starts.Notices);
    }

    [Fact]
    public void A_prompt_that_was_not_accepted_may_be_tried_again_and_never_twice_at_once()
    {
        Add("a");
        _starts.Answered("a", AppStartResult.NeedsAdmin, null, null, "one");
        var key = Assert.Single(_starts.Notices).Key;
        // The flight's own run is at it already: no second start beside it, and the notice stays until that is answered.
        _starts.Attempting("a");
        Assert.True(_starts.Answer(key, true).Over);
        _starts.Answered("a", AppStartResult.NeedsAdmin, null, null, "one");
        key = Assert.Single(_starts.Notices).Key;
        Assert.Equal(new AppAnswer(false, "a", null, "one", true), _starts.Answer(key, true));
        Assert.Empty(_starts.Notices);
        Assert.True(_starts.Answer(key, true).Over);
        // Not accepted once more: it may be tried again, or left.
        _starts.Answered("a", AppStartResult.NeedsAdmin, null, null, "one");
        Assert.False(_starts.Answer(Assert.Single(_starts.Notices).Key, false).Again);
        Assert.Empty(_starts.Notices);
    }

    [Theory]
    [InlineData(AppStartResult.Missing)]
    [InlineData(AppStartResult.Refused)]
    [InlineData(AppStartResult.CantTell)]
    [InlineData(AppStartResult.BadOptions)]
    public void No_other_failed_start_is_tried_again(AppStartResult result)
    {
        Add("a");
        _starts.Answered("a", result, null, null);
        var said = _starts.Answer(Assert.Single(_starts.Notices).Key, true);
        Assert.Equal((false, null), (said.Again, said.Start));
    }
}
