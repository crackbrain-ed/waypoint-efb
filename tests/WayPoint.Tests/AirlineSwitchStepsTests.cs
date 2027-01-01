using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

/// <summary>One switch of the airline on looks of its pages: the route list, the choice page, one press and the header after it.</summary>
public sealed class AirlineSwitchStepsTests
{
    private static readonly Uri Routes = new("https://airline.example/phoenix/flight-center/routes");
    private static readonly Uri Choice = new("https://airline.example/select");
    private static readonly Uri Dashboard = new("https://airline.example/phoenix");

    private static readonly AirlineCard Example = AirlineIdentityTests.Two[0], Sample = AirlineIdentityTests.Two[1];

    private static AirlineLook Look(Uri at, string? pilot = "EXA0000", bool listRead = true, bool open = false, IReadOnlyList<AirlineCard>? cards = null,
        bool changed = false, bool signIn = false, MustRead? notices = null) =>
        new(true, 7, at.AbsolutePath, signIn, false, listRead, false, false, "m", [], null, null, null, null, [])
        {
            Pilot = pilot, BookingOpen = open, Airlines = cards?.ToImmutableList(), Page = VamsysPages.PageOf(at), Changed = changed, Notices = notices,
        };

    /// <summary>A switch to the picked airline, with the time moving a second each look.</summary>
    private sealed class Switching(AirlineCard picked)
    {
        public readonly AirlineSwitchSteps Steps = new(picked, Routes, Choice, new BookingLimits());
        public DateTimeOffset Now = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);
        public readonly List<string> Acts = [];

        public SwitchNext Next(AirlineLook look, Uri at, int document)
        {
            Now += TimeSpan.FromSeconds(1);
            var next = Steps.Look(look, at, document, Now);
            if (next is SwitchNext.Act act) Acts.Add(act.Command);
            return next;
        }

        /// <summary>The same look until something other than waiting comes.</summary>
        public SwitchNext Until(AirlineLook look, Uri at, int document, int seconds = 30)
        {
            for (var i = 0; i < seconds; i++)
                if (Next(look, at, document) is var next and not SwitchNext.Nothing) return next;
            return new SwitchNext.Nothing();
        }

        /// <summary>The route list without a booking, as the pilot is at <paramref name="pilot"/>, then the choice page with these cards.</summary>
        public SwitchNext ToThePress(string pilot = "EXA0000", IReadOnlyList<AirlineCard>? cards = null)
        {
            Assert.Equal(new SwitchNext.Go(Choice), Until(Look(Routes, pilot), Routes, 1));
            return Next(Look(Choice, pilot, cards: cards ?? AirlineIdentityTests.Two), Choice, 2);
        }
    }

    private static AirlineSwitchAt At(SwitchNext next) => Assert.IsType<SwitchNext.Done>(next).At;

    [Fact]
    public void The_switch_presses_the_picked_card_once_and_confirms_the_username()
    {
        var s = new Switching(Sample);
        var act = Assert.IsType<SwitchNext.Act>(s.ToThePress());
        Assert.True(s.Steps.Pressed);
        using (var command = JsonDocument.Parse(act.Command))
        {
            var r = command.RootElement;
            Assert.Equal(("pick", "902", "Sample Air", "XEXB", 7d, "/select", 2),
                (r.GetProperty("do").GetString(), r.GetProperty("id").GetString(), r.GetProperty("name").GetString(), r.GetProperty("prefix").GetString(),
                    r.GetProperty("origin").GetDouble(), r.GetProperty("path").GetString(), act.Document));
            // The username stays in memory: it is not sent to the page.
            Assert.DoesNotContain("EXB0001", act.Command);
        }
        Assert.IsType<SwitchNext.Nothing>(s.Steps.Acted(true));
        // The choice page still shows, then the dashboard with the picked airline's username.
        Assert.IsType<SwitchNext.Nothing>(s.Next(Look(Choice, cards: AirlineIdentityTests.Two), Choice, 2));
        Assert.Equal(AirlineSwitchAt.Done, At(s.Next(Look(Dashboard, "EXB0001", listRead: false), Dashboard, 3)));
        Assert.Single(s.Acts);
    }

    [Fact]
    public void The_header_in_upper_case_confirms_a_card_in_lower_case()
    {
        AirlineCard[] lower = [new("901", "Example Air", "XEXA", "exa0000"), new("902", "Sample Air", "XEXB", "exb0001")];
        var s = new Switching(lower[1]);
        Assert.IsType<SwitchNext.Act>(s.ToThePress("EXA0000", lower));
        Assert.IsType<SwitchNext.Nothing>(s.Steps.Acted(true));
        Assert.Equal(AirlineSwitchAt.Done, At(s.Next(Look(Dashboard, "EXB0001", listRead: false), Dashboard, 3)));
        // Already at the picked one, in another case: nothing is pressed.
        var already = new Switching(lower[0]);
        Assert.Equal(AirlineSwitchAt.Already, At(already.ToThePress("EXA0000", lower)));
        Assert.Empty(already.Acts);
    }

    [Fact]
    public void A_switch_with_a_booking_open_is_refused_and_presses_nothing()
    {
        var s = new Switching(Sample);
        Assert.Equal(AirlineSwitchAt.BookingOpen, At(s.Until(Look(Routes, open: true), Routes, 1)));
        Assert.False(s.Steps.Pressed);
        Assert.Empty(s.Acts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_switch_is_refused_when_the_booking_cant_be_told(bool otherPage)
    {
        var s = new Switching(Sample);
        var at = otherPage ? Dashboard : Routes;
        Assert.Equal(AirlineSwitchAt.BookingUnknown, At(s.Until(Look(at, listRead: false), at, 1)));
        Assert.Empty(s.Acts);
    }

    private static readonly Uri NoticeList = new("https://airline.example/phoenix/notams");

    private static AirlineLook Before(string? pilot, bool said = true, bool open = false) => Look(NoticeList, pilot, listRead: false, open: open, notices: new(said, true, 3));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Notices_before_the_list_leave_out_the_look_for_a_booking_and_the_press_is_made_once(bool said)
    {
        var s = new Switching(Sample);
        Assert.Equal(new SwitchNext.Go(Choice), s.Until(Before("EXA0000", said), NoticeList, 1));
        Assert.True(s.Steps.BookingNotLooked);
        Assert.IsType<SwitchNext.Act>(s.Next(Look(Choice, cards: AirlineIdentityTests.Two), Choice, 2));
        Assert.IsType<SwitchNext.Nothing>(s.Steps.Acted(true));
        Assert.IsType<SwitchNext.Nothing>(s.Until(Look(Choice, cards: AirlineIdentityTests.Two), Choice, 2, seconds: 3));
        // The next airline has notices of its own: its header says whose page it is.
        Assert.Equal(AirlineSwitchAt.Done, At(s.Next(Before("EXB0001", said), NoticeList, 3)));
        Assert.Single(s.Acts);
    }

    [Fact]
    public void Before_notices_the_airline_already_active_is_known_by_the_header_and_an_open_booking_still_refuses()
    {
        var already = new Switching(Sample);
        Assert.Equal(new SwitchNext.Go(Choice), already.Until(Before("EXB0001"), NoticeList, 1));
        Assert.Equal(AirlineSwitchAt.Already, At(already.Next(Look(Choice, cards: AirlineIdentityTests.Two), Choice, 2)));
        Assert.Empty(already.Acts);
        var open = new Switching(Sample);
        Assert.Equal(AirlineSwitchAt.BookingOpen, At(open.Until(Before("EXA0000", open: true), NoticeList, 1)));
        Assert.Equal((false, 0), (open.Steps.BookingNotLooked, open.Acts.Count));
        // A list that is read is looked at as ever, also with the sentence on it.
        var read = new Switching(Sample);
        var rows = Look(Routes, notices: new(true, false, 3)) with { Rows = [new("XEXB", "XEXA", null, null, null, null, null, null, null, [])] };
        Assert.Equal(new SwitchNext.Go(Choice), read.Until(rows, Routes, 1));
        Assert.False(read.Steps.BookingNotLooked);
        // Sent back to the list before the press, what was left out there before no longer counts.
        var back = new Switching(Sample);
        back.Until(Before("EXA0000"), NoticeList, 1);
        Assert.Equal((new SwitchNext.Go(Routes), false), (back.Next(Look(Choice, changed: true), Choice, 2), back.Steps.BookingNotLooked));
    }

    [Fact]
    public void A_card_that_changed_since_it_was_shown_is_not_pressed()
    {
        foreach (var cards in new AirlineCard[][]
        {
            [Example, Sample with { Name = "Sample Air Two" }],
            [Example, Sample with { Prefix = "XEXC" }],
            [Example],
            [Example, Sample with { Id = "903" }],
        })
        {
            var s = new Switching(Sample);
            Assert.Equal(AirlineSwitchAt.NotListed, At(s.ToThePress(cards: cards)));
            Assert.Empty(s.Acts);
        }
        // The page itself says it did not press: nothing was.
        var said = new Switching(Sample);
        Assert.IsType<SwitchNext.Act>(said.ToThePress());
        Assert.Equal(AirlineSwitchAt.NotListed, At(said.Steps.Acted(false)));
        Assert.False(said.Steps.Pressed);
    }

    [Fact]
    public void The_airline_already_active_is_not_pressed()
    {
        var s = new Switching(Sample);
        Assert.Equal(AirlineSwitchAt.Already, At(s.ToThePress(pilot: "EXB0001")));
        Assert.Empty(s.Acts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_pick_that_vamsys_does_not_confirm_says_cant_tell_and_is_not_pressed_again(bool otherHeader)
    {
        var s = new Switching(Sample);
        Assert.IsType<SwitchNext.Act>(s.ToThePress());
        s.Steps.Acted(null);
        var next = otherHeader ? s.Next(Look(Dashboard, "EXA0000", listRead: false), Dashboard, 3)
            // Nothing comes of the press: the choice page stays.
            : s.Until(Look(Choice, cards: AirlineIdentityTests.Two), Choice, 2);
        Assert.Equal(AirlineSwitchAt.NotConfirmed, At(next));
        Assert.True(s.Steps.Pressed);
        Assert.Single(s.Acts);
    }

    [Fact]
    public void A_pick_that_lands_on_the_changed_page_goes_to_the_routes()
    {
        var s = new Switching(Sample);
        Assert.IsType<SwitchNext.Act>(s.ToThePress());
        var changed = new Uri("https://airline.example/phoenix/airline-changed");
        Assert.Equal(new SwitchNext.Go(Routes), s.Next(Look(changed, null, listRead: false, changed: true), changed, 3));
        // The same page again before the route list came: not a second time.
        Assert.IsType<SwitchNext.Nothing>(s.Next(Look(changed, null, listRead: false, changed: true), changed, 3));
        Assert.Equal(AirlineSwitchAt.Done, At(s.Next(Look(Routes, "EXB0001"), Routes, 4)));
        Assert.Single(s.Acts);
    }

    [Fact]
    public void The_changed_page_before_the_press_starts_again_from_the_route_list_twice_at_most()
    {
        var s = new Switching(Sample);
        var changed = new Uri("https://airline.example/phoenix/airline-changed");
        for (var document = 1; document <= 2; document++)
            Assert.Equal(new SwitchNext.Go(Routes), s.Next(Look(changed, null, listRead: false, changed: true), changed, document));
        Assert.Equal(AirlineSwitchAt.Unreadable, At(s.Next(Look(changed, null, listRead: false, changed: true), changed, 3)));
        Assert.Empty(s.Acts);
    }

    [Theory]
    [InlineData("signIn", AirlineSwitchAt.SignedOut)]
    [InlineData("select", AirlineSwitchAt.ChooseInWindow)]
    public void Signed_out_or_without_an_airline_the_switch_is_the_pilots_own(string page, AirlineSwitchAt said)
    {
        var s = new Switching(Sample);
        var next = page == "signIn" ? s.Next(Look(Routes, signIn: true), Routes, 1) : s.Next(Look(Choice), Choice, 1);
        Assert.Equal(said, At(next));
        Assert.Empty(s.Acts);
    }
}
