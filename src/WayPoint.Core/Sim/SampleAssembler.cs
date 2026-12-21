namespace WayPoint.Core.Sim;

/// <summary>
/// Turns single values into one sample a second. A value is never carried into a later round, and a round that
/// is not ended within 2 s is dropped.
/// </summary>
public sealed class SampleAssembler
{
    private const double PoundsToKg = 0.45359237;
    private static readonly TimeSpan RoundLimit = TimeSpan.FromSeconds(2);

    private readonly HashSet<SimField> _rejected = [];
    private readonly Dictionary<SimField, double?> _round = [];
    private string? _title;
    private readonly Dictionary<SimField, string?> _atc = [];
    private DateTimeOffset _roundStarted;
    /// <summary>The highest value of each peak variable since the last sample, with the times of its first and last value.</summary>
    private readonly Dictionary<SimField, (double Value, DateTimeOffset First, DateTimeOffset Last)> _peaks = [];

    private int Accepted => SimVariables.All.Count(v => v is { Unit: not null, Optional: false, Peak: false } && !_rejected.Contains(v.Field));

    // A tool's variables are not part of the round: the last value read goes with each sample.
    private readonly Dictionary<SimField, double?> _optional = [];
    /// <summary>The brake's two, with when each was read: a value the sim stopped sending must not stay "set".</summary>
    private readonly Dictionary<SimField, (double? Value, DateTimeOffset At)> _brake = [];
    private static readonly TimeSpan BrakeFresh = TimeSpan.FromSeconds(5);

    private static readonly SimField[] AtcFields =
        [SimField.AtcModel, SimField.AtcType, SimField.AtcId, SimField.AtcAirline, SimField.AtcFlightNumber];

    /// <summary>Texts are not part of a round. The title: blank is null. An ATC string is trimmed and an empty one stays empty.</summary>
    public void SetText(SimField field, string? text)
    {
        if (_rejected.Contains(field)) return;
        if (field == SimField.Title) _title = string.IsNullOrWhiteSpace(text) ? null : text;
        else if (Array.IndexOf(AtcFields, field) >= 0) _atc[field] = text?.Trim();
    }

    /// <summary>A flight load: the old aircraft's strings must not reach the next flight. The title stays.</summary>
    public void ClearAtc() => _atc.Clear();

    /// <summary>A flight load: the old aircraft's brake says nothing about the next.</summary>
    public void ClearBrake() => _brake.Clear();

    public void Reject(SimField field)
    {
        _rejected.Add(field);
        _round.Remove(field);
        _optional.Remove(field);
        _brake.Remove(field);
        _peaks.Remove(field);
        if (field == SimField.Title) _title = null;
        _atc.Remove(field);
    }

    /// <summary>Returns the sample of a round that this value ended, or null.</summary>
    public SimSample? Set(SimField field, double? value, DateTimeOffset at)
    {
        if (SimVariables.Get(field).Unit is null || _rejected.Contains(field)) return null;
        var variable = SimVariables.Get(field);
        if (value is double v && (!double.IsFinite(v) || v < variable.Min || v > variable.Max)) value = null;

        if (variable.Optional)
        {
            if (field is SimField.ParkingBrake or SimField.ParkingBrakeSwitch) _brake[field] = (value, at);
            else _optional[field] = value;
            return null;
        }

        if (variable.Peak)
        {
            if (_peaks.TryGetValue(field, out var peak) && (at < peak.Last || at - peak.Last > RoundLimit)) _peaks.Remove(field);
            if (value is { } now)
                _peaks[field] = _peaks.TryGetValue(field, out var held) ? (Math.Max(held.Value, now), held.First, at) : (now, at, at);
            return null;
        }

        // The values before a silence (or before the clock went back) must not be dated now.
        if (_round.Count > 0 && (at < _roundStarted || at - _roundStarted > RoundLimit)) _round.Clear();

        SimSample? done = null;
        if (_round.ContainsKey(field)) done = Take(at);
        if (_round.Count == 0) _roundStarted = at;
        _round[field] = value;
        if (done is null && _round.Count >= Accepted) done = Take(at);
        return done;
    }

    private SimSample Take(DateTimeOffset at)
    {
        // A peak from before a silence (or from before the clock went back) must not be dated now.
        double? Peak(SimField f) => _peaks.TryGetValue(f, out var p) && at >= p.First && at - p.First <= RoundLimit ? p.Value : null;
        double? N(SimField f) => _round.GetValueOrDefault(f);
        bool? B(SimField f) => N(f) switch { 0 => false, 1 => true, _ => null };
        int? O(SimField f) => _optional.GetValueOrDefault(f) is { } n ? (int)Math.Round(n) : null;
        var sample = new SimSample
        {
            GsxRefuelState = O(SimField.GsxRefuelState),
            GsxBoardingState = O(SimField.GsxBoardingState),
            GsxBoarded = O(SimField.GsxBoarded),
            Any2GsxPort = O(SimField.Any2GsxPort),
            GsxCargoPercent = O(SimField.GsxCargoPercent),
            AircraftTitle = _title,
            AtcModel = _atc.GetValueOrDefault(SimField.AtcModel),
            AtcType = _atc.GetValueOrDefault(SimField.AtcType),
            AtcId = _atc.GetValueOrDefault(SimField.AtcId),
            AtcAirline = _atc.GetValueOrDefault(SimField.AtcAirline),
            AtcFlightNumber = _atc.GetValueOrDefault(SimField.AtcFlightNumber),
            Latitude = N(SimField.Latitude),
            Longitude = N(SimField.Longitude),
            AltitudeFt = N(SimField.Altitude),
            PressureAltitudeFt = N(SimField.PressureAltitude),
            HeightAboveGroundFt = N(SimField.HeightAboveGround),
            IndicatedSpeedKt = N(SimField.IndicatedSpeed),
            GroundSpeedKt = N(SimField.GroundSpeed),
            VerticalSpeedFpm = N(SimField.VerticalSpeed),
            HeadingMagneticDeg = N(SimField.HeadingMagnetic),
            WindFromDeg = N(SimField.WindFrom),
            WindSpeedKt = N(SimField.WindSpeed),
            FuelKg = N(SimField.FuelWeight) * PoundsToKg,
            TemperatureC = SimVariables.WeatherProven ? _optional.GetValueOrDefault(SimField.Temperature) : null,
            VisibilityM = SimVariables.WeatherProven ? _optional.GetValueOrDefault(SimField.Visibility) : null,
            SeaLevelPressureHpa = SimVariables.WeatherProven ? _optional.GetValueOrDefault(SimField.SeaLevelPressure) : null,
            OnGround = B(SimField.OnGround),
            ParkingBrakeSet = _brake.Values.Any(b => b.Value == 1 && at - b.At <= BrakeFresh) ? true : null,
            TouchdownVelocityFps = N(SimField.TouchdownVelocity),
            TouchdownPitchDeg = N(SimField.TouchdownPitch),
            TouchdownBankDeg = N(SimField.TouchdownBank),
            EnginesRunning = [B(SimField.Engine1), B(SimField.Engine2), B(SimField.Engine3), B(SimField.Engine4)],
            PeakG = Peak(SimField.GForce),
            FlapsIndex = N(SimField.FlapsIndex) is { } flaps ? (int)Math.Round(flaps) : null,
            FlapPositions = N(SimField.FlapPositions) is { } positions ? (int)Math.Round(positions) : null,
            Mach = N(SimField.Mach),
            AutopilotMaster = _optional.GetValueOrDefault(SimField.Autopilot) switch { 0 => false, 1 => true, _ => null },
            GearDown = B(SimField.GearHandle),
            SimRate = N(SimField.SimRate),
            Slew = B(SimField.Slew),
            LocaliserNeedle = N(SimField.Localiser),
            GlideSlopeNeedle = N(SimField.GlideSlope),
            HasGlideSlope = B(SimField.HasGlideSlope),
        };
        _round.Clear();
        _peaks.Clear();
        return sample;
    }
}
