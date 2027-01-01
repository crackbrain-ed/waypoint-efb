using WayPoint.Core.Booking;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>One jumpseat as pure looks, every way it can end before and after the press.</summary>
public sealed class JumpseatStepsTests
{
    internal static readonly Uri Routes = new("https://airline.example/phoenix/flight-center/routes");
    /// <summary>The route list with its Jumpseat button.</summary>
    internal static readonly JumpseatLook List = new(true, 1, "airline.example", Routes.AbsolutePath, false, false, false, 1, false, false,
        null, null, false, false, 0, 0, "", [], null, "XEXB", true);
    internal static readonly JumpseatLook Box = List with { Box = true, Known = true, At = "XEXB", Chosen = "Select" };
    /// <summary>The picker open, as the first touch lists it.</summary>
    internal static readonly JumpseatLook Open = Box with { Search = true, Options = 2, Mark = "2:1" };
    internal static readonly JumpseatLook Found = Open with { Options = 2, Matches = 1, Mark = "2:2" };
    internal static readonly JumpseatLook Chosen = Box with { Chosen = "XEXA" };

    internal static readonly JumpseatAsk Ask = new("XEXA", "XEXB", "EXA0000");

    private readonly JumpseatSteps _steps = new(Ask, new BookingLimits(), VamsysPages.Paths);
    private double _now;

    /// <summary>The same look for so long; the first thing that follows from it.</summary>
    private JumpseatNext For(double seconds, JumpseatLook? look, Uri? at = null)
    {
        for (var end = _now + seconds; _now <= end; _now += 0.5)
            if (_steps.Look(look, at ?? Routes, 1, At(_now)) is not JumpseatNext.Nothing and var next)
            {
                _now += 0.5;
                return next;
            }
        return new JumpseatNext.Nothing();
    }

    private void Acts(string what, JumpseatLook look) =>
        Assert.Contains($"\"do\":\"{what}\"", Assert.IsType<JumpseatNext.Act>(For(5, look)).Command);

    private void Stops(JumpseatAt at, JumpseatLook? look, double seconds = 12, bool show = false) =>
        Assert.Equal(new JumpseatNext.Stop(at, show), For(seconds, look));

    private void ToSearch()
    {
        Acts("box", List);
        Acts("open", Box);
        Acts("search", Open);
    }

    private void ToPress()
    {
        ToSearch();
        Acts("choose", Found);
        Assert.IsType<JumpseatNext.Press>(For(5, Chosen));
        _steps.Pressing(Chosen);
        _steps.PressMade(At(_now));
    }

    [Fact]
    public void The_changed_page_stops_without_a_press()
    {
        Acts("box", List);
        // The airline was switched elsewhere: whose pages these are is not known, and the flights are read again.
        Stops(JumpseatAt.OtherAirline, Box with { Changed = true }, 1);
        Assert.IsType<JumpseatNext.Stop>(For(1, Chosen with { Changed = true }));
    }

    [Fact]
    public void The_whole_way_clicks_each_thing_once_and_ends_with_the_pages_own_two_words()
    {
        ToPress();
        Assert.IsType<JumpseatNext.Nothing>(For(2, Chosen));
        Assert.Equal(new JumpseatNext.Answered(true, true, null), For(1, List with { Arrived = "XEXA", Menu = "XEXA" }));
    }

    [Fact]
    public void An_airport_is_chosen_by_its_whole_code_and_never_as_the_first_of_the_list()
    {
        ToSearch();
        // Others are listed, the first among them: nothing is chosen.
        Stops(JumpseatAt.NotOffered, Open with { Options = 5, Mark = "5:9" });
    }

    [Fact]
    public void Not_offered_is_never_said_while_the_airports_still_come()
    {
        ToSearch();
        // The list as it was before the search, then a loading one, then none yet.
        Assert.IsType<JumpseatNext.Nothing>(For(8, Open));
        Assert.IsType<JumpseatNext.Nothing>(For(20, Open with { Options = 0, Mark = "0:0", Loading = true }));
        Acts("choose", Found);
    }

    [Fact]
    public void A_list_that_never_loads_says_no_airport_is_missing()
    {
        ToSearch();
        Stops(JumpseatAt.NotLoaded, Open with { Options = 0, Mark = "0:0", Loading = true }, 70);
    }

    [Fact]
    public void Nothing_is_typed_while_the_airports_load()
    {
        Acts("box", List);
        Acts("open", Box);
        // The word of loading is an option of the list itself.
        var loading = Open with { Options = 1, Mark = "1:7", Loading = true };
        Assert.IsType<JumpseatNext.Nothing>(For(50, loading));
        Acts("search", Open);
        var never = new JumpseatStepsTests();
        never.Acts("box", List);
        never.Acts("open", Box);
        never.Stops(JumpseatAt.NotLoaded, loading, 70);
    }

    [Fact]
    public void A_list_that_stays_as_it_was_after_the_search_never_answered_it()
    {
        ToSearch();
        Stops(JumpseatAt.UnknownPage, Open, 20, show: true);
        // The same airports again after a moment of loading: they are not what was searched for.
        var again = new JumpseatStepsTests();
        again.ToSearch();
        Assert.IsType<JumpseatNext.Nothing>(again.For(4, Open with { Options = 1, Mark = "1:7", Loading = true }));
        again.Stops(JumpseatAt.UnknownPage, Open, 20, show: true);
    }

    [Fact]
    public void The_word_of_loading_alone_is_no_airport_that_was_listed()
    {
        Acts("box", List);
        Acts("open", Box);
        Acts("search", Box with { Search = true });
        Assert.IsType<JumpseatNext.Nothing>(For(4, Open with { Options = 1, Mark = "1:7", Loading = true }));
        Stops(JumpseatAt.UnknownPage, Box with { Search = true, Mark = "0:0" }, 20, show: true);
    }

    [Fact]
    public void A_list_that_stays_empty_is_a_page_wayPoint_does_not_know()
    {
        Acts("box", List);
        Acts("open", Box);
        Acts("search", Box with { Search = true });
        Stops(JumpseatAt.UnknownPage, Box with { Search = true }, show: true);
    }

    [Fact]
    public void Two_airports_with_the_code_are_the_pilots_to_choose()
    {
        ToSearch();
        Stops(JumpseatAt.Several, Found with { Matches = 2 }, show: true);
    }

    [Fact]
    public void The_picker_must_show_the_airport_before_the_press()
    {
        ToSearch();
        Acts("choose", Found);
        Stops(JumpseatAt.UnknownPage, Box with { Chosen = "XEXD" }, show: true);
    }

    [Fact]
    public void A_box_with_anything_unknown_is_never_pressed()
    {
        Acts("box", List);
        Stops(JumpseatAt.UnknownPage, Box with { Known = false }, show: true);
    }

    [Fact]
    public void A_box_that_changes_after_the_choice_is_never_pressed()
    {
        ToSearch();
        Acts("choose", Found);
        Stops(JumpseatAt.UnknownPage, Chosen with { Known = false }, show: true);
    }

    [Fact]
    public void A_last_check_that_says_no_three_times_is_an_unknown_page()
    {
        ToSearch();
        Acts("choose", Found);
        for (var i = 0; i < 3; i++)
        {
            Assert.IsType<JumpseatNext.Press>(For(5, Chosen));
            _steps.NotReady();
        }
        Stops(JumpseatAt.UnknownPage, Chosen, show: true);
    }

    [Fact]
    public void Already_there_presses_nothing()
    {
        Acts("box", List);
        Stops(JumpseatAt.AlreadyThere, Box with { At = "XEXA" });
    }

    [Fact]
    public void A_booking_open_is_said_whether_or_not_the_button_is_there()
    {
        Stops(JumpseatAt.BookingOpen, List with { Booking = true, Buttons = 0 });
        Assert.Equal(new JumpseatNext.Stop(JumpseatAt.BookingOpen), new JumpseatStepsTests().For(12, List with { Booking = true }));
    }

    [Fact]
    public void No_button_is_said_only_after_a_while_and_two_are_unknown()
    {
        Assert.IsType<JumpseatNext.Nothing>(For(8, List with { Buttons = 0 }));
        Stops(JumpseatAt.NoButton, List with { Buttons = 0 });
        Assert.Equal(new JumpseatNext.Stop(JumpseatAt.UnknownPage, true), new JumpseatStepsTests().For(12, List with { Buttons = 2 }));
    }

    [Fact]
    public void A_button_that_opens_no_box_is_pressed_once()
    {
        Acts("box", List);
        Stops(JumpseatAt.UnknownPage, List, show: true);
    }

    [Fact]
    public void A_page_that_never_comes_is_said_and_an_unknown_one_shown()
    {
        Stops(JumpseatAt.NotLoaded, null, 70);
        var other = new Uri("https://airline.example/phoenix/somewhere");
        Assert.Equal(new JumpseatNext.Stop(JumpseatAt.UnknownPage, true), new JumpseatStepsTests().For(12, List with { Path = other.AbsolutePath }, other));
    }

    private static JumpseatLook On(Uri at) => List with { Host = at.Authority, Path = at.AbsolutePath, Buttons = 0 };

    [Theory]
    [InlineData("https://vamsys.io/login", JumpseatAt.SignedOut)]
    [InlineData("https://airline.example/select", JumpseatAt.ChooseAirline)]
    public void After_a_sign_in_or_an_airline_choice_it_never_goes_on_to_the_press(string page, JumpseatAt says)
    {
        foreach (var (then, look) in new[] { (Routes, Chosen), (new Uri("https://airline.example/home"), On(new("https://airline.example/home"))) })
        {
            var test = new JumpseatStepsTests();
            test.ToSearch();
            test.For(2, On(new(page)) with { SignIn = says == JumpseatAt.SignedOut }, new(page));
            Assert.Equal(says, test._steps.At);
            Assert.Equal(new JumpseatNext.Stop(JumpseatAt.OpenedAnew), test.For(20, look, then));
        }
    }

    [Fact]
    public void Another_airline_is_said_before_anything_is_pressed_and_at_the_last_moment()
    {
        // The same airport at both.
        Stops(JumpseatAt.OtherAirline, List with { Same = false });
        Acts("box", List);
        Acts("open", Box);
        Acts("search", Open);
        Acts("choose", Found);
        Stops(JumpseatAt.OtherAirline, Chosen with { Same = false });
    }

    [Fact]
    public void Another_airport_than_the_one_pressed_from_is_never_pressed_from()
    {
        Acts("box", List);
        Assert.Equal(new JumpseatNext.Stop(JumpseatAt.Elsewhere) { Found = "XEXC" }, For(12, Box with { At = "XEXC" }));
    }

    [Fact]
    public void What_another_airline_says_after_the_press_is_no_answer()
    {
        ToPress();
        Assert.IsType<JumpseatNext.Nothing>(For(30, List with { Arrived = "XEXA", Menu = "XEXA", Messages = ["Not today"], Same = false }));
    }

    [Fact]
    public void A_robot_check_waits_for_the_pilot_and_then_goes_on()
    {
        var home = new Uri("https://airline.example/home");
        For(6, List with { Robot = true, Buttons = 0 });
        Assert.Equal(JumpseatAt.RobotCheck, _steps.At);
        Assert.IsType<JumpseatNext.Reopen>(For(6, On(home), home));
        Assert.Equal(JumpseatAt.Working, _steps.At);
        ToPress();
    }

    private static readonly Uri NoticeList = new("https://airline.example/phoenix/notams"), OneNotice = new(NoticeList + "/12"), Home = new("https://airline.example/home");

    private static JumpseatLook Notices(int? unread) => On(NoticeList) with { Notices = new(false, true, unread) };
    private static readonly JumpseatLook Reading = On(OneNotice) with { Notices = new(false, false, null) { Reading = true } };

    private void Waits(int? unread, JumpseatLook? look, Uri at)
    {
        Assert.IsType<JumpseatNext.Nothing>(For(600, look, at));
        Assert.Equal((JumpseatAt.NoticesFirst, unread), (_steps.At, _steps.Notices));
    }

    [Fact]
    public void Notices_before_the_jumpseat_are_waited_for_and_it_then_goes_on_to_one_press()
    {
        Acts("box", List);
        Waits(2, Notices(2), NoticeList);
        Waits(2, Reading, OneNotice);
        Waits(2, null, OneNotice);
        Assert.IsType<JumpseatNext.Reopen>(For(20, On(Home), Home));
        // Sent back: the address alone tells it, and nothing more is opened.
        Waits(null, Notices(null), NoticeList);
        Waits(null, Reading, OneNotice);
        ToPress();
        Assert.Null(_steps.Notices);
    }

    [Fact]
    public void Notices_after_the_press_are_only_looked_at_and_its_answer_is_waited_for_afresh()
    {
        ToPress();
        Waits(1, Notices(1), NoticeList);
        Waits(1, Reading, OneNotice);
        Waits(1, null, OneNotice);
        Assert.IsType<JumpseatNext.Nothing>(For(50, On(Home), Home));
        Assert.Equal(JumpseatAt.Working, _steps.At);
        Assert.Equal(new JumpseatNext.Answered(false, false, null), For(20, List));
    }

    [Fact]
    public void One_sign_alone_is_no_proof_and_another_airport_none_at_all()
    {
        ToPress();
        Assert.Equal(new JumpseatNext.Answered(true, false, null), For(6, List with { Arrived = "XEXA" }));
        var other = new JumpseatStepsTests();
        other.ToPress();
        Assert.IsType<JumpseatNext.Nothing>(other.For(30, List with { Arrived = "XEXAB", Menu = "XEXC" }));
    }

    [Fact]
    public void A_refusal_is_one_only_when_it_came_after_the_press()
    {
        var old = Chosen with { Messages = ["An old notice"] };
        ToSearch();
        Acts("choose", Found);
        Assert.IsType<JumpseatNext.Press>(For(5, old));
        _steps.Pressing(old);
        _steps.PressMade(At(_now));
        Assert.IsType<JumpseatNext.Nothing>(For(20, old));
        Assert.Equal(new JumpseatNext.Answered(true, false, "Not today"), For(6, old with { Messages = ["An old notice", "Not today"] }));
    }

    [Fact]
    public void Without_an_answer_it_waits_60_seconds_and_presses_nothing_more()
    {
        ToPress();
        Assert.IsType<JumpseatNext.Nothing>(For(58, Chosen));
        Assert.Equal(new JumpseatNext.Answered(false, false, null), For(3, null));
    }
}
