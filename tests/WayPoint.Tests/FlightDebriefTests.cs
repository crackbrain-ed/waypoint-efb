using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

public class FlightDebriefTests
{
    /// <summary>One sample a second, with the stage rows given by hand.</summary>
    private sealed class Script
    {
        private readonly List<TrackRow> _rows = [];
        public readonly StoredFlight Flight = new() { Id = "a", Source = "real", StartedAt = At(0), Status = FlightStatus.Completed };
        public int T;
        private double _feet = 500;

        public Script Stage(S stage, StageBasis basis = StageBasis.Observed)
        {
            Flight.Stages.Add(new(Flight.Stages.Count, stage, At(T), basis, At(T), 0));
            return this;
        }

        private void Add(SimSample sample, bool paused = false) => _rows.Add(new(_rows.Count, At(T++), paused, 0, sample));

        public Script Ground(int seconds)
        {
            for (var i = 0; i < seconds; i++) Add(Support.Ground());
            return this;
        }

        public Script Hold(int seconds, bool paused = false)
        {
            for (var i = 0; i < seconds; i++) Add(Support.Air(_feet, T), paused);
            return this;
        }

        public Script To(double feet, double perSecond = 30)
        {
            while (Math.Abs(feet - _feet) > 0.5)
            {
                _feet += Math.Clamp(feet - _feet, -perSecond, perSecond);
                Add(Support.Air(_feet, T));
            }
            return this;
        }

        public Script Silence(int seconds) { T += seconds; return this; }

        public Script NoAltitude(int seconds)
        {
            for (var i = 0; i < seconds; i++) Add(Support.Air(_feet, T) with { AltitudeFt = null, PressureAltitudeFt = null });
            return this;
        }

        public DebriefView Debrief() => FlightDebrief.From(Flight, _rows);
    }

    private static Script TakeOff() => new Script().Stage(S.TaxiOut).Ground(10).Stage(S.Climb);
    private static DebriefView Landed(Script s) => s.Stage(S.TaxiIn).Ground(10).Debrief();
    private static (DateTimeOffset?, DateTimeOffset?) Tops(DebriefView d) => (d.TopOfClimbAt, d.TopOfDescentAt);

    [Fact]
    public void The_tops_are_the_start_and_the_end_of_the_cruise()
    {
        var s = TakeOff().To(20000);
        var level = s.T;
        s.Hold(300);
        var leaving = s.T - 1;
        var d = Landed(s.Stage(S.Descent).To(500));
        // Level from 300 ft below; the descent leaves it more than 100 ft below the cruise.
        Assert.Equal((At(level - 11), At(leaving + 3)), Tops(d));
    }

    [Fact]
    public void Without_a_level_part_neither_can_be_told() =>
        Assert.Equal((null, null), Tops(Landed(TakeOff().To(8000).Hold(60).To(500))));

    [Fact]
    public void A_level_off_in_the_climb_is_not_top_of_climb()
    {
        var s = TakeOff().To(10000).Hold(300).To(30000);
        var level = s.T;
        var d = Landed(s.Hold(300).Stage(S.Descent).To(500));
        Assert.Equal(At(level - 11), d.TopOfClimbAt);
    }

    [Fact]
    public void A_step_climb_reaches_the_top_at_the_last_step()
    {
        var s = TakeOff().To(31000).Hold(300).To(33000);
        var level = s.T;
        var d = Landed(s.Hold(300).Stage(S.Descent).To(500));
        Assert.Equal(At(level - 11), d.TopOfClimbAt);
        Assert.NotNull(d.TopOfDescentAt);
    }

    [Fact]
    public void A_cruise_step_down_stays_cruise()
    {
        var s = TakeOff().To(35000);
        var level = s.T;
        s.Hold(300).To(33000).Hold(300);
        var leaving = s.T - 1;
        var d = Landed(s.Stage(S.Descent).To(500));
        // The climb ended at the higher level: stepping down later does not move it.
        Assert.Equal((At(level - 11), At(leaving + 3)), Tops(d));
    }

    [Fact]
    public void A_level_off_in_the_descent_does_not_count()
    {
        var s = TakeOff().To(30000).Hold(300);
        var leaving = s.T - 1;
        var d = Landed(s.Stage(S.Descent).To(10000).Hold(300).To(500));
        Assert.Equal(At(leaving + 3), d.TopOfDescentAt);
    }

    [Fact]
    public void A_level_off_near_the_cruise_in_the_descent_does_not_move_top_of_climb()
    {
        var s = TakeOff().To(30000);
        var level = s.T;
        var d = Landed(s.Hold(300).Stage(S.Descent).To(27000).Hold(300).To(500));
        Assert.Equal(At(level - 11), d.TopOfClimbAt);
    }

    [Fact]
    public void A_climb_after_the_last_level_part_leaves_no_top_of_descent()
    {
        var d = Landed(TakeOff().To(20000).Hold(300).To(23000).Stage(S.Descent).To(500));
        Assert.Null(d.TopOfDescentAt);
        Assert.NotNull(d.TopOfClimbAt);
    }

    [Fact]
    public void A_go_around_after_the_approach_changes_nothing()
    {
        var s = TakeOff().To(20000).Hold(300);
        var leaving = s.T - 1;
        var d = Landed(s.Stage(S.Descent).To(3000).Stage(S.Approach).To(1000).Stage(S.Climb).To(21000).Hold(30).To(500));
        Assert.Equal(At(leaving + 3), d.TopOfDescentAt);
    }

    [Theory]
    [InlineData("gap")]
    [InlineData("altitude")]
    public void Something_missing_after_the_cruise_leaves_no_top_of_descent(string what)
    {
        var s = TakeOff().To(20000).Hold(300).Stage(S.Descent).To(15000);
        if (what == "gap") s.Silence(20); else s.NoAltitude(5);
        Assert.Null(Landed(s.To(500)).TopOfDescentAt);
    }

    [Fact]
    public void A_level_off_that_was_not_seen_is_not_top_of_climb() =>
        Assert.Null(Landed(TakeOff().To(15000).Silence(60).To(20000, 100000).Hold(300).To(500)).TopOfClimbAt);

    [Fact]
    public void A_pause_does_not_count_as_level_time()
    {
        var d = Landed(TakeOff().To(20000).Hold(50).Hold(200, paused: true).Hold(50).To(500));
        Assert.Equal((null, null), Tops(d));
    }

    [Fact]
    public void An_inferred_descent_has_no_top()
    {
        var d = Landed(TakeOff().To(20000).Hold(300).Stage(S.Descent, StageBasis.Inferred).To(500));
        Assert.Null(d.TopOfDescentAt);
    }

    [Fact]
    public void Joined_in_the_air_there_is_no_top_of_climb()
    {
        var s = new Script().Stage(S.Climb, StageBasis.Inferred).To(20000).Hold(300);
        var d = Landed(s.Stage(S.Descent).To(500));
        Assert.Null(d.TopOfClimbAt);
        Assert.NotNull(d.TopOfDescentAt);
    }

    [Fact]
    public void Figures_and_profile_are_those_of_the_stored_rows()
    {
        var d = Landed(TakeOff().To(5000).To(500));
        Assert.Equal(("a", "real", (string?)null, At(0)), (d.Id, d.Source, d.Aircraft, d.StartedAt));
        Assert.Equal(At(10), d.Figures.TakeOffAt);
        Assert.NotEmpty(d.Profile.Points);
        // A version 1 row has no touchdown values: everything else is as recorded.
        Assert.Null(d.Figures.Touchdown?.RateFpm);
    }
}
