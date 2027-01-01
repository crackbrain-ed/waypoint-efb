using System.Text.Json.Serialization;
using WayPoint.Core.Places;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Stages;

/// <summary>Kept with the flight by number: a new one goes last.</summary>
public enum GroundPart { Pushback, TaxiOut, RollOut, TaxiIn, LinedUp, TakeOffRoll }

public enum GroundSource { Handling, Movement }

/// <param name="Since">Null when its beginning was not seen.</param>
public sealed record GroundView(GroundPart Part, DateTimeOffset? Since, GroundSource From)
{
    /// <summary>In the taxi to the runway, how much of the way is behind, from 0 to 1. Put in for the page alone; null where nothing tells it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Way { get; init; }
    /// <summary>The runway the take-off begins on, read from the airport's map. Put in for the page alone; null while it is not near, not read or not sure.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Runway { get; init; }
}

/// <param name="Began">When the roll began; null when that was not seen.</param>
/// <param name="Ended">When it fell under <see cref="StageRules.RejectedMaxKt"/>.</param>
public sealed record RejectedTakeOff(DateTimeOffset? Began, DateTimeOffset? Ended);

/// <summary>A stand the aircraft came to rest on, and for how long. It is kept while the aircraft is still on it, and before the flight until it has left.</summary>
public sealed record StandHold(Place Stand, Confirmation For)
{
    public static StandHold? Next(StandHold? was, FlightStage? stage, DateTimeOffset at, Place? place, double? speed, double dt, bool first, StageRules rules)
    {
        if (first) was = null;
        if (speed is not { } kt) return was;
        if (place is { Kind: PlaceKind.Stand } && kt < rules.ParkedMaxKt)
            return was?.Stand == place ? was with { For = was.For with { Held = was.For.Held + dt } } : new(place, new(0, first ? null : at));
        // A place not read says nothing to an aircraft at rest.
        if (place is null && kt < rules.ParkedMaxKt) return was;
        return was?.For.Held >= rules.OnStandConfirm && (stage == FlightStage.Prepare || was.Stand == place) ? was : null;
    }
}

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
    /// <summary>Seconds: one reading, which need not come exactly after one.</summary>
    private const double OneUnread = 1.5;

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

    /// <summary>What place and movement show together, for how long, and whether the last sample could tell.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public GroundPart? Shown { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Confirmation? ShownFor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Told { get; init; }
    /// <summary>Along a runway at the speed of a take-off roll: the highest since then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? ShownTopKt { get; init; }
    /// <summary>In a take-off roll, slow again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Confirmation? Slow { get; init; }
    /// <summary>At the speed of a take-off roll and gaining, the speed it began with and the last one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Confirmation? Gains { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? GainsFromKt { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? GainsToKt { get; init; }
    /// <summary>Seconds of the count without a speed or a heading.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double GainsUnread { get; init; }
    /// <summary>The lowest thrust of the taxi, by its strongest engine: one that only starts is not it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? IdlePct { get; init; }
    /// <summary>The last one since the aircraft left its stand.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public RejectedTakeOff? Rejected { get; init; }
    /// <summary>Still in the line of the rejected take-off: standing there is no other line-up.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool InLine { get; init; }

    /// <param name="entered">When the stage began, at the sample that began it.</param>
    /// <param name="engines">Null when it can't be told.</param>
    /// <param name="pushing">What the ground handling says of its pushback; null without an answer.</param>
    /// <param name="first">The first sample after a gap: nothing is compared across it.</param>
    /// <param name="place">Null, not read: the speed and the course alone tell the part.</param>
    /// <param name="along">Whether it heads along a runway of its airport; null where none is known. Asked only without a place.</param>
    public static GroundState? Next(GroundState? was, FlightStage? stage, DateTimeOffset? entered, DateTimeOffset at, SimSample sample,
        bool? engines, bool? pushing, double dt, bool first, StageRules rules, Place? place = null, bool? along = null)
    {
        if (stage is not (FlightStage.Prepare or FlightStage.TaxiOut or FlightStage.TaxiIn)) return null;
        var enters = was?.Stage != stage;
        // The movement that ends the stand is followed from its first second.
        var s = !enters ? was! with { Missed = was.Missed || first }
            : (was is { Stage: FlightStage.Prepare } && stage == FlightStage.TaxiOut ? was : new GroundState(stage.Value, null))
                with { Stage = stage.Value, From = entered, Missed = entered is null, Pushed = false };
        if (first) s = s with { Shown = null, ShownFor = null, Told = false,
            // A roll told before the gap needs no other proof while it goes on.
            ShownTopKt = s.Now?.Part == GroundPart.TakeOffRoll ? rules.RollSureKt : null };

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
        var speed = sample.OnGround == true ? sample.GroundSpeedKt : null;
        var landed = stage == FlightStage.TaxiIn;
        // What became of a roll nobody watched is not known.
        if (landed && first && s.Now?.Part == GroundPart.TakeOffRoll) s = s with { Now = new(GroundPart.TaxiIn, null, GroundSource.Movement) };
        // Until the roll-out has ended a gain in speed is a touch-and-go.
        if (landed && s.Now?.Part is not (GroundPart.TaxiIn or GroundPart.TakeOffRoll)) return s.Landed(at, speed, place, dt, first, rules);
        if (s.Now?.Part == GroundPart.TakeOffRoll && !first) return s.Rolling(at, speed, dt, rules);
        var thrust = sample.Thrust();
        if (thrust is { } now && speed < rules.TakeOffRollKt && s.Now?.Part is GroundPart.TaxiOut or GroundPart.LinedUp or GroundPart.TaxiIn)
            s = s with { IdlePct = Math.Min(now.Most, s.IdlePct ?? now.Most) };
        // Every engine: one alone also taxis. Thrust that is low or not read says nothing.
        var strong = thrust?.Least >= s.IdlePct + rules.TakeOffThrustShare * (100 - s.IdlePct);
        s = s.See(at, sample, speed, off, engines, place, dt, first, rules)
            .Gaining(at, speed, place is null ? sample.OnRunway != false && along != false : null, sample.SimRate is > 0 and var rate ? rate : 1, dt, first, rules);
        if (landed) return s with { Slow = null, Now = s.Roll(strong, rules) ?? s.Now };
        return s.Leaving(at, speed, off, engines, pushing, place, sample.PushbackAttached == true, strong, dt, enters, first, rules);
    }

    /// <summary>Counts what this second shows; one that can't tell waits.</summary>
    private GroundState See(DateTimeOffset at, SimSample sample, double? speed, double? off, bool? engines, Place? place, double dt, bool first, StageRules rules)
    {
        if (place is null || speed is not { } kt) return this with { Told = false };
        var (told, part) = Show(sample, kt, off, engines, place, rules);
        if (!told) return this with { Told = false };
        return this with
        {
            Told = true, Shown = part, ShownTopKt = part == GroundPart.TakeOffRoll ? Math.Max(kt, ShownTopKt ?? 0) : null, InLine = InLine && Lined(sample, place, rules) != false,
            ShownFor = part is null ? null : part == Shown && ShownFor is { } held ? held with { Held = held.Held + dt }
                // Begun while nothing could be told, its beginning was not seen.
                : new(0, first || !Told ? null : at),
        };
    }

    /// <summary>What place and movement show together. No part is told where the two give none; the part before then goes on.</summary>
    private (bool Told, GroundPart? Part) Show(SimSample sample, double speed, double? off, bool? engines, Place place, StageRules rules)
    {
        var lined = Lined(sample, place, rules);
        // Off the runway or out of its line it is lined up no more, also while it stands or creeps.
        if (Now?.Part == GroundPart.LinedUp && lined == false) return (true, GroundPart.TaxiOut);
        if (place.Kind == PlaceKind.Runway && speed >= rules.TakeOffRollKt) return (lined is not null, lined == true ? GroundPart.TakeOffRoll : null);

        var moves = speed >= rules.ParkedMaxKt;
        if (sample.PushbackAttached == true) return (true, moves ? GroundPart.Pushback : null);
        // Minus is backwards. Where the sim does not say, the course against the heading does.
        var ahead = !moves ? 0 : sample.ForwardSpeedKt ?? (off is null ? null : off < AlongDeg ? speed : off > AgainstDeg ? -speed : 0);
        if (ahead is not { } way) return (false, null);
        if (way <= -rules.ParkedMaxKt)
            return (true, place.Kind != PlaceKind.Stand || sample.PushbackState is not (null or 3) ? GroundPart.Pushback : null);
        // Speeding up from the line it is not taxiing again.
        if (place.Kind == PlaceKind.Runway && (speed < rules.LinedUpMaxKt || Now?.Part == GroundPart.LinedUp) && lined != false)
            return (lined is not null, InLine ? null : GroundPart.LinedUp);
        return (true, place.Kind != PlaceKind.None && way >= rules.PlaceTaxiMinKt && engines != false ? GroundPart.TaxiOut : null);
    }

    private static bool? Lined(SimSample sample, Place place, StageRules rules) =>
        place.Kind != PlaceKind.Runway ? false
        : place.RunwayHeadingDeg is { } runway && sample.HeadingTrueDeg is { } heading ? Math.Abs(Geo.TurnDeg(runway, heading)) <= rules.LinedUpMaxDeg : null;

    /// <summary>A fast taxi holds its speed or gains little. A second that was not read begins the count again, along a runway only the second one.</summary>
    /// <param name="mayRoll">Where no place is read; null with a place, which tells it by itself.</param>
    private GroundState Gaining(DateTimeOffset at, double? speed, bool? mayRoll, double rate, double dt, bool first, StageRules rules)
    {
        if (Shown == GroundPart.TakeOffRoll && (speed is null || (mayRoll is null && !Told)) && GainsUnread + dt <= OneUnread) return this with { GainsUnread = GainsUnread + dt };
        if (!(speed >= rules.TakeOffRollKt) || !(mayRoll ?? Shown == GroundPart.TakeOffRoll) || (mayRoll is null && !Told)) return this with { Gains = null, GainsFromKt = null, GainsToKt = null, GainsUnread = 0 };
        if (!first && Gains is { } was && speed > GainsToKt && speed - GainsFromKt >= rules.RollGainKt * rate * (was.Held + dt))
            return this with { Gains = was with { Held = was.Held + dt }, GainsToKt = speed };
        return this with { Gains = new(0, first ? null : at), GainsFromKt = speed, GainsToKt = speed, GainsUnread = 0 };
    }

    /// <summary>The place and the speed alone may be a fast taxi's: its top speed, its gain or its thrust tells the roll.</summary>
    private GroundView? Roll(bool strong, StageRules rules)
    {
        var shown = Told && Shown == GroundPart.TakeOffRoll
            && (strong || (ShownFor?.Held >= rules.PlaceConfirm && (ShownTopKt >= rules.RollSureKt || Gains?.Held >= rules.PlaceConfirm)));
        return shown ? new(GroundPart.TakeOffRoll, ShownFor!.Since, GroundSource.Movement)
            : Gains?.Held >= rules.RollConfirm ? new(GroundPart.TakeOffRoll, Gains.Since, GroundSource.Movement) : null;
    }

    /// <summary>A roll ends in the air, which is another stage, or slow again. No place is needed for its end.</summary>
    private GroundState Rolling(DateTimeOffset at, double? speed, double dt, StageRules rules)
    {
        var slow = Held(Slow, speed is { } kt ? kt < rules.RejectedMaxKt : null, at, dt, false);
        if (!(slow?.Held >= rules.RejectedConfirm)) return this with { Slow = slow };
        return this with
        {
            Slow = null, Shown = null, ShownFor = null, ShownTopKt = null, Back = null, Taxis = null, Gains = null, GainsFromKt = null, GainsToKt = null, GainsUnread = 0, InLine = true,
            // The rejected ones are told as those before the flight.
            Rejected = Stage == FlightStage.TaxiIn ? Rejected : new(Now!.Since, slow.Since),
            Now = new(Stage == FlightStage.TaxiIn ? GroundPart.TaxiIn : GroundPart.TaxiOut, slow.Since, GroundSource.Movement),
        };
    }

    private GroundState Leaving(DateTimeOffset at, double? speed, double? off, bool? engines, bool? pushing, Place? place, bool tug, bool strong, double dt, bool enters, bool first, StageRules rules)
    {
        // One sample without an answer ends nothing.
        var pushes = pushing ?? (!first && Pushing == true && (at - PushingAt)?.TotalSeconds <= rules.GapSeconds ? true : null);
        // On a place that was read the speed alone tells no taxi, nor while the sim says that a tug is attached.
        var byPlace = place is not (null or { Kind: PlaceKind.None }) || (place is not null && tug);
        var s = this with
        {
            Slow = null, Pushing = pushes, PushingAt = pushing == true ? at : PushingAt,
            Pushed = pushes != true && (Pushed || (Pushing == true && pushes == false)),
            Missed = Missed && (pushes != true || first),
            // What the tug does is no taxi.
            Back = pushes == true ? null : Held(Back, speed < rules.ParkedMaxKt ? false : speed is null ? null : off > AgainstDeg ? true : off is null ? null : false, at, dt, first),
            Taxis = pushes == true || byPlace || engines == false ? null
                : Held(Taxis, speed < rules.TaxiMinKt ? false : speed is null ? null : off < AlongDeg ? true : off is null ? null : false, at, dt, first),
        };
        if (Stage == FlightStage.Prepare) return s;
        var goesOn = !first && Now?.Part == GroundPart.Pushback;
        var shown = s.Told && s.Shown != GroundPart.TakeOffRoll && s.ShownFor?.Held >= rules.PlaceConfirm ? s.Shown : null;
        // Once it taxied, only a tug pushes it again.
        if (shown == GroundPart.Pushback && (s.Pushed || (!tug && Now?.Part is GroundPart.TaxiOut or GroundPart.LinedUp))) shown = null;
        return s with
        {
            Now = pushes == true ? new(GroundPart.Pushback, goesOn ? Now!.Since : enters ? From : !first && Pushing == false ? at : null, GroundSource.Handling)
                : s.Roll(strong, rules) is { } roll ? roll
                : shown is { } part ? Now?.Part == part ? Now with { From = GroundSource.Movement }
                    : new(part, part is GroundPart.LinedUp ? s.ShownFor!.Since : s.Since(s.ShownFor!), GroundSource.Movement)
                : Now?.Part == GroundPart.TaxiOut ? Now
                : s.Taxis?.Held >= rules.TaxiOutConfirm ? new(GroundPart.TaxiOut, s.Since(s.Taxis), GroundSource.Movement)
                // Without the handling nothing says when it ends: it lasts until the taxi.
                : (goesOn && Now!.From == GroundSource.Movement) || (!first && Now?.Part == GroundPart.LinedUp) ? Now
                : s.Back?.Held >= rules.TaxiOutConfirm && !s.Pushed ? new(GroundPart.Pushback, s.Since(s.Back), GroundSource.Movement)
                : null,
        };
    }

    private GroundState Landed(DateTimeOffset at, double? speed, Place? place, double dt, bool first, StageRules rules)
    {
        bool? slow = speed is { } v ? v < rules.RollOutKt : null;
        var off = place is { Kind: PlaceKind.Stand or PlaceKind.Taxiway };
        var s = this with
        {
            Taxis = Held(Taxis, slow, at, dt, first),
            Shown = off ? GroundPart.TaxiIn : null, ShownFor = Held(ShownFor, place is null ? null : off, at, dt, first),
        };
        return s with
        {
            Now = Now?.Part == GroundPart.TaxiIn ? Now
                : s.Taxis?.Held >= rules.TaxiOutConfirm || (off && s.ShownFor?.Held >= rules.PlaceConfirm) ? new(GroundPart.TaxiIn, s.Since(s.Taxis!), GroundSource.Movement)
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
