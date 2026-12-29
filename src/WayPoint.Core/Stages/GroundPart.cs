using WayPoint.Core.Sim;

namespace WayPoint.Core.Stages;

/// <summary>Kept with the flight by number: a new one goes last.</summary>
public enum GroundPart { Pushback, TaxiOut, RollOut, TaxiIn }

public enum GroundSource { Handling, Movement }

/// <param name="Since">Null when its beginning was not seen.</param>
public sealed record GroundView(GroundPart Part, DateTimeOffset? Since, GroundSource From);

/// <summary>Which part of the ground the aircraft is in, and what tells it. Without a reading nothing is told.</summary>
/// <param name="From">When the stage began; null when that was not seen.</param>
public sealed record GroundState(FlightStage Stage, DateTimeOffset? From)
{
    /// <summary>The heading is magnetic and the course true: between "along" and "against" there is room for the difference.</summary>
    private const double AlongDeg = 60, AgainstDeg = 120;
    /// <summary>Beyond these latitudes the two can be too far apart to compare.</summary>
    private const double SouthMost = -60, NorthMost = 72;
    /// <summary>About 0.3 m. A shorter way gives no course.</summary>
    private const double CourseNm = 0.3 / 1852;

    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public Confirmation? Back { get; init; }
    /// <summary>Before the take-off along the heading, after the landing below the roll-out speed.</summary>
    public Confirmation? Taxis { get; init; }
    /// <summary>A part may have begun unseen.</summary>
    public bool Missed { get; init; }
    /// <summary>Whether the handling pushes, as last known; null when it isn't.</summary>
    public bool? Pushing { get; init; }
    public DateTimeOffset? PushingAt { get; init; }
    /// <summary>The handling's pushback has ended: an aircraft that still rolls back is no other one.</summary>
    public bool Pushed { get; init; }
    public GroundView? Now { get; init; }

    /// <param name="entered">When the stage began, at the sample that began it.</param>
    /// <param name="engines">Null when it can't be told.</param>
    /// <param name="pushing">What the ground handling says of its pushback; null without an answer.</param>
    /// <param name="first">The first sample after a gap: nothing is compared across it.</param>
    public static GroundState? Next(GroundState? was, FlightStage? stage, DateTimeOffset? entered, DateTimeOffset at, SimSample sample,
        bool? engines, bool? pushing, double dt, bool first, StageRules rules)
    {
        if (stage is not (FlightStage.Prepare or FlightStage.TaxiOut or FlightStage.TaxiIn)) return null;
        var enters = was?.Stage != stage;
        // The movement that ends the stand is followed from its first second.
        var s = !enters ? was! with { Missed = was.Missed || first }
            : (was is { Stage: FlightStage.Prepare } && stage == FlightStage.TaxiOut ? was : new GroundState(stage.Value, null))
                with { Stage = stage.Value, From = entered, Missed = entered is null, Pushed = false };

        double? off = null;
        if (sample is { Latitude: { } lat, Longitude: { } lon })
        {
            var from = !first && s is { Latitude: { } lat0, Longitude: { } lon0 } ? (Lat: lat0, Lon: lon0) : ((double Lat, double Lon)?)null;
            if (from is not { } p) s = s with { Latitude = lat, Longitude = lon };
            else if (Geo.DistanceNm(p.Lat, p.Lon, lat, lon) >= CourseNm)
            {
                if (sample.HeadingMagneticDeg is { } heading && lat is > SouthMost and < NorthMost)
                    off = Math.Abs(Math.IEEERemainder(Geo.BearingDeg(p.Lat, p.Lon, lat, lon) - heading, 360));
                s = s with { Latitude = lat, Longitude = lon };
            }
        }
        var speed = sample.OnGround == true && sample.Slew != true ? sample.GroundSpeedKt : null;
        return stage == FlightStage.TaxiIn ? s.Landed(at, speed, dt, first, rules) : s.Leaving(at, speed, off, engines, pushing, dt, enters, first, rules);
    }

    private GroundState Leaving(DateTimeOffset at, double? speed, double? off, bool? engines, bool? pushing, double dt, bool enters, bool first, StageRules rules)
    {
        // One sample without an answer ends nothing.
        var pushes = pushing ?? (!first && Pushing == true && (at - PushingAt)?.TotalSeconds <= rules.GapSeconds ? true : null);
        var s = this with
        {
            Pushing = pushes, PushingAt = pushing == true ? at : PushingAt,
            Pushed = pushes != true && (Pushed || (Pushing == true && pushes == false)),
            Missed = Missed && (pushes != true || first),
            // What the tug does is no taxi.
            Back = pushes == true ? null : Held(Back, speed < rules.ParkedMaxKt ? false : speed is null ? null : off > AgainstDeg ? true : off is null ? null : false, at, dt, first),
            Taxis = pushes == true || engines == false ? null
                : Held(Taxis, speed < rules.TaxiMinKt ? false : speed is null ? null : off < AlongDeg ? true : off is null ? null : false, at, dt, first),
        };
        if (Stage == FlightStage.Prepare) return s;
        var goesOn = !first && Now?.Part == GroundPart.Pushback;
        return s with
        {
            Now = pushes == true ? new(GroundPart.Pushback, goesOn ? Now!.Since : enters ? From : !first && Pushing == false ? at : null, GroundSource.Handling)
                : Now?.Part == GroundPart.TaxiOut ? Now
                : s.Taxis?.Held >= rules.TaxiOutConfirm ? new(GroundPart.TaxiOut, s.Since(s.Taxis), GroundSource.Movement)
                // Without the handling nothing says when it ends: it lasts until the taxi.
                : goesOn && Now!.From == GroundSource.Movement ? Now
                : s.Back?.Held >= rules.TaxiOutConfirm && !s.Pushed ? new(GroundPart.Pushback, s.Since(s.Back), GroundSource.Movement)
                : null,
        };
    }

    private GroundState Landed(DateTimeOffset at, double? speed, double dt, bool first, StageRules rules)
    {
        var s = this with { Taxis = Held(Taxis, speed is { } v ? v < rules.RollOutKt : null, at, dt, first) };
        return s with
        {
            Now = Now?.Part == GroundPart.TaxiIn ? Now
                : s.Taxis?.Held >= rules.TaxiOutConfirm ? new(GroundPart.TaxiIn, s.Since(s.Taxis), GroundSource.Movement)
                : speed >= rules.RollOutKt ? Now ?? new(GroundPart.RollOut, Missed ? null : From, GroundSource.Movement)
                : first ? null : Now,
        };
    }

    /// <summary>Not before the stage began.</summary>
    private DateTimeOffset? Since(Confirmation held) => Missed || held.Since is not { } since ? null : since < From ? From : since;

    /// <summary>As the stage detector confirms: holds while true, resets when false, waits when unknown.</summary>
    private static Confirmation? Held(Confirmation? was, bool? holds, DateTimeOffset at, double dt, bool first) =>
        holds is null ? first ? null : was
        : holds == false ? null
        : was is null || first ? new(0, first ? null : at)
        : was with { Held = was.Held + dt };
}
