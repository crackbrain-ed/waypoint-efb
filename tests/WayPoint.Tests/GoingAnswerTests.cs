using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What the pilot says of the way, and what follows from it.</summary>
public sealed partial class GoingTests
{
    private CommandResult Press(GoingPress press, string? airport, DateTimeOffset? at = null) => _session.PressGoing(_session.FlightId!, press, airport, at, At(_t));
    private GoingToView? Going => Flight(_t).GoingTo;

    /// <summary>Asked about going back, in the descent at about 24,000 ft.</summary>
    private GoingAskView AskedBack()
    {
        Begin(p => Booked(p) with { DestinationRunway = "09", Alternate = "XEXC" });
        UpTo(30000);
        Fly(10, 90);
        Fly(4, 270, -1500);
        return Ask!;
    }

    [Fact]
    public void After_yes_all_that_is_told_of_the_arrival_is_the_new_airports_and_the_booked_one_is_kept()
    {
        var ask = AskedBack();
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXA", ask.At));
        Assert.Equal(FlightStage.Descent, Going!.Stage);
        Fly(0.2, 270, -1500);
        var flight = Flight(_t);
        Assert.Null(flight.GoingAsk);
        Assert.Equal((GoingKind.Back, "XEXA", "XEXB", ask.At), (Going!.Kind, Going.Airport, Going.Booked, Going.SeenAt!.Value));
        var place = Assert.IsType<RoutePlace>(flight.Place);
        var nm = (_lon + 25) * 49.15;
        Assert.InRange(place.ToGoNm, nm - 2, nm + 2);
        Assert.InRange((place.LandingAbout!.Value - At(_t)).TotalMinutes, nm / 7 - 1, nm / 7 + 1);
        Assert.Equal((null, null, null), (place.TodNm, place.PlannedLevelFt, place.PlanFuelHereKg));
        Assert.Equal(("XEXA", false), (flight.Weather!.Arrival!.Icao, flight.NotHeadingThere));
        // The report of the booked airport was for another place.
        Assert.Equal(["XEXA"], _session.RealWeatherRequest(At(_t))!.Airports);
        var brief = System.Text.Json.JsonSerializer.Serialize(flight.Brief);
        Assert.DoesNotContain("XEXB", brief);
        Assert.DoesNotContain("09", string.Join(' ', flight.Brief!.Rows.Select(r => $"{r.Name} {r.Value}")));
        Assert.DoesNotContain(flight.Brief.Rows, r => r.Id is "fuel" or "alternate" or "runway" or "planned");
        Assert.Null(flight.Brief.Foot);
        var flown = _session.PlanFlown!;
        Assert.Equal((null, null, null, null), (flown.DestinationRunway, flown.DestinationZone, flown.Alternate, flown.Times.EstOn));
        // The plan, the start and the record have the booked one as before.
        Assert.Equal(("XEXB", flight.Plan!.RequestId), (flight.Plan.To, _store.LoadPlan(_session.FlightId!)!.RequestId));
    }

    [Fact]
    public void The_leg_of_the_yes_is_the_descent_when_it_climbs_again_after_one()
    {
        AskedBack();
        Fly(5, 270, 2500);
        Assert.Equal(FlightStage.Climb, Flight(_t).Stages[^1].Id);
        Press(GoingPress.Other, "XEXA");
        Assert.Equal(FlightStage.Descent, Going!.Stage);
    }

    [Fact]
    public void Said_in_a_climb_to_a_higher_level_the_leg_is_the_cruise()
    {
        Begin();
        UpTo(30000);
        Fly(10, 90);
        Assert.Equal(FlightStage.Cruise, Flight(_t).Stages[^1].Id);
        Fly(2.5, 90, 2500);
        Assert.Equal(FlightStage.Climb, Flight(_t).Stages[^1].Id);
        Press(GoingPress.Other, "XEXA");
        Assert.Equal(FlightStage.Cruise, Going!.Stage);
    }

    [Fact]
    public void Another_airport_is_said_unasked_and_an_unknown_one_is_refused()
    {
        Begin();
        UpTo(30000);
        Assert.Equal(CommandResult.BadCode, Press(GoingPress.Other, "XEXZ"));
        Assert.Equal(CommandResult.BadCode, Press(GoingPress.Other, null));
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXC"));
        Assert.Equal((GoingKind.Elsewhere, "XEXC", "Middle Field", null), (Going!.Kind, Going.Airport, Going.Name, Going.SeenAt));
        // Said before the turn: flying on does not take it back yet.
        Fly(5, 90);
        Assert.Equal("XEXC", Going!.Airport);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXA"));
        Assert.Equal((GoingKind.Back, "XEXA"), (Going!.Kind, Going.Airport));
        Fly(5, 90);
        Assert.Equal("XEXA", Going!.Airport);
        // The booked one chosen again is the plan.
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXB"));
        Assert.Null(Going);
        Assert.Equal("XEXB", Flight(_t).Weather!.Arrival!.Icao);
    }

    [Fact]
    public void The_last_report_of_the_booked_airport_is_never_shown_at_another()
    {
        Begin();
        UpTo(30000);
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)true));
        _session.SkyRead(new(At(_t), new Dictionary<string, string> { ["XEXB"] = "XEXB 100950Z 22012KT 9999 07/04 Q1001" }), At(_t));
        (string, int?, bool) Shown() => Flight(_t).Weather!.Arrival is { } w ? (w.Icao, w.Report?.QnhHpa, w.Old) : default;
        Assert.Equal(("XEXB", 1001, false), Shown());
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)false));
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXC"));
        Assert.Equal(("XEXC", null, false), Shown());
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXB"));
        Assert.Equal(("XEXB", 1001, true), Shown());
    }

    [Fact]
    public void A_second_press_and_an_answer_to_a_question_that_is_gone_change_nothing()
    {
        var ask = AskedBack();
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.Yes, "XEXC", ask.At));
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.Yes, "XEXA", ask.At.AddSeconds(-1)));
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.Undo, "XEXA"));
        Assert.Null(Going);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXA", ask.At));
        var said = Going;
        _t += 2;
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXA", ask.At));
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.No, "XEXA", ask.At));
        Assert.Equal(said, Going);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Undo, "XEXA"));
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Undo, "XEXA"));
        Assert.Null(Going);
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.Yes, "XEXA", ask.At));
        Assert.Equal(CommandResult.NoFlight, _session.PressGoing("another", GoingPress.Other, "XEXA", null, At(_t)));
    }

    [Fact]
    public void After_a_no_it_is_asked_once_more_at_most_and_only_after_flying_away()
    {
        var ask = AskedBack();
        Assert.Equal(CommandResult.Ok, Press(GoingPress.No, "XEXA", ask.At));
        _asked.Clear();
        Fly(4, 270);
        Assert.Empty(_asked);
        Fly(4, 90);
        Fly(4, 270, -400);
        Assert.Equal(["Back XEXA"], _asked);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.No, "XEXA", Ask!.At));
        _asked.Clear();
        Fly(4, 90);
        Fly(4, 270, -400);
        Assert.Empty(_asked);
    }

    [Fact]
    public void Flown_on_to_the_booked_destination_it_is_the_plan_again()
    {
        OnTheProgramsFile();
        Press(GoingPress.Yes, "XEXA", AskedBack().At);
        var id = _session.FlightId!;
        Reopen();
        Connect(_t);
        Fly(0.2, 270);
        if (Flight(_t).Status == FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Assert.Equal(("XEXA", FlightStage.Descent), (Going!.Airport, Going.Stage));
        Fly(2.5, 90);
        Assert.NotNull(Going);
        Fly(2, 90);
        Assert.Null(Going);
        Assert.Equal("XEXB", Flight(_t).Weather!.Arrival!.Icao);
    }

    [Fact]
    public void Past_the_airport_said_and_on_to_the_booked_one_it_is_taken_back_30_NM_from_it()
    {
        Begin();
        UpTo(35000);
        Fly((Middle - _lon) * 49.15 / 7 - 15, 90);
        for (var i = 0; i < 130 && Ask is null; i++) Fly(0.1, 90, -2230);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXC", Ask!.At));
        Fly(((Middle - _lon) * 49.15 + 28) / 7, 90);
        Assert.Equal("XEXC", Going!.Airport);
        Fly(1, 90);
        Assert.Null(Going);
    }

    /// <summary>The whole flight twice, once with the answer: what is judged, asked, checked and kept at its end is the same.</summary>
    [Theory]
    [InlineData("XEXA")]
    [InlineData("XEXC")]
    public void What_the_pilot_said_changes_nothing_at_the_end(string said)
    {
        var without = Back(null);
        _session = New(_store);
        (_lat, _lon, _feet, _t) = (-35, -25, 500, 2);
        var with = Back(said);
        Assert.Equal(without, with);

        string Back(string? answer)
        {
            AskedBack();
            if (answer is not null) Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, answer));
            Fly(((_lon + 25) * 49.15 - 1) / 7, 270, -1000);
            _t += 2;
            Run(_t, 20, _ => Ground(60, true));
            Run(_t += 20, 60, t => Ground(10, true, lon: -25 + t * 1e-6));
            Run(_t += 60, 30, _ => Ground());
            _t += 30;
            var (flight, id) = (Flight(_t), _session.FlightId!);
            // Landed at the departure, a third airport is no longer where it goes.
            Assert.Equal(answer == "XEXA" ? "XEXA" : null, flight.GoingTo?.Airport);
            Assert.Equal(CommandResult.GoingOver, Press(GoingPress.Other, "XEXC"));
            var kept = _store.Load(id)!;
            var result = System.Text.Json.JsonSerializer.Serialize(new
            {
                flight.Status, Stages = flight.Stages.Select(s => s.Id), kept.State.End, kept.State.Report, flight.StaysOpen, flight.EndOpen, Asks = flight.Asks.Select(a => (a.Id, a.State).ToString()),
                Checks = flight.Checks.Select(c => (c.Id, c.State).ToString()), flight.Plan!.To, flight.Start!.From, StartTo = flight.Start.To, Plan = _store.LoadPlan(id)!.RequestId,
            });
            Assert.Contains("XEXB", result);
            _session.End(id, At(_t));
            if (_session.Debrief(id, At(_t)).Debrief is { } debrief)
                Assert.Equal(answer == "XEXA" ? ("XEXA", "XEXB") : (null, null), (debrief.GoingTo?.Airport, debrief.GoingTo?.Booked));
            else Assert.Fail("no debrief");
            return result;
        }
    }
}
