using System.Collections.ObjectModel;

namespace WayPoint.Core.Sim;

/// <summary>One second of the aircraft. Every field is nullable: null means it could not be read.</summary>
public sealed record SimSample
{
    public string? AircraftTitle { get; init; }

    /// <summary>The sim's ATC strings. Null: not read; empty: the sim reports it empty. Not stored with the track.</summary>
    public string? AtcModel { get; init; }
    public string? AtcType { get; init; }
    public string? AtcId { get; init; }
    public string? AtcAirline { get; init; }
    public string? AtcFlightNumber { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public double? AltitudeFt { get; init; }
    public double? PressureAltitudeFt { get; init; }
    public double? HeightAboveGroundFt { get; init; }
    public double? IndicatedSpeedKt { get; init; }
    public double? GroundSpeedKt { get; init; }
    public double? VerticalSpeedFpm { get; init; }
    public double? HeadingMagneticDeg { get; init; }
    public double? WindFromDeg { get; init; }
    public double? WindSpeedKt { get; init; }
    public double? FuelKg { get; init; }

    /// <summary>The air at the aircraft, and the pressure there brought down to sea level. Not stored with the track.</summary>
    public double? TemperatureC { get; init; }
    public double? VisibilityM { get; init; }
    public double? SeaLevelPressureHpa { get; init; }

    /// <summary>What the first altimeter is set to. Not every aircraft passes it on: see <see cref="AltimeterRule"/>. Not stored with the track.</summary>
    public double? AltimeterHpa { get; init; }

    /// <summary>Nose up is positive, unlike <see cref="TouchdownPitchDeg"/>. Not stored with the track.</summary>
    public double? PitchDeg { get; init; }

    /// <summary>The date and time in the sim, which the pilot chooses. For the light on the page only, never for a time of the flight. Not stored with the track.</summary>
    public DateTimeOffset? SimTimeUtc { get; init; }

    public bool? OnGround { get; init; }

    /// <summary>The sim's own word for any runway under the aircraft. Not stored with the track.</summary>
    public bool? OnRunway { get; init; }

    /// <summary>On a stand, also while only rolling over one. Not stored with the track.</summary>
    public bool? OnParkingSpot { get; init; }

    /// <summary>A tug is attached. Not stored with the track.</summary>
    public bool? PushbackAttached { get; init; }

    /// <summary>3 is no pushback, and nothing else is to be read from it. Not stored with the track.</summary>
    public int? PushbackState { get; init; }

    /// <summary>Along the aircraft's own axis, minus is backwards. Not stored with the track.</summary>
    public double? ForwardSpeedKt { get; init; }

    /// <summary>Not stored with the track.</summary>
    public double? HeadingTrueDeg { get; init; }

    /// <summary>
    /// True when a brake variable says "set". False only from the aircraft's own that said "set" before in this flight; the
    /// sim's own never says "released". Not stored with the track.
    /// </summary>
    public bool? ParkingBrakeSet { get; init; }

    /// <summary>The sim's own values for the last main wheel contact, held until the next one. Stored as read.</summary>
    public double? TouchdownVelocityFps { get; init; }
    public double? TouchdownPitchDeg { get; init; }
    public double? TouchdownBankDeg { get; init; }
    public double? TouchdownLatitude { get; init; }
    public double? TouchdownLongitude { get; init; }

    /// <summary>The highest G since the sample before.</summary>
    public double? PeakG { get; init; }
    public int? FlapsIndex { get; init; }

    /// <summary>The flap lever's positions as the sim counts them. Not stored with the track.</summary>
    public int? FlapPositions { get; init; }

    /// <summary>Not stored with the track.</summary>
    public double? Mach { get; init; }

    /// <summary>The sim's autopilot master as read, 0 as false: the session judges what a 0 means. Not stored with the track.</summary>
    public bool? AutopilotMaster { get; init; }

    /// <summary>What a profile of the pilot's own reads, for the page alone: whatever decides something goes by the two above. Not stored with the track.</summary>
    public (bool? ParkingBrakeSet, bool? AutopilotMaster) PilotsFile { get; init; }
    public bool? GearDown { get; init; }
    public double? SimRate { get; init; }
    public bool? Slew { get; init; }
    /// <summary>NAV 1's needles as the sim gives them: -127 to 127 and -119 to 119.</summary>
    public double? LocaliserNeedle { get; init; }
    public double? GlideSlopeNeedle { get; init; }
    public bool? HasGlideSlope { get; init; }

    /// <summary>
    /// What the plugins' variables read, by key ("plugin.key"). One that was not read is not in it; one that is absent in the
    /// sim may read 0, and its plugin knows what a 0 means. Not stored with the track.
    /// </summary>
    public IReadOnlyDictionary<string, double> Declared { get; init; } = ReadOnlyDictionary<string, double>.Empty;

    /// <summary>A declared variable that counts or numbers something; null when it was not read or is no number a count can be.</summary>
    public int? Whole(string key) =>
        Declared.TryGetValue(key, out var value) && Math.Round(value) is >= int.MinValue and <= int.MaxValue and var whole ? (int)whole : null;

    /// <summary>Engines 1 to 4.</summary>
    public bool?[] EnginesRunning { get; init; } = new bool?[4];

    /// <summary>N1 of engines 1 to 4. Not stored with the track.</summary>
    public double?[] ThrustPct { get; init; } = new double?[4];

    /// <summary>The least and the most of the engines that run; null when one of them is not read or stands at 0.</summary>
    public (double Least, double Most)? Thrust()
    {
        var running = ThrustPct.Where((_, i) => EnginesRunning.ElementAtOrDefault(i) == true).ToList();
        return running.Count > 0 && running.All(n => n > 0) ? (running.Min()!.Value, running.Max()!.Value) : null;
    }
}

public static class Geo
{
    public static double DistanceNm(double lat1, double lon1, double lat2, double lon2)
    {
        const double rad = Math.PI / 180;
        var a = Math.Pow(Math.Sin((lat2 - lat1) * rad / 2), 2)
              + Math.Cos(lat1 * rad) * Math.Cos(lat2 * rad) * Math.Pow(Math.Sin((lon2 - lon1) * rad / 2), 2);
        return 2 * 3440.065 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    public static double BearingDeg(double lat1, double lon1, double lat2, double lon2)
    {
        const double rad = Math.PI / 180;
        var dLon = (lon2 - lon1) * rad;
        var y = Math.Sin(dLon) * Math.Cos(lat2 * rad);
        var x = Math.Cos(lat1 * rad) * Math.Sin(lat2 * rad) - Math.Sin(lat1 * rad) * Math.Cos(lat2 * rad) * Math.Cos(dLon);
        return Math.Atan2(y, x) / rad;
    }

    /// <summary>How far <paramref name="to"/> lies clockwise of <paramref name="from"/>, -180 to 180.</summary>
    public static double TurnDeg(double from, double to)
    {
        var turn = (to - from) % 360;
        return turn > 180 ? turn - 360 : turn < -180 ? turn + 360 : turn;
    }

    /// <summary>The distance from the first point to each one, along the legs between them.</summary>
    public static double[] Along(IReadOnlyList<(double Lat, double Lon)> points)
    {
        var along = new double[points.Count];
        for (var i = 1; i < points.Count; i++)
            along[i] = along[i - 1] + DistanceNm(points[i - 1].Lat, points[i - 1].Lon, points[i].Lat, points[i].Lon);
        return along;
    }
}
