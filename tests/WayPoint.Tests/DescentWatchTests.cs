using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>The plan's top of descent, told once to a pilot who is there.</summary>
public sealed class DescentWatchTests
{
    private readonly FlightAlerts _alerts = new();
    private readonly DescentWatch _watch;
    private int _t;

    public DescentWatchTests() => _watch = new(_alerts);

    private FlightAlert? Alert => _alerts.View(false)?.SingleOrDefault();

    private FlightAlert? Look(double? minutes, S? stage = S.Cruise, bool away = false, bool quiet = false, string? plan = "1")
    {
        _t++;
        _watch.Look(plan, minutes, minutes is { } m ? At(_t).AddMinutes(m) : null, stage, away, quiet, At(_t));
        return Alert;
    }

    [Fact]
    public void At_5_minutes_it_is_told_once_and_quietly()
    {
        Assert.Null(Look(6));
        var told = Look(5)!;
        Assert.Equal((ToastKind.TopOfDescent, false), (told.Kind, told.Loud));
        Assert.Equal(("Top of descent in 5 min", $"By your plan and your speed now, about {At(_t + 300).UtcDateTime:HH:mm}Z."), (told.Title, told.Body));
        Assert.Equal(told, Look(4));
        Assert.Equal(told, Look(1));
    }

    [Fact]
    public void Without_a_time_the_words_leave_it_out()
    {
        _watch.Look("1", 6, null, S.Climb, false, false, At(1));
        _watch.Look("1", 5, null, S.Climb, false, false, At(2));
        Assert.Equal("By your plan and your speed now.", Alert!.Body);
    }

    [Fact]
    public void What_was_already_under_5_at_the_first_look_is_not_told()
    {
        // Not read is no look.
        Assert.Null(Look(null));
        Assert.Null(Look(3));
        Assert.Null(Look(2));
        Assert.Null(Look(6));
        Assert.Null(Look(4));
    }

    [Fact]
    public void Risk_1_minutes_that_cant_be_read_tell_nothing()
    {
        Assert.Null(Look(8));
        for (var i = 0; i < 5; i++) Assert.Null(Look(null));
        // Read again past the 5 minutes: it says the minutes that are left.
        Assert.Equal("Top of descent in 3 min", Look(3.2)!.Title);
    }

    [Fact]
    public void Risk_2_around_5_minutes_it_is_one_alert()
    {
        Assert.Null(Look(5.1));
        var told = Look(4.9);
        Assert.NotNull(told);
        Assert.Equal(told, Look(5.1));
        Assert.Equal(told, Look(4.9));
    }

    [Fact]
    public void Away_it_is_not_told_and_not_made_up_for_afterwards()
    {
        Look(12);
        Assert.Null(Look(4.9, away: true));
        Assert.Null(Look(4.5));
    }

    [Fact]
    public void Back_before_the_5_minutes_it_is_told_and_goes_with_the_next_time_away()
    {
        Look(9, away: true);
        Assert.NotNull(Look(5));
        Assert.Null(Look(4.8, away: true));
        Assert.Null(Look(4.5));
    }

    [Fact]
    public void Another_plan_in_flight_is_told_for_once_and_the_alert_of_the_old_one_goes()
    {
        Look(6);
        var first = Look(5)!;
        Assert.Null(Look(9, plan: "2"));
        var second = Look(5, plan: "2")!;
        Assert.NotEqual(first.Id, second.Id);
        // Back to the first one: it was told for.
        Assert.Null(Look(6));
        Assert.Null(Look(5));
        // The first look at a plan tells nothing that is so already.
        Assert.Null(Look(4, plan: "3"));
    }

    [Fact]
    public void Risk_1_without_a_plan_nothing_is_told()
    {
        Assert.Null(Look(6, plan: null));
        Assert.Null(Look(4, plan: null));
    }

    [Theory]
    [InlineData(S.Descent)]
    [InlineData(S.Approach)]
    public void It_goes_when_the_descent_begins_and_is_not_told_in_it(S stage)
    {
        Look(6);
        Assert.NotNull(Look(5));
        Assert.Null(Look(4, stage));
        // A step down, and level again.
        Assert.Null(Look(3));
        Look(6, plan: "2");
        Assert.Null(Look(5, stage, plan: "2"));
    }

    [Fact]
    public void In_a_critical_phase_it_waits_and_then_says_the_minutes_left()
    {
        Look(6, S.Climb, quiet: true);
        Assert.Null(Look(5, S.Climb, quiet: true));
        Assert.Equal("Top of descent in 4 min", Look(4, S.Climb)!.Title);
    }
}
