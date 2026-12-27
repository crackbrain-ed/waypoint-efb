using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>A flight as the store gives it back, for the metrics.</summary>
internal sealed record Flown(StoredFlight Flight, IReadOnlyList<TrackRow> Rows, IReadOnlyList<EventRow> Events)
{
    public static FixtureFlight Fixture(string name)
    {
        using var reader = File.OpenText(Path.Combine(AppContext.BaseDirectory, "fixtures", name));
        return FixtureFlight.Parse(reader, Declared);
    }

    private static readonly Dictionary<string, Flown> Held = [];

    /// <summary>The fixture flown through a session and read back. Kept: it takes a while.</summary>
    public static Flown From(string name)
    {
        lock (Held)
        {
            if (Held.TryGetValue(name, out var held)) return held;
            using var rig = new Rig(quick: true);
            foreach (var signal in Fixture(name).Signals())
            {
                rig.Session.Handle(signal);
                if (rig.Session.Snapshot(signal.At).Flight is { Status: FlightStatus.Completed }) break;
            }
            var id = rig.Session.Snapshot(At(3000)).Flight!.Id;
            return Held[name] = new(rig.Store.Load(id)!, rig.Store.LoadTrack(id), rig.Store.LoadEvents(id));
        }
    }

    public Flown With(Func<SimSample, SimSample> change) => this with { Rows = Rows.Select(r => r with { Sample = change(r.Sample) }).ToList() };

    /// <summary>Changes the samples from one second of the fixture to another.</summary>
    public Flown Between(double from, double to, Func<SimSample, SimSample> change) => this with
    {
        Rows = Rows.Select(r => r.At >= Support.At(from) && r.At <= Support.At(to) ? r with { Sample = change(r.Sample) } : r).ToList(),
    };

    public IReadOnlyList<Metric> Metrics(PlanSummary? plan = null) => FlightMetrics.From(Flight, Rows, Events, plan);

    public static PlanSummary Plan => Plans.Read("vamsys.json").Plan;
}

/// <summary>A flight made by hand, one sample a second: along the parallel 35° south, at the speed and height given.</summary>
internal sealed class Script
{
    private readonly List<TrackRow> _rows = [];
    private readonly List<EventRow> _events = [];
    public readonly StoredFlight Flight = new() { Id = "a", Source = "real", StartedAt = At(0), Status = FlightStatus.Completed };
    public int T;
    public double Feet = 500;
    private double _lon = -25;
    /// <summary>Kept on every sample; a test changes it to change what is read from here on.</summary>
    public SimSample Base = Support.Ground() with
    {
        IndicatedSpeedKt = 140, FlapsIndex = 0, GearDown = false, SimRate = 1, Slew = false, HasGlideSlope = true,
        LocaliserNeedle = 5, GlideSlopeNeedle = 10, PeakG = 1, WindFromDeg = 270, WindSpeedKt = 20,
    };

    public Script Stage(S stage, StageBasis basis = StageBasis.Observed)
    {
        Flight.Stages.Add(new(Flight.Stages.Count, stage, At(T), basis, At(T), 0));
        return this;
    }

    private void Add(SimSample sample, bool paused = false)
    {
        _lon += 0.001;
        _rows.Add(new(_rows.Count, At(T++), paused, 0, sample with { Longitude = _lon }));
    }

    private SimSample Air(double fpm) => Base with
    {
        OnGround = false, AltitudeFt = Feet, PressureAltitudeFt = Feet, HeightAboveGroundFt = Feet - 500, VerticalSpeedFpm = fpm,
    };

    public Script Ground(int seconds, SimSample? sample = null)
    {
        for (var i = 0; i < seconds; i++)
            Add(sample ?? Base with { OnGround = true, AltitudeFt = 500, PressureAltitudeFt = 500, HeightAboveGroundFt = 0 });
        return this;
    }

    public Script Hold(int seconds)
    {
        for (var i = 0; i < seconds; i++) Add(Air(0));
        return this;
    }

    public Script To(double feet, double fpm = 900)
    {
        var step = fpm / 60;
        while (Math.Abs(feet - Feet) > 0.01)
        {
            var move = Math.Clamp(feet - Feet, -step, step);
            Feet += move;
            Add(Air(move * 60));
        }
        return this;
    }

    public Script Pause(int seconds)
    {
        _events.Add(new(_events.Count, At(T), EventKind.PauseOn, null, 0));
        T += seconds;
        _events.Add(new(_events.Count, At(T), EventKind.PauseOff, null, 0));
        return this;
    }

    /// <summary>The samples of these seconds were recorded while the sim was paused.</summary>
    public Script PausedBetween(int from, int to)
    {
        for (var i = 0; i < _rows.Count; i++)
            if (_rows[i].At >= At(from) && _rows[i].At < At(to)) _rows[i] = _rows[i] with { Paused = true };
        _events.Add(new(_events.Count, At(from), EventKind.PauseOn, null, 0));
        _events.Add(new(_events.Count, At(to), EventKind.PauseOff, null, 0));
        return this;
    }

    public Script Silence(int seconds) { T += seconds; return this; }

    /// <summary>The wheels touch: the sim's touchdown values change from what they held.</summary>
    public Script Land()
    {
        Base = Base with { TouchdownVelocityFps = 2.5, TouchdownPitchDeg = -3, TouchdownBankDeg = 1 };
        Stage(S.TaxiIn);
        Feet = 500;
        return Ground(10);
    }

    /// <summary>Taxi out, take-off and a climb to 5,000 ft with the gear and flaps as the take-off had them.</summary>
    public static Script TakeOff()
    {
        var script = new Script();
        script.Base = script.Base with { TouchdownVelocityFps = 1, TouchdownPitchDeg = 0, TouchdownBankDeg = 0 };
        script.Stage(S.TaxiOut).Ground(10).Stage(S.Climb);
        return script.To(5000, 2000);
    }

    /// <summary>Descent with the gear and flaps set from 2,000 ft.</summary>
    public Script Approach(double to)
    {
        Stage(S.Approach);
        if (Feet > 2000) To(2000);
        Base = Base with { GearDown = true, FlapsIndex = 3 };
        return To(to);
    }

    public Flown Done => new(Flight, _rows, _events);
}
