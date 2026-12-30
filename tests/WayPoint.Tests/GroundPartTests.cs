using System.Text.Json;
using WayPoint.Core.Places;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using P = WayPoint.Core.Stages.GroundPart;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Which part of the ground is told, from what is read second by second.</summary>
public sealed partial class GroundPartTests
{
    /// <summary>An aircraft that moves the way it is told to; each part told of it is kept with its second.</summary>
    private sealed class Mover
    {
        private double _lat = -35, _lon = -25;
        public StageDetector Detector { get; set; } = new(new StageRules());
        public double Heading { get; set; } = 90;
        public bool Engines { get; set; } = true;
        public Place? Place { get; set; }
        public bool? Along { get; set; }
        public bool Tug { get; set; }
        public bool FlewHere { get; set; }
        public int T { get; set; }
        public List<StageChange> Changes { get; } = [];
        public List<(int At, P? Part)> Told { get; } = [];

        public GroundView? Now => Detector.Save().Ground?.Now;

        /// <param name="turned">The way it goes against its heading: 0 ahead, 180 back.</param>
        public Mover Go(int seconds, double speed, double turned = 0, bool? pushing = null, bool paused = false, Func<SimSample, SimSample>? read = null)
        {
            for (var i = 0; i < seconds; i++, T++)
            {
                var way = (Heading + turned) * Math.PI / 180;
                _lat += speed / 3600 / 60 * Math.Cos(way);
                _lon += speed / 3600 / 60 * Math.Sin(way) / Math.Cos(_lat * Math.PI / 180);
                var sample = Ground(speed, Engines, _lat, _lon) with
                {
                    HeadingMagneticDeg = Heading, HeadingTrueDeg = Heading, PushbackAttached = Tug, PushbackState = 3, ForwardSpeedKt = speed * Math.Cos(turned * Math.PI / 180),
                };
                Changes.AddRange(Detector.Process(At(T), read?.Invoke(sample) ?? sample, paused, FlewHere, pushing, place: Place, along: Along));
                if (Told.LastOrDefault().Part != Now?.Part) Told.Add((T, Now?.Part));
            }
            return this;
        }

        /// <summary>Five seconds at the stand; what moves it next begins at second 5.</summary>
        public Mover Parked(bool? pushing = null, double lat = -35)
        {
            (_lat, Engines) = (lat, false);
            Go(5, 0, pushing: pushing);
            Engines = true;
            return this;
        }

        /// <summary>Each second so much faster than the one before.</summary>
        public Mover Gain(int seconds, double from, double each, bool paused = false, Func<SimSample, SimSample>? read = null)
        {
            for (var i = 0; i < seconds; i++) Go(1, from + i * each, paused: paused, read: read);
            return this;
        }

        public Mover Fly(int seconds) => Go(seconds, 140, read: s => s with { OnGround = false });
    }

    private static GroundView Of(P part, int? since, GroundSource from = GroundSource.Movement) => new(part, since is { } s ? At(s) : null, from);

    private static void Tells(Mover m, params (int At, P? Part)[] told) => Assert.Equal(told, m.Told);

    [Theory]
    [InlineData(90)]
    // The course and the heading on two sides of north.
    [InlineData(359)]
    [InlineData(1)]
    public void Risk1_without_a_movement_back_no_pushback_is_said(double heading)
    {
        var m = new Mover { Heading = heading }.Parked().Go(60, 12, 2).Go(30, 0).Go(30, 12, -2);
        Tells(m, (10, P.TaxiOut));
        Assert.Equal(Of(P.TaxiOut, 5), m.Now);
        // Sideways, as in a turn on the spot, is neither; nor is a push of a moment, nor a way without a heading.
        Assert.Empty(new Mover { Heading = heading }.Parked().Go(40, 3, 90).Go(4, 3, 180).Go(40, 3, -90).Told);
        var blind = new Mover { Heading = heading }.Parked().Go(40, 5, 180, read: s => s with { HeadingMagneticDeg = null });
        Assert.Equal((S.TaxiOut, 0), (blind.Detector.Stage, blind.Told.Count));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(359)]
    [InlineData(1)]
    public void Without_the_handling_a_movement_back_is_a_pushback_until_the_taxi(double heading)
    {
        var m = new Mover { Heading = heading }.Parked();
        m.Engines = false;
        // It goes on while the tug or the sim pauses, and while the tug pulls ahead with the engines off.
        m.Go(20, 3, 178).Go(60, 0).Go(90, 0, paused: true).Go(10, 1.2, 182).Go(20, 3);
        Assert.Equal(Of(P.Pushback, 5), m.Now);
        m.Engines = true;
        var taxi = m.Go(30, 0).T;
        m.Go(30, 10);
        Tells(m, (10, P.Pushback), (taxi + 5, P.TaxiOut));
        Assert.Equal(Of(P.TaxiOut, taxi), m.Now);
        // Once it taxied, a roll back is no other pushback.
        Assert.Equal(P.TaxiOut, m.Go(20, 2, 180).Now!.Part);
    }

    [Fact]
    public void The_handling_s_pushback_lasts_from_off_blocks_to_its_end_whatever_the_aircraft_does()
    {
        var m = new Mover().Parked(false).Go(30, 0, pushing: true);
        Assert.Empty(m.Told);
        // Stopped, three seconds without an answer, and pulled ahead.
        m.Go(20, 3, 180, true).Go(10, 0, pushing: true).Go(3, 0).Go(20, 3, pushing: true);
        Assert.Equal(Of(P.Pushback, 35, GroundSource.Handling), m.Now);
        // Back at its start while the aircraft still rolls back: over, and no other pushback.
        var end = m.T;
        var taxi = m.Go(20, 3, 180, false).Go(20, 0, pushing: false).T;
        m.Go(20, 10, pushing: false);
        Tells(m, (40, P.Pushback), (end, null), (taxi + 5, P.TaxiOut));
        // Called once more.
        var again = m.T;
        Assert.Equal(Of(P.Pushback, again, GroundSource.Handling), m.Go(5, 0, pushing: true).Now);
    }

    [Fact]
    public void A_handling_that_falls_silent_tells_no_pushback_any_more()
    {
        var m = new Mover().Parked(false).Go(20, 3, 180, true).Go(9, 0);
        Assert.Equal(P.Pushback, m.Now!.Part);
        Assert.Null(m.Go(3, 0).Now);
        // Read again it pushes, and since when is not known.
        Assert.Equal(Of(P.Pushback, null, GroundSource.Handling), m.Go(3, 0, pushing: true).Now);
    }

    [Fact]
    public void Risk2_a_return_to_the_stand_ends_it_and_a_tow_in_is_no_pushback()
    {
        var m = new Mover().Parked().Go(20, 10);
        m.Engines = false;
        // Towed back to the stand, tail first.
        Assert.Equal(P.TaxiOut, m.Go(20, 3, 180).Now!.Part);
        m.Go(40, 0);
        Assert.Equal((S.Prepare, null), (m.Detector.Stage, m.Now));
        var from = m.T;
        Assert.Equal(Of(P.Pushback, from), m.Go(20, 3, 180).Now);

        m = new Mover().Parked().Go(20, 10).Fly(20).Go(20, 15).Go(20, 3, 180, true);
        Assert.Equal(P.TaxiIn, m.Now!.Part);
        m.Engines = false;
        m.Go(10, 0).Go(20, 3, 180, true);
        Assert.Equal((S.OnStand, null), (m.Detector.Stage, m.Now));
        // Pushed back with an engine running it leaves again.
        m.Engines = true;
        m.Go(20, 3, 180);
        Assert.Equal((S.TaxiOut, P.Pushback), (m.Detector.Stage, m.Now?.Part));
    }

    [Fact]
    public void The_roll_out_ends_at_its_speed_and_a_touch_and_go_begins_another()
    {
        var m = new Mover().Parked().Go(20, 30).Go(20, 100).Fly(20).Go(10, 120).Fly(20);
        var landed = m.T;
        Assert.Equal(Of(P.RollOut, landed), m.Go(10, 90).Now);
        var slow = m.Go(3, 40).T;
        Assert.Equal(Of(P.TaxiIn, slow), m.Go(10, 39).Now);
        // Fast on the taxiway is no other landing.
        Assert.Equal(Of(P.TaxiIn, slow), m.Go(10, 45).Go(10, 20).Now);
        Assert.Equal(new P?[] { P.TaxiOut, null, P.RollOut, null, P.RollOut, P.TaxiIn }, m.Told.Select(t => t.Part));
    }

    [Fact]
    public void A_restart_keeps_the_taxi_and_not_a_pushback_that_may_have_ended()
    {
        static Mover Again(Mover m, int later)
        {
            var kept = JsonSerializer.Deserialize<DetectorState>(JsonSerializer.Serialize(m.Detector.Save()))!;
            (m.Detector, m.T) = (StageDetector.Restore(kept, new StageRules()), m.T + later);
            return m;
        }
        Assert.Equal(Of(P.TaxiOut, 5), Again(new Mover().Parked().Go(20, 10), 60).Go(1, 0).Now);
        var m = Again(new Mover().Parked().Go(20, 3, 180), 60);
        Assert.Null(m.Go(5, 0).Now);
        // The taxi may have begun in between.
        Assert.Equal(Of(P.TaxiOut, null), m.Go(10, 10).Now);
        // Too long a silence, and a flight taken up on the runway: no stage, no part.
        Assert.Null(Again(new Mover().Parked().Go(20, 10), 3600).Go(10, 10).Now);
        Assert.Empty(new Mover().Go(10, 0).Go(20, 100).Told);
    }

    [Fact]
    public void Near_a_magnetic_pole_and_under_slew_the_movement_tells_nothing()
    {
        Assert.Empty(new Mover().Parked(lat: -77.8).Go(40, 5, 180).Go(40, 10).Told);
        Assert.Empty(new Mover().Parked().Go(40, 5, 180, read: s => s with { Slew = true }).Told);
    }
}
