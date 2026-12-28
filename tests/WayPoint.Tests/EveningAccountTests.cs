using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Books;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>The minutes between the plan and the stand, in parts that add up, and the time before off blocks in its steps.</summary>
public sealed class EveningAccountTests
{
    private static readonly string[] Parts = [EveningAccount.BeforeOffBlocks, EveningAccount.TaxiOut, EveningAccount.Air, EveningAccount.TaxiIn];
    private static readonly string[] Steps = [Evenings.WayPoint, Evenings.Tool, EveningAccount.Services, Evenings.Pilot, Evenings.Unknown];

    private static DateTimeOffset At(double minutes) => Day0.AddMinutes(minutes);
    private static DateTimeOffset? At(double? minutes) => minutes is { } m ? At(m) : null;
    private static ServiceRow Ran(StandService service, double? from, double? to) => new(ServiceSource.Handling, service, At(from), At(to));
    private static ServiceRow Boarding(double? from, double? to) => Ran(StandService.Boarding, from, to);
    private static ServiceRow Fuel(double? from, double? to) => Ran(StandService.Fuel, from, to);
    private static ServiceRow Catering(double? from, double? to) => Ran(StandService.Catering, from, to);
    private static ServiceRow Pushback(double? from, double? to) => Ran(StandService.Pushback, from, to);

    /// <summary>
    /// Dispatch at 0, off blocks 40, take-off 54, landed 124, on blocks 130. The plan: 35, 45, 110 and 115, so it was 5, 4, 5 and 1 min longer.
    /// Of the 5 in the air the wind is 7 and the rest 2 less.
    /// </summary>
    private static BookRow Row(params ServiceRow[] services)
    {
        var row = Books.Row(0);
        return row with
        {
            Flight = row.Flight with
            {
                StartAt = At(0), OffBlocks = At(40), TakeOff = At(54), Landed = At(124), OnBlocks = At(130), HasPlan = true,
                PlanTimes = new(At(5), At(35), At(45), At(110), At(115)), Services = services, Metrics = Air(65, 72, 70),
            },
        };
    }

    private static Metric[] Air(double? plan, double? expected, double? flown, double? around = 0) =>
        [Told("flight.airTimePlan", plan), Told("flight.airTimeExpected", expected), Told("flight.airTime", flown), Told("approach.goArounds", around)];

    private static BookRow With(BookRow row, Func<LogbookFlight, LogbookFlight> change) => row with { Flight = change(row.Flight) };
    private static AccountPart Part(AccountView view, string id) => view.Parts.Single(p => p.Id == id);
    private static int? Step(AccountView view, string id) => view.Steps.Single(p => p.Id == id).Shown;
    private static IEnumerable<int?> Shown(IEnumerable<AccountPart> parts) => parts.Select(p => p.Shown);

    /// <summary>What is always true of an account, whatever the evening was.</summary>
    private static AccountView Of(BookRow row)
    {
        var view = EveningAccount.Of(row);
        Assert.Equal(Parts, view.Parts.Select(p => p.Id));
        Assert.All(view.Parts.Concat(view.Steps).Concat(view.Parts.SelectMany(p => p.Inside)), p =>
        {
            Assert.Equal(p.Minutes is null, p.Shown is null);
            Assert.Equal(p.Minutes is null, p.Reason is not null);
            Assert.False(p is { Minutes: { } m, Shown: { } s } && Math.Sign(m) * Math.Sign(s) < 0);
        });
        Assert.Equal(view.Parts.All(p => p.Shown is not null), view.AtStand is not null);
        if (view.AtStand is { } atStand) Assert.Equal(atStand, view.Parts.Sum(p => p.Shown));
        foreach (var part in view.Parts.Where(p => p.Inside.Count > 0)) Assert.Equal(part.Shown, part.Inside.Sum(p => p.Shown));
        if (view.Evening is { } evening)
        {
            Assert.Equal(Steps, view.Steps.Select(s => s.Id));
            Assert.Equal(evening, view.Steps.Sum(s => s.Shown ?? 0));
            // Also before the rounding, which could hide a minute that counts twice.
            Assert.Equal((row.Flight.OffBlocks!.Value - row.Flight.StartAt!.Value).TotalMinutes, view.Steps.Sum(s => s.Minutes ?? 0), 6);
            Assert.All(view.Steps, s => Assert.False(s.Shown < 0));
        }
        else Assert.Empty(view.Steps);
        if (view.Pushback is { } pushback) Assert.InRange(pushback, 1, Part(view, EveningAccount.TaxiOut).Took!.Value);
        return view;
    }

    [Fact]
    public void The_four_parts_and_the_air_cut_once_more()
    {
        var view = Of(Row());
        Assert.Equal([5, 4, 5, 1], Shown(view.Parts));
        Assert.Equal(15, view.AtStand);
        Assert.Equal([null, 14, 70, 6], view.Parts.Select(p => p.Took));
        var air = Part(view, EveningAccount.Air);
        Assert.Equal([(EveningAccount.Wind, 7), (EveningAccount.Rest, -2)], air.Inside.Select(p => (p.Id, p.Shown!.Value)));
        Assert.Null(air.Whole);
    }

    // Risk 1: the parts do not add up.

    /// <summary>An evening to the second, with any of its services, a pause in the air, or a go-around.</summary>
    private static BookRow Any(Random random)
    {
        double Next(double from, double to) => Math.Round((from + random.NextDouble() * (to - from)) * 60) / 60;
        double off = Next(1, 90), up = off + Next(2, 30), down = up + Next(20, 300), on = down + Next(1, 20);
        double planOff = off + Next(-40, 40), planUp = planOff + Next(3, 20), planDown = planUp + Next(20, 300), planOn = planDown + Next(2, 15);
        var pause = random.Next(4) == 0 ? Next(0, 15) : 0;
        List<ServiceRow> services = [];
        foreach (var service in Enum.GetValues<StandService>())
            if (random.Next(4) > 0)
            {
                var from = service == StandService.Pushback ? off + Next(-3, 2) : Next(-5, off);
                for (var runs = random.Next(1, 4); runs > 0; runs--)
                {
                    var to = from + Next(0, 30);
                    services.Add(Ran(service, random.Next(8) == 0 ? null : from, random.Next(8) == 0 ? null : to));
                    from = to + Next(0, 20);
                }
            }
        return With(Row([.. services]), f => f with
        {
            OffBlocks = At(off), TakeOff = At(up), Landed = At(down), OnBlocks = At(on), FirstSampleAt = At(Next(0, off)),
            PlanTimes = new(At(-1), At(planOff), At(planUp), At(planDown), At(planOn)),
            Metrics = Air(planDown - planUp, planDown - planUp + Next(-20, 20), down - up - pause, random.Next(6) == 0 ? 1 : 0),
            Evening = EveningFacts.None with
            {
                Tools = [new("msfs2024", "running", null, At(Next(0, off)), At(0), null, null, null)],
                Asks = [new("makePlan", "ask", At(Next(0, off)), At(Next(0, off)), null, null)],
                PlanPressed = [At(Next(0, off))], PlanPicked = [At(Next(0, off))],
            },
        });
    }

    [Fact]
    public void Risk_1_the_whole_minutes_shown_add_up_in_200_evenings()
    {
        var random = new Random(1016);
        var (cut, corrected) = (0, 0);
        for (var i = 0; i < 200; i++)
        {
            var row = Any(random);
            var view = Of(row);
            var exact = (row.Flight.OnBlocks!.Value - row.Flight.PlanTimes!.OnBlocks!.Value).TotalMinutes;
            Assert.Equal(exact, view.Parts.Sum(p => p.Minutes!.Value), 6);
            Assert.Equal((int)Math.Round(Math.Round(exact, 6), MidpointRounding.AwayFromZero), view.AtStand);
            if (Part(view, EveningAccount.Air).Inside is { Count: > 0 } inside)
            {
                cut++;
                Assert.Equal(Part(view, EveningAccount.Air).Minutes!.Value, inside.Sum(p => p.Minutes!.Value), 6);
            }
            // Only the largest is off its own rounding.
            var off = view.Parts.Where(p => p.Shown != (int)Math.Round(Math.Round(p.Minutes!.Value, 6), MidpointRounding.AwayFromZero)).ToList();
            if (off.Count == 0) continue;
            corrected++;
            Assert.Equal(view.Parts.Max(p => Math.Abs(p.Minutes!.Value)), Math.Abs(Assert.Single(off).Minutes!.Value));
        }
        Assert.True(cut > 100 && corrected > 30, $"{cut} {corrected}");
    }

    [Fact]
    public void Risk_1_what_rounding_leaves_goes_to_the_largest_and_turns_no_part_round()
    {
        // 5.44 + 4.4 + 5.4 + 1.4 is 16.64: 5 + 4 + 5 + 1 is two short of 17.
        var up = With(Row(), f => f with { PlanTimes = new(At(5), At(34.56), At(44.16), At(108.76), At(113.36)), Metrics = Air(64.6, 71.6, 70) });
        Assert.Equal([7, 4, 5, 1], Shown(Of(up).Parts));
        // An evening of 3 min in five steps of 36 s: five times 1 is two too many, and none goes under zero.
        var small = With(Row(Boarding(2.4, 3)), f => f with
        {
            OffBlocks = At(3), FirstSampleAt = At(1.2),
            Evening = EveningFacts.None with
            {
                PlanPressed = [At(0)], PlanPicked = [At(0.6)], Tools = [new("msfs2024", "running", null, At(0.6), At(0), null, null, null)],
                Asks = [new("makePlan", "ask", At(1.2), At(1.8), null, null)],
            },
        });
        var view = Of(small);
        Assert.All(view.Steps, s => Assert.Equal(0.6, s.Minutes!.Value, 6));
        Assert.Equal((3, 3), (view.Evening, view.Steps.Count(s => s.Shown == 1)));
    }

    [Fact]
    public void Risk_1_a_pause_in_the_air_is_named_and_is_neither_the_wind_nor_the_rest()
    {
        // 70 min from take-off to landing, 20 of them paused.
        var air = Part(Of(With(Row(), f => f with { Metrics = Air(65, 52, 50) })), EveningAccount.Air);
        Assert.Equal([(EveningAccount.Wind, -13), (EveningAccount.Rest, -2), (EveningAccount.Paused, 20)], air.Inside.Select(p => (p.Id, p.Shown!.Value)));
        Assert.Equal(5, air.Shown);
    }

    // Risk 2: the plan of another flight.

    [Fact]
    public void Risk_2_a_plan_read_after_off_blocks_is_not_counted_with()
    {
        // The book holds one plan a flight, so what the one before it said is gone.
        var view = Of(With(Row(), f => f with { PlanTimes = f.PlanTimes! with { PickedAt = At(41) } }));
        Assert.All(view.Parts, p => Assert.Equal(EveningAccount.PlanReadLate, p.Reason));
        Assert.Equal((null, 40), (view.AtStand, view.Evening));
        Assert.Equal(15, Of(With(Row(), f => f with { PlanTimes = f.PlanTimes! with { PickedAt = At(40) } })).AtStand);
    }

    [Fact]
    public void Risk_2_values_kept_from_another_plan_do_not_cut_the_air()
    {
        var air = Part(Of(With(Row(), f => f with { Metrics = Air(64, 72, 70) })), EveningAccount.Air);
        Assert.Equal((5, Reasons.NoPlanTimes), (air.Shown, air.Whole));
        Assert.Empty(air.Inside);
    }

    [Fact]
    public void Risk_2_a_newer_plan_in_the_evening_is_marked() =>
        Assert.Equal([20d], Of(With(Row(), f => f with { Evening = EveningFacts.None with { PlanPicked = [At(5), At(20)] } })).NewPlanAt);

    // Risk 3: midnight and the plan's day.

    [Fact]
    public void Risk_3_an_evening_over_midnight_has_the_same_minutes()
    {
        // Day0 is 18:00Z: each of the moments falls once on the other side of midnight.
        var plain = Of(Row(Boarding(10, 30), Pushback(39, 44)));
        foreach (var late in new[] { 320d, 340, 350, 356 })
        {
            DateTimeOffset? Later(DateTimeOffset? at) => at?.AddMinutes(late);
            var view = Of(With(Row([.. new[] { Boarding(10, 30), Pushback(39, 44) }.Select(r => r with { From = Later(r.From), To = Later(r.To) })]), f => f with
            {
                StartAt = Later(f.StartAt), OffBlocks = Later(f.OffBlocks), TakeOff = Later(f.TakeOff), Landed = Later(f.Landed), OnBlocks = Later(f.OnBlocks),
                PlanTimes = new(f.PlanTimes!.PickedAt.AddMinutes(late), Later(f.PlanTimes.OffBlocks), Later(f.PlanTimes.TakeOff), Later(f.PlanTimes.Landing), Later(f.PlanTimes.OnBlocks)),
            }));
            Assert.Equal(Shown(plain.Parts), Shown(view.Parts));
            Assert.Equal(Shown(plain.Steps), Shown(view.Steps));
            Assert.Equal((plain.AtStand, plain.Pushback), (view.AtStand, view.Pushback));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Risk_3_a_plan_for_another_day_has_no_difference_at_the_stand_and_its_other_parts_are_right(int days)
    {
        var view = Of(With(Row(), f => f with
        {
            PlanTimes = new(At(5), f.PlanTimes!.OffBlocks!.Value.AddDays(days), f.PlanTimes.TakeOff!.Value.AddDays(days),
                f.PlanTimes.Landing!.Value.AddDays(days), f.PlanTimes.OnBlocks!.Value.AddDays(days)),
        }));
        Assert.Equal([null, 4, 5, 1], Shown(view.Parts));
        Assert.Equal((EveningAccount.PlanOfAnotherDay, null), (view.Parts[0].Reason, view.AtStand));
    }

    // Risk 4: a go-around is told as the wind or as the rest.

    [Fact]
    public void Risk_4_a_go_around_leaves_the_air_whole()
    {
        // 12 of the 70 min were the go-around: the air time leaves them out.
        var view = Of(With(Row(), f => f with { Metrics = Air(65, 60, 58, 1) }));
        var air = Part(view, EveningAccount.Air);
        Assert.Equal((5, EveningAccount.GoAround, 15), (air.Shown, air.Whole, view.AtStand));
        Assert.Empty(air.Inside);
    }

    [Fact]
    public void Risk_4_where_it_cant_be_told_whether_there_was_one_the_air_is_whole_too()
    {
        foreach (var metrics in new[] { Air(65, 72, 70, null), Air(65, null, 70), Air(65, 72, null), [] })
        {
            var air = Part(Of(With(Row(), f => f with { Metrics = metrics })), EveningAccount.Air);
            Assert.Equal((5, Reasons.NotRecorded), (air.Shown, air.Whole));
            Assert.Empty(air.Inside);
        }
    }

    // Risk 5: a minute counts twice.

    [Fact]
    public void Risk_5_catering_inside_the_boarding_and_fuel_across_both_count_each_minute_once()
    {
        // From 10 to 32 at least one ran: 22 min, where the three lengths are 20, 8 and 12.
        var view = Of(Row(Boarding(10, 30), Catering(15, 23), Fuel(20, 32)));
        Assert.Equal([0, 0, 22, 0, 18], Shown(view.Steps));
        Assert.Equal([(StandService.Boarding, 20), (StandService.Fuel, 12), (StandService.Catering, 8)], view.Services.Select(s => (s.Service, s.Minutes!.Value)));
        Assert.Equal((EveningAccount.Services, 15, true), (view.Largest, view.AtStand, view.ServicesOverlap));
        // Two that touch and two apart.
        view = Of(Row(Boarding(10, 20), Fuel(20, 25), Catering(30, 35)));
        Assert.Equal((20, false), (Step(view, EveningAccount.Services), view.ServicesOverlap));
    }

    [Fact]
    public void Risk_5_a_service_that_ran_twice_counts_the_minutes_of_its_runs_and_not_those_between()
    {
        // 6 min and 3 min of boarding, 22 min apart: 9, not 31. The fuel ran beside the second.
        var view = Of(Row(Boarding(2, 8), Boarding(30, 33), Fuel(31, 35)));
        Assert.Equal([0, 0, 11, 0, 29], Shown(view.Steps));
        Assert.Equal([new(StandService.Boarding, 9, 2, 2), new(StandService.Fuel, 4, 1, 1), new(StandService.Catering, null, null, 0)], view.Services);
        // Fuel again after a return to the stand: the way out and back is no fuel, and off blocks was before it.
        view = Of(Row(Fuel(20, 30), Fuel(48, 52), Pushback(39, 42), Pushback(50, 53)));
        Assert.Equal((10, 14, 5), (Step(view, EveningAccount.Services), view.Services[1].Minutes, view.Pushback));
        // Each half minute is added before the rounding.
        Assert.Equal(1, Of(Row(Boarding(2, 2.5), Boarding(30, 30.5))).Services[0].Minutes);
    }

    [Fact]
    public void A_service_with_a_run_that_was_not_seen_whole_has_no_length_and_says_how_many_were()
    {
        var view = Of(Row(Boarding(2, 8), Boarding(20, null), Boarding(30, 33), Pushback(41, 43), Pushback(45, null)));
        Assert.Equal((new ServiceLength(StandService.Boarding, null, 3, 2), true), (view.Services[0], view.Services[0].Counted));
        Assert.Equal((9, null), (Step(view, EveningAccount.Services), view.Pushback));
        // Too many to be told: not even how many.
        view = Of(Row(Boarding(null, null) with { Run = ServiceWatch.MaxRuns + 1 }));
        Assert.Equal((new ServiceLength(StandService.Boarding, null, null, 0), (int?)null), (view.Services[0], Step(view, EveningAccount.Services)));
    }

    [Fact]
    public void Risk_5_a_service_beside_another_step_takes_nothing_from_it()
    {
        var evening = EveningFacts.None with
        {
            PlanPressed = [At(12)], PlanPicked = [At(16)], Asks = [new("makePlan", "ask", At(20), At(24), null, null)],
            Tools = [new("msfs2024", "running", null, At(2), At(0), null, null, null)],
        };
        BookRow Flown(params ServiceRow[] services) => With(Row(services), f => f with { Evening = evening, FirstSampleAt = At(8) });
        var without = Of(Flown());
        var view = Of(Flown(Boarding(10, 30)));
        Assert.Equal([4, 6, null, 4, 26], Shown(without.Steps));
        // 20 min, less the 4 of wayPoint's step and the 4 of the pilot's.
        Assert.Equal([4, 6, 12, 4, 14], Shown(view.Steps));
        Assert.Equal(20, view.Services[0].Minutes);
        // The pieces lie end to end, so the step of a minute is the same one that is counted.
        var pieces = EveningAccount.Split(Flown(Boarding(10, 30)).Flight);
        Assert.Equal((0d, 40d), (pieces[0].From, pieces[^1].To));
        Assert.All(pieces.Zip(pieces.Skip(1)), p => Assert.Equal(p.First.To, p.Second.From));
        // Today's page has its four kinds as before.
        Assert.DoesNotContain(Evenings.Split(Flown(Boarding(10, 30)).Flight), p => p.Kind == EveningAccount.Services);
    }

    [Fact]
    public void Risk_5_a_service_before_Dispatch_or_after_off_blocks_counts_only_in_between()
    {
        var view = Of(Row(Boarding(-10, 5), Fuel(38, 45)));
        Assert.Equal((7, 33), (Step(view, EveningAccount.Services), Step(view, Evenings.Unknown)));
        Assert.Equal([15, 7, null], view.Services.Select(s => s.Minutes));
    }

    [Theory]
    // It starts 2 min before off blocks: those stay where they were.
    [InlineData(38, 44, 4)]
    [InlineData(41, 46, 5)]
    // Its end after the take-off is no part of taxi out.
    [InlineData(41, 60, 13)]
    [InlineData(30, 39, null)]
    public void Risk_5_the_pushback_is_told_inside_taxi_out(double from, double to, int? minutes)
    {
        var (without, view) = (Of(Row(Boarding(10, 30))), Of(Row(Boarding(10, 30), Pushback(from, to))));
        Assert.Equal(minutes, view.Pushback);
        Assert.Equal(without.Parts.Select(p => (p.Shown, p.Took)), view.Parts.Select(p => (p.Shown, p.Took)));
        Assert.Equal(Shown(without.Steps), Shown(view.Steps));
    }

    // What can't be told.

    [Fact]
    public void A_service_that_was_not_seen_from_start_to_end_has_no_length_and_is_not_counted()
    {
        // Never called and never read look the same: neither says 0 min.
        var view = Of(Row(Boarding(10, 30), Fuel(12, null), Catering(null, 38), Pushback(41, null)));
        Assert.Equal([(StandService.Boarding, 20, true), (StandService.Fuel, null, false), (StandService.Catering, (int?)null, false)],
            view.Services.Select(s => (s.Service, s.Minutes, s.Counted)));
        Assert.Equal((20, 20, null), (Step(view, EveningAccount.Services), Step(view, Evenings.Unknown), view.Pushback));
        Assert.Null(Of(Row(Pushback(null, 44))).Pushback);
    }

    [Fact]
    public void Without_a_service_the_step_cant_be_told_and_its_minutes_stay_not_told_apart()
    {
        foreach (var (services, why) in new (ServiceRow[], string)[] { ([], Reasons.NotRecorded), ([Boarding(10, null)], EveningAccount.NoEnd), ([Boarding(null, 30)], Reasons.NoTimes), ([Pushback(39, 44)], Reasons.NotRecorded), ([new(ServiceSource.Loading, null, At(1d), At(20d), "Loads")], Reasons.NotRecorded) })
            foreach (var old in new[] { false, true })
            {
                var view = Of(With(Row(services), f => f with { ServicesNotKept = old }));
                Assert.Equal([0, 0, null, 0, 40], Shown(view.Steps));
                Assert.Equal(old ? EveningAccount.NotKept : why, view.Steps[2].Reason);
                Assert.Equal(Evenings.Unknown, view.Largest);
                Assert.All(view.Services, s => Assert.Null(s.Minutes));
            }
    }

    [Fact]
    public void A_part_that_cant_be_told_leaves_the_others_and_no_sum()
    {
        void Check(Func<LogbookFlight, LogbookFlight> change, string reason, params int?[] shown)
        {
            var view = Of(With(Row(), change));
            Assert.Equal(shown, Shown(view.Parts));
            Assert.All(view.Parts.Where(p => p.Shown is null), p => Assert.Equal(reason, p.Reason));
            Assert.Null(view.AtStand);
        }
        Check(f => f with { TakeOff = null }, Reasons.NoTimes, 5, null, null, 1);
        Check(f => f with { OnBlocks = null }, Reasons.NoTimes, 5, 4, 5, null);
        Check(f => f with { OffBlocks = null }, Reasons.NoTimes, null, null, 5, 1);
        Check(f => f with { PlanTimes = f.PlanTimes! with { Landing = null } }, Reasons.NoPlanTimes, 5, 4, null, null);
        Check(f => f with { PlanTimes = null }, Reasons.NoPlanTimes, null, null, null, null);
        Check(f => f with { PlanTimes = null, HasPlan = false }, Reasons.NoPlan, null, null, null, null);
        Check(f => f with { PlanTimes = null, PlanUnread = true }, Reasons.PlanUnread, null, null, null, null);
        // No Dispatch: no steps, and the four parts all the same.
        var picked = Of(With(Row(Boarding(10, 30)), f => f with { StartAt = null }));
        Assert.Equal((null, null, 15), (picked.Evening, picked.Largest, picked.AtStand));
    }

    [Fact]
    public void A_diversion_has_no_difference_at_the_stand()
    {
        var view = Of(Row() with { To = null, ToReason = "endedElsewhere" });
        Assert.Equal([5, 4, null, null], Shown(view.Parts));
        Assert.Equal((null, "endedElsewhere", 70), (view.AtStand, view.Parts[2].Reason, view.Parts[2].Took));
    }

    // From the stored flight.

    [Fact]
    public void A_stored_flight_with_a_pause_in_the_air_adds_up_from_its_own_values()
    {
        var script = Script.TakeOff().Stage(S.Cruise).Hold(300).Pause(120).Hold(300).Stage(S.Descent).Approach(500).Land();
        script.Stage(S.OnStand);
        var flown = script.Done;
        var summary = Flown.Plan;
        var off = flown.Flight.Stages[0].At!.Value;
        summary = summary with { Times = summary.Times with { EstOut = off.AddMinutes(-3), EstOff = off.AddMinutes(1), EstOn = off.AddMinutes(16), EstIn = off.AddMinutes(20) } };
        var stored = flown.Flight with
        {
            Start = new("justFly", "XEXA", "XEXB", off.AddMinutes(-30)),
            Services = [new(ServiceSource.Handling, StandService.Boarding, off.AddMinutes(-20), off.AddMinutes(-8))],
        };
        LogbookFlight Read(DateTimeOffset picked, DateTimeOffset? since) => LogbookFlight.From(stored, summary, new(null, null),
            FlightMetrics.From(stored, flown.Rows, flown.Events, summary), flown.Events, NetworkRows.None, FlightPlugins.None, picked, since);

        var view = Of(new BookRow(Read(off.AddMinutes(-10), null)) { To = "XEXB" });
        var air = Part(view, EveningAccount.Air);
        Assert.Equal((3, 2), (view.Parts[0].Shown, air.Inside.Single(p => p.Id == EveningAccount.Paused).Shown));
        Assert.Equal([EveningAccount.Wind, EveningAccount.Rest, EveningAccount.Paused], air.Inside.Select(p => p.Id));
        Assert.Equal((30, 12), (view.Evening, Step(view, EveningAccount.Services)));

        // The moment the plan was read, and from when services were kept, reach the account.
        Assert.Equal(EveningAccount.PlanReadLate, Of(new BookRow(Read(off.AddMinutes(1), null)) { To = "XEXB" }).Parts[0].Reason);
        Assert.Equal((false, true, false), (Read(off, null).ServicesNotKept, Read(off, stored.StartedAt.AddDays(1)).ServicesNotKept, Read(off, stored.StartedAt).ServicesNotKept));
    }
}
