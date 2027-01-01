using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>A level change in cruise against the descent.</summary>
public partial class StageDetectorTests
{
    /// <summary>
    /// A flight from the stand, told in words. A number is the flight level it goes to, "=150" holds it for 150 seconds.
    /// "loss5" are 5 seconds without a pressure altitude, on the way to the next word or in it. The place: "far" 610 NM to go, "nm150" that many, "tod" past the top of descent, "off" not on the route. "plan340" has that level planned.
    /// </summary>
    private sealed class Evening
    {
        private readonly List<(int T, double Feet)> _flown = [];
        private readonly List<string> _rows = [];
        private RouteAhead? _ahead;
        private double? _planned;
        private double _feet = 500, _fpm = 2000, _ground;
        private bool _slew, _unread, _indicated;
        private int _t, _loss;

        public StageDetector Detector { get; private set; } = new(new StageRules());
        /// <summary>The stages after the taxi out. A descent has the level its time stands for, and the one it was told at.</summary>
        public IReadOnlyList<string> Rows => _rows;
        public List<StageChange> Changes { get; } = [];

        public Evening(string words)
        {
            for (var i = 0; i < 15; i++) Give(Ground(i < 5 ? 0 : 10, i >= 5, lon: -25 + _t * 1e-5) with { PressureAltitudeFt = words.StartsWith("indicated") ? null : 500 }, false);
            _rows.Clear();
            Fly(words);
        }

        public Evening Fly(string words)
        {
            foreach (var word in words.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Do(word);
            return this;
        }

        private static double Number(string word, int from) => double.Parse(word[from..], CultureInfo.InvariantCulture);

        private void Do(string word)
        {
            // "tod4" is 4 NM before the top of descent; "notod" is a plan that has none.
            if (word is "far" or "tod" or "notod") _ahead = new(610, word == "far", true, word switch { "far" => 500, "tod" => 0, _ => null });
            else if (word == "tod4") _ahead = new(114, true, true, 4);
            else if (word.StartsWith("nm")) _ahead = new(Number(word, 2), true, true, Number(word, 2) / 2);
            else if (word == "off") _ahead = null;
            else if (word.StartsWith("plan")) _planned = Number(word, 4) * 100;
            else if (word.StartsWith("ground")) _ground = Number(word, 6);
            else if (word is "unread" or "read") _unread = word == "unread";
            else if (word is "slew" or "noslew") _slew = word == "slew";
            else if (word is "indicated" or "pressure") _indicated = word == "indicated";
            else if (word.StartsWith("loss")) _loss = (int)Number(word, 4);
            else if (word.StartsWith("fpm")) _fpm = Number(word, 3);
            else if (word.StartsWith("gap")) _t += (int)Number(word, 3);
            else if (word is "save" or "old") Restart(word == "old");
            else if (word.StartsWith("pause")) for (var i = 0; i < Number(word, 5); i++) Air(true);
            else if (word[0] == '=') for (var i = 0; i < Number(word, 1); i++) Air();
            else
            {
                var (from, to) = (_feet, Number(word, 0) * 100);
                var seconds = (int)Math.Ceiling(Math.Abs(to - from) / _fpm * 60);
                for (var i = 1; i <= seconds; i++)
                {
                    _feet = from + (to - from) * i / seconds;
                    Air();
                }
            }
        }

        private void Restart(bool old)
        {
            var json = JsonSerializer.SerializeToNode(Detector.Save())!.AsObject();
            if (old) foreach (var name in new[] { "Held", "Top", "Below", "Leaving" }) Assert.True(json.Remove(name));
            Detector = StageDetector.Restore(json.Deserialize<DetectorState>()!, new StageRules());
            _t += 60;
        }

        private void Air(bool paused = false) => Give(Support.Air(_feet, _t, _feet - _ground) with
        {
            HeightAboveGroundFt = _unread ? null : _feet - _ground, Slew = _slew,
            PressureAltitudeFt = _indicated || _loss-- > 0 ? null : _feet, AltitudeFt = _feet * 1.04,
        }, paused);

        private void Give(SimSample sample, bool paused)
        {
            _flown.Add((_t, _feet));
            foreach (var change in Detector.Process(At(_t), sample, paused, ahead: _ahead, plannedFt: _planned))
            {
                Changes.Add(change);
                _rows.Add(change.Stage != S.Descent ? change.Stage?.ToString() ?? "-" : $"Descent:{(change.At is { } at ? Level(_flown.Last(f => At(f.T) <= at).Feet) : "?")}>{Level(_feet)}");
            }
            _t++;
        }

        private static string Level(double feet) => Math.Round(feet / 100).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The rows as they are expected, each descent within 400 ft of its two levels.</summary>
    private static void Gives(string expected, Evening evening)
    {
        var (want, got) = (expected.Split(' '), evening.Rows);
        var said = $"expected {expected}, got {string.Join(' ', got)}";
        Assert.True(want.Length == got.Count, said);
        foreach (var (a, b) in want.Zip(got))
        {
            if (!a.Contains(':')) { Assert.True(a == b, said); continue; }
            var (x, y) = (a.Split(':', '>'), b.Split(':', '>'));
            Assert.True(x[0] == y[0], said);
            for (var i = 1; i <= 2; i++) Assert.True(x[i] == y[i] || (x[i] != "?" && y[i] != "?" && Math.Abs(int.Parse(x[i]) - int.Parse(y[i])) <= 4), said);
        }
    }

    [Theory]
    [InlineData("far 360 =150 403.5 360 =1800", "Climb Cruise")]
    [InlineData("far 360 =150 403.5 =150 360 =1800", "Climb Cruise")]
    [InlineData("far 360 =150 403.5 380 save 360 =1800", "Climb Cruise")]
    [InlineData("off 360 =150 403.5 360 =1800", "Climb Cruise Climb Cruise")]
    [InlineData("off 360 =150 403.5 =150 360 =1800", "Climb Cruise Climb Cruise")]
    public void A_level_change_far_from_the_top_of_descent_never_shows_descent(string flown, string rows) => Gives(rows, new(flown));

    [Theory]
    [InlineData("far")]
    [InlineData("off")]
    public void An_emergency_descent_that_levels_low_stays_the_descent(string place)
    {
        var evening = new Evening($"{place} ground5000 360 =150 fpm6000 100 =1800");
        Gives("Climb Cruise Descent:347>310", evening);
        evening.Fly("fpm2000 150 =150");
        Gives("Climb Cruise Descent:347>310 Climb", evening);
        evening.Fly("350 =150");
        Gives("Climb Cruise Descent:347>310 Climb Cruise", evening);
    }

    [Theory]
    // Far out.
    [InlineData("nm250 360 =150 100", "Climb Cruise Descent:347>310")]
    [InlineData("far 360 =150 340 =150 320 =150 300 =150", "Climb Cruise Descent:307>307")]
    [InlineData("far 360 =150 off 340 =150 100 =150", "Climb Cruise Descent:327>310")]
    [InlineData("far 340 =150 360 =150 380 =150 350 =150 320", "Climb Cruise Descent:337>330")]
    [InlineData("far 280 =150 360 =150 280 =150 260", "Climb Cruise Descent:267>267")]
    [InlineData("far 360 =150 fpm8000 345 =40 360 =150", "Climb Cruise")]
    // From a height it held no level at.
    [InlineData("far 200 =150 380 200", "Climb Cruise Descent:370>330")]
    [InlineData("nm150 360 =150 403.5 360 =150", "Climb Cruise Descent:393>393")]
    [InlineData("far 200 =150 270 150", "Climb Cruise Descent:260>180")]
    [InlineData("off 380 200", "Climb Descent:370>330")]
    [InlineData("off 360 =150 403.5 360 fpm130 361 nm150 365", "Climb Cruise Climb Descent:393>363")]
    // Near, past the top of descent, or a height that can't be read: at once, and it stays.
    [InlineData("nm150 360 =150 340 =150 320 =150", "Climb Cruise Descent:347>347")]
    [InlineData("nm150 360 =150 150 nm60 =900 15", "Climb Cruise Descent:347>347 Approach")]
    [InlineData("tod 360 =150 340 =300", "Climb Cruise Descent:352>352")]
    [InlineData("far 360 =150 unread 340 =300", "Climb Cruise Descent:347>347")]
    [InlineData("far 360 =150 403.5 360 =150 nm150 100", "Climb Cruise Descent:347>347")]
    [InlineData("far 360 =150 343 nm150 330", "Climb Cruise Descent:347>343")]
    [InlineData("far 360 =150 340 =150 nm100 =600", "Climb Cruise")]
    [InlineData("far 360 =150 340 =150 nm100 =600 320", "Climb Cruise Descent:327>327")]
    // Low cruises.
    [InlineData("plan140 far 140 =150 100 =150", "Climb Cruise")]
    [InlineData("plan140 far ground1000 140 =150 100 =150", "Climb Cruise Descent:127>110")]
    [InlineData("plan100 far ground500 100 =150 70 =300", "Climb Cruise Descent:87>87")]
    // The way back needs the full time at a level.
    [InlineData("far 360 =150 unread 340 read =100", "Climb Cruise Descent:347>347")]
    [InlineData("far 360 =150 unread 340 read =150", "Climb Cruise Descent:347>347 Cruise")]
    [InlineData("nm150 ground500 360 =150 15 40 =300 10", "Climb Cruise Descent:347>347 Approach Climb Descent:30>30 Approach")]
    // Readings that say less.
    [InlineData("far 360 =150 345 pause600 =10 360 =150", "Climb Cruise")]
    [InlineData("indicated far 360 =150 343 pressure 320", "Climb Cruise Descent:347>343")]
    [InlineData("far 360 =150 343 gap1900 300 =300", "Climb Cruise - Descent:?>334")]
    [InlineData("far 360 =150 slew 340 =300", "Climb Cruise")]
    [InlineData("far 360 =150 slew 340 =10 noslew =300 tod 320", "Climb Cruise Descent:330>330")]
    [InlineData("far 360 =150 slew 10 =10 noslew =300 30", "Climb Cruise")]
    [InlineData("far 100 slew 360 =400 noslew =100", "Climb")]
    [InlineData("far 100 slew 360 =400 noslew =310", "Climb Cruise")]
    public void A_way_down_is_the_descent_when_it_leaves_the_cruise_levels_or_can_be_nothing_else(string flown, string rows) => Gives(rows, new(flown));

    [Theory]
    [InlineData("plan360 far 404 341 360 =150")]
    [InlineData("plan360 far 404 360 =150")]
    [InlineData("plan360 far 364 356 360 =150")]
    [InlineData("plan360 far 355 341 360 =150")]
    [InlineData("plan360 far 404 330 =310")]
    public void Back_down_to_the_planned_level_before_any_cruise_is_still_the_climb(string flown) => Gives("Climb Cruise", new(flown));

    [Theory]
    [InlineData("plan360 far 404 100", "Climb Descent:394>310")]
    [InlineData("plan360 far 404 fpm6000 100", "Climb Descent:394>310")]
    [InlineData("plan360 far 404 315 =150", "Climb Descent:394>315")]
    // At the latest 10,000 ft under the highest point.
    [InlineData("plan300 far 360 200", "Climb Descent:350>260")]
    public void A_way_down_from_above_the_planned_level_is_the_descent_well_under_it(string flown, string rows) => Gives(rows, new(flown));

    [Theory]
    // The planned level was never passed, or lies too far under the flight to say anything.
    [InlineData("plan360 far 250 100", "Climb Descent:240>200")]
    [InlineData("plan360 far 340 200", "Climb Descent:330>290")]
    [InlineData("plan100 far 360 200", "Climb Descent:350>310")]
    [InlineData("plan270 far 360 200", "Climb Descent:350>310")]
    // No plan, off the route, near or past the top of descent, low, or a height that can't be read.
    [InlineData("far 404 341 360 =150", "Climb Descent:394>354 Climb Cruise")]
    [InlineData("plan360 off 404 341 360 =150", "Climb Descent:394>354 Climb Cruise")]
    [InlineData("plan360 nm150 404 360 =150", "Climb Descent:394>394")]
    [InlineData("plan360 tod 404 360 =150", "Climb Descent:394>394")]
    [InlineData("plan120 far ground5000 140 110", "Climb Descent:130>130")]
    [InlineData("plan360 far unread 404 360 =150", "Climb Descent:394>394")]
    // After a first cruise the levels held count.
    [InlineData("plan380 far 360 =150 404 200", "Climb Cruise Descent:394>314")]
    [InlineData("plan380 far 360 =150 off 420 far 200", "Climb Cruise Climb Descent:410>330")]
    public void Elsewhere_the_planned_level_holds_no_descent_back(string flown, string rows) => Gives(rows, new(flown));

    [Theory]
    // A level-off on the way up.
    [InlineData("41 =290", "Climb")]
    [InlineData("41 =290 360 =150", "Climb Cruise")]
    [InlineData("plan360 200 =290", "Climb")]
    [InlineData("plan360 338 =290", "Climb")]
    [InlineData("fpm9000 360 =290", "Climb")]
    [InlineData("99 =270 95 =200", "Climb")]
    // A cruise, also of a short or low flight, and one the plan has at another level.
    [InlineData("plan360 342 =150", "Climb Cruise")]
    [InlineData("plan360 378 =150", "Climb Cruise")]
    [InlineData("plan60 60 =150", "Climb Cruise")]
    [InlineData("41 =310", "Climb Cruise")]
    [InlineData("plan360 60 =310", "Climb Cruise")]
    [InlineData("fpm1000 120 =150", "Climb Cruise")]
    // Near the field and the ground it is none, however long, but where one of the two is far below or not read.
    [InlineData("ground500 14 =1800", "Climb")]
    [InlineData("plan30 ground500 14 =400", "Climb")]
    [InlineData("fpm60000 ground500 15 =310", "Climb")]
    [InlineData("fpm60000 ground500 15.1 =310", "Climb Cruise")]
    [InlineData("ground500 20 =310", "Climb Cruise")]
    [InlineData("ground500 20 =310 13 =900", "Climb Cruise")]
    [InlineData("ground500 unread 14 =310", "Climb Cruise")]
    [InlineData("ground-2000 14 =310", "Climb Cruise")]
    public void The_first_level_is_the_cruise_near_the_planned_one_or_high_and_late_or_held_long(string flown, string rows) => Gives(rows, new(flown));

    [Theory]
    [InlineData("plan360 far 360 =35", "Climb Cruise")]
    [InlineData("plan360 off 360 =35", "Climb Cruise")]
    [InlineData("plan360 far 358 =35", "Climb Cruise")]
    // A real way down after it has its own time.
    [InlineData("plan360 far 404 341 360 =35 100", "Climb Cruise Descent:350>310")]
    // 250 ft up and down, each way.
    [InlineData("plan360 far fpm400 360 362.5 357.5 362.5 357.5 362.5 357.5 360 =60", "Climb Cruise")]
    // Past the planned top of climb a climb from it is no second one; before it, or off the route, it is.
    [InlineData("plan360 far 360 =45 404 =150", "Climb Cruise")]
    [InlineData("plan360 off 360 =45 404 =150", "Climb Cruise Climb Cruise")]
    public void At_the_planned_level_the_cruise_is_told_after_half_a_minute(string flown, string rows) => Gives(rows, new(flown));

    [Theory]
    // Another level, no plan, and low over the field and the ground.
    [InlineData("plan360 far 356 =100", "Climb")]
    [InlineData("far 360 =35", "Climb")]
    [InlineData("41 =35", "Climb")]
    [InlineData("plan14 ground500 14 =100", "Climb")]
    // Passed, or left again at once.
    [InlineData("plan360 far fpm900 404", "Climb")]
    [InlineData("plan360 far fpm900 368 355", "Climb")]
    [InlineData("plan360 far 360 =20 404 =310", "Climb Cruise")]
    // A restart starts the half minute anew.
    [InlineData("plan360 far 360 =20 save =20", "Climb")]
    [InlineData("plan360 far 360 =20 save =60", "Climb Cruise")]
    public void Passing_the_planned_level_or_holding_another_for_half_a_minute_is_no_cruise(string flown, string rows) => Gives(rows, new(flown));

    [Theory]
    [InlineData("plan360 tod4 360 =150 340", "Climb Cruise Descent:352>352")]
    [InlineData("plan360 nm10 360 =150 340", "Climb Cruise Descent:352>352")]
    [InlineData("plan360 tod4 360 =35 340", "Climb Cruise Descent:352>352")]
    // Farther before it, or with a plan that has none.
    [InlineData("plan360 nm150 360 =150 340", "Climb Cruise Descent:347>347")]
    [InlineData("plan360 notod 360 =150 340", "Climb Cruise Descent:347>347")]
    // Off the route and far out 2,000 ft down may be another level.
    [InlineData("off 360 =150 340 =300", "Climb Cruise")]
    [InlineData("far 360 =150 340 =150", "Climb Cruise")]
    // A dip, a level 500 ft lower, and from above the level in the climb or in a climb that held none.
    [InlineData("plan360 tod4 360 =150 353 360 =60", "Climb Cruise")]
    [InlineData("plan360 tod4 360 =150 355 =150", "Climb Cruise")]
    [InlineData("plan360 tod4 366 360 =150", "Climb Cruise")]
    // The same right after the cruise is told.
    [InlineData("plan360 tod4 360 =35 353 360 =150", "Climb Cruise")]
    [InlineData("plan360 tod4 360 =35 355 =150", "Climb Cruise")]
    [InlineData("plan360 tod4 362 360 =35 355 =60", "Climb Cruise")]
    [InlineData("plan360 tod4 360 =150 404 396 =150", "Climb Cruise")]
    public void Near_the_planned_top_of_descent_the_descent_is_told_sooner(string flown, string rows) => Gives(rows, new(flown));

    [Fact]
    public void A_cruise_told_late_began_with_its_level()
    {
        var cruise = new Evening("41 =310").Changes[^1];
        Assert.Equal((S.Cruise, StageBasis.Observed), (cruise.Stage, cruise.Basis));
        Assert.InRange((cruise.At!.Value - At(0)).TotalSeconds, 100, 125);
    }

    [Fact]
    public void The_cruise_after_a_climb_over_the_planned_level_is_told_once_level_with_the_second_it_began()
    {
        var evening = new Evening("plan360 far 404 341 360 =20");
        Assert.DoesNotContain(evening.Changes, c => c.Stage == S.Cruise);
        evening.Fly("=15");
        Assert.Equal(new StageChange(S.Cruise, At(1448), StageBasis.Observed), evening.Changes[^1]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(100_000)]
    public void Without_a_pressure_altitude_a_level_change_stays_one_and_a_descent_is_told_as_soon(int seconds)
    {
        Gives("Climb Cruise", new($"far 360 =150 403.5 392 loss{seconds} 360 =300"));
        Gives("Climb Cruise", new($"far 360 =150 403.5 380 loss{seconds} 360 =300"));
        Gives("Climb Cruise", new($"far 360 =150 403.5 360 =60 loss{seconds} =300"));
        Gives("Climb Cruise Descent:347>310", new($"far 360 =150 343 loss{seconds} 100"));
        Gives("Climb Cruise Descent:347>347", new($"nm150 360 =150 355 loss{seconds} 330"));
    }

    [Theory]
    [InlineData("far 360 =150 343 | 100", "Climb Cruise Descent:347>310")]
    [InlineData("far 380 =150 340 =150 | 300", "Climb Cruise Descent:330>330")]
    [InlineData("far 360 =150 403.5 =150 | 360 =300", "Climb Cruise")]
    [InlineData("far 360 =150 unread 340 read | =150", "Climb Cruise Descent:347>347 Cruise")]
    [InlineData("plan360 far 404 380 | 341 360 =150", "Climb Cruise")]
    [InlineData("plan360 far 404 380 | 100", "Climb Descent:394>310")]
    [InlineData("plan360 tod4 360 =150 357 | 340", "Climb Cruise Descent:350>350")]
    public void A_restart_neither_loses_nor_doubles_a_level_change(string flown, string rows)
    {
        Gives(rows, new(flown.Replace("| ", "")));
        Gives(rows, new(flown.Replace("|", "save")));
    }

    [Fact]
    public void A_state_without_the_highest_level_takes_its_last_one()
    {
        var evening = new Evening("far 360 =150 unread 340 read old =150");
        Gives("Climb Cruise Descent:347>347 Cruise", evening);
        Assert.Equal(new StageChange(S.Cruise, null, StageBasis.Observed), evening.Changes[^1]);
    }

    [Fact]
    public void After_a_landing_the_levels_of_the_leg_before_count_no_more()
    {
        var f = new Flyer().TakeOff(36000).Level(150, 36000).Change(36000, 700).Taxi().Change(500, 10000);
        f.Detector = StageDetector.Restore(f.Detector.Save(), new StageRules());
        f.Change(10000, 20000).Level(150, 20000);
        Assert.Equal([S.TaxiIn, S.Climb, S.Cruise], f.Stages.TakeLast(3).Select(s => s!.Value));
    }
}
