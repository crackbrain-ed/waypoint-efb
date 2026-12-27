using System.Text.Json;
using WayPoint.Core.Insights;
using WayPoint.Core.Stages;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>The speed at the wheel contact and the minutes level on the way down. The field of every flight here is at 500 ft.</summary>
public class LevelInDescentTests
{
    private static Metric Told(Flown flown, string key) => flown.Metrics().Single(m => m.Key == key);

    /// <summary>
    /// The minutes level in the descent are as many as were flown so, and up to 20 seconds more for each level: at 900 ft/min that
    /// long is flown within 300 ft of it before.
    /// </summary>
    private static void Level(double minutes, Script script, int levels = 1)
    {
        var m = Told(script.Done, "descent.level");
        Assert.True(m.Value is not null, m.Reason);
        Assert.InRange(m.Value!.Value, minutes, minutes + levels * 20.5 / 60);
        Assert.Equal(("min", Confidence.Computed, "track"), (m.Unit, m.Confidence, m.Sources));
    }

    private static void CantTell(string reason, Script script)
    {
        var m = Told(script.Done, "descent.level");
        Assert.Equal((null, reason, Confidence.CantTell), (m.Value, m.Reason, m.Confidence));
    }

    private static Script Cruise(double feet = 20000) => Script.TakeOff().To(feet, 2000).Hold(600);

    /// <summary>From where it is to the runway, with the approach from 2,900 ft above it.</summary>
    private static Script Down(Script script) => script.To(3400).Stage(S.Approach).To(500).Land();

    [Fact]
    public void Risk_1_of_a_level_in_the_climb_one_3500_ft_and_one_2000_ft_above_the_runway_only_the_middle_one_counts()
    {
        Script Flight(int climb, int middle, int low) => Script.TakeOff().Hold(climb).To(20000, 2000).Hold(600)
            .To(4000).Hold(middle).To(2500).Stage(S.Approach).Hold(low).To(500).Land();
        Level(5, Flight(180, 300, 240));
        Level(0, Flight(180, 0, 240), levels: 0);
        Level(5, Flight(0, 300, 0));
    }

    [Fact]
    public void Risk_1_the_cruise_and_its_steps_down_and_up_are_not_level_in_the_descent()
    {
        Level(0, Down(Cruise()), levels: 0);
        Level(0, Down(Cruise().To(18000).Hold(900)), levels: 0);
        Level(0, Down(Cruise().To(22000).Hold(900).To(18000).Hold(300)), levels: 0);
        Level(4, Down(Cruise().To(18000).Hold(900).To(9000).Hold(240)));
    }

    [Fact]
    public void Risk_1_a_recording_that_starts_in_the_descent_or_never_saw_the_cruise_cant_tell()
    {
        // The level at 10,000 ft looks like the cruise.
        var late = new Script { Feet = 15000 };
        late.Base = late.Base with { TouchdownVelocityFps = 1, TouchdownPitchDeg = 0, TouchdownBankDeg = 0 };
        late.Stage(S.Descent, StageBasis.Inferred).To(10000).Hold(300).To(6000).Hold(300);
        CantTell("noTakeOff", Down(late));

        // Up to 15,000 ft and down again at once: the level at 12,000 ft is one on the way down.
        CantTell("noTops", Down(Script.TakeOff().To(15000, 2000).To(12000).Hold(300).To(6000).Hold(300)));
        CantTell("noTops", Down(Script.TakeOff().To(15000, 2000)));
        CantTell("gap", Down(Script.TakeOff().Silence(1200).Hold(300).To(4000).Hold(120)));
    }

    [Fact]
    public void A_level_of_a_minute_counts_and_a_shorter_one_does_not_and_two_are_added()
    {
        Level(0, Down(Cruise().To(8000).Hold(35)), levels: 0);
        Level(1, Down(Cruise().To(8000).Hold(60)));
        Level(5, Down(Cruise().To(12000).Hold(180).To(8000).Hold(120)), levels: 2);
        // Within 300 ft of one level, not on it.
        Level(3.5, Down(Cruise().To(8000).Hold(60).To(8150, 300).Hold(30).To(7950, 300).Hold(50)), levels: 2);
        // A slow descent goes through its levels.
        Level(0, Down(Cruise().To(4000, 400)), levels: 0);
    }

    [Fact]
    public void Pauses_do_not_count_and_do_not_end_a_level()
    {
        Script Paused(int seconds)
        {
            var s = Cruise().To(8000).Hold(40);
            // The sim goes on sending while it is paused, and the recorder keeps it.
            var from = s.T;
            s.Hold(seconds);
            Down(s.Hold(40));
            return seconds == 0 ? s : s.PausedBetween(from, from + seconds);
        }
        Level(80 / 60d, Paused(0));
        Assert.Equal(Told(Paused(0).Done, "descent.level").Value!.Value, Told(Paused(1800).Done, "descent.level").Value!.Value, 0.04);
    }

    [Fact]
    public void A_gap_a_raised_rate_and_slew_spoil_it_in_the_descent_and_only_a_gap_before_it()
    {
        foreach (var (reason, change) in new (string, Func<Script, Script>)[]
        {
            ("gap", s => s.Silence(30)),
            ("simRate", s => { s.Base = s.Base with { SimRate = 2 }; s.Hold(5); s.Base = s.Base with { SimRate = 1 }; return s; }),
            ("slew", s => { s.Base = s.Base with { Slew = true }; s.Hold(5); s.Base = s.Base with { Slew = false }; return s; }),
        })
        {
            CantTell(reason, Down(change(Cruise().To(8000).Hold(60)).Hold(60)));
            var before = Down(change(Cruise()).Hold(200).To(8000).Hold(120));
            if (reason == "gap") CantTell(reason, before);
            else Level(2, before);
            // Below 3,000 ft above the runway it is over.
            Level(2, change(Cruise().To(8000).Hold(120).To(3400).Stage(S.Approach).To(1500)).To(500).Land());
        }
    }

    [Fact]
    public void After_a_go_around_nothing_more_is_counted()
    {
        Level(3, Down(Cruise().To(8000).Hold(180).To(3400).Stage(S.Approach).To(1000).Stage(S.Climb).To(5000, 1800).Hold(300)));
        // Over high ground the approach begins, and is given up, higher than 3,000 ft above the runway.
        Level(3, Down(Cruise().To(8000).Hold(180).To(6000).Stage(S.Approach).To(4500).To(5500, 1800).Stage(S.Climb).To(7000, 1800).Hold(300)));
    }

    [Fact]
    public void Without_a_contact_an_altitude_or_a_way_down_it_cant_be_told()
    {
        CantTell("noTouchdown", Cruise().To(8000).Hold(120));
        CantTell("noTops", Script.TakeOff().Stage(S.Climb).To(3000).Hold(300).Stage(S.Approach).To(500).Land());
        var flown = Down(Cruise().To(8000).Hold(120)).Done;
        foreach (var without in new[] { flown.With(s => s with { PressureAltitudeFt = null }), flown.With(s => s with { AltitudeFt = null }) })
            Assert.Null(Told(without, "descent.level").Value);
    }

    [Fact]
    public void The_speed_at_the_contact_is_the_one_of_the_drawn_approach()
    {
        var s = Down(Cruise());
        var flown = s.Done.With(x => x with { IndicatedSpeedKt = x.OnGround == true && x.TouchdownVelocityFps == 2.5 ? 131.26 : 140 });
        var m = Told(flown, "landing.speed");
        Assert.Equal((131.3, "kt", Confidence.Measured, "track"), (m.Value, m.Unit, m.Confidence, m.Sources));
        var contact = flown.Rows.First(r => r.Sample.TouchdownVelocityFps == 2.5).At;
        Assert.Equal(m.Value, FinalApproach.Record(flown.Rows, contact, Reasons.NoTouchdown).TouchdownSpeedKt);

        Assert.Equal("notRecorded", Told(flown.With(x => x with { IndicatedSpeedKt = null }), "landing.speed").Reason);
        Assert.Equal("noTouchdown", Told(Cruise().Done, "landing.speed").Reason);
    }

    /// <summary>What every value of these flights was before the two were added: a number, or the reason it can't be told.</summary>
    [Fact]
    public void Risk_2_every_value_that_was_there_is_the_same()
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "fixtures", "metrics-before.jsonl"));
        Assert.Equal(3, lines.Length);
        foreach (var line in lines)
        {
            var before = JsonDocument.Parse(line).RootElement;
            var now = Flown.From(before.GetProperty("flight").GetString()!).Metrics(Flown.Plan).ToDictionary(m => m.Key);
            var values = before.GetProperty("metrics").EnumerateObject().ToList();
            Assert.True(values.Count > 40);
            Assert.All(values, v =>
            {
                if (v.Value.ValueKind == JsonValueKind.Number) Assert.Equal(v.Value.GetDouble(), now[v.Name].Value);
                else Assert.Equal((null, v.Value.GetString()), (now[v.Name].Value, now[v.Name].Reason));
            });
        }
    }
}
