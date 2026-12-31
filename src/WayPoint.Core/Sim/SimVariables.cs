namespace WayPoint.Core.Sim;

public enum SimField
{
    Title, Latitude, Longitude, Altitude, PressureAltitude, HeightAboveGround, IndicatedSpeed, GroundSpeed,
    VerticalSpeed, HeadingMagnetic, WindFrom, WindSpeed, FuelWeight, OnGround, Engine1, Engine2, Engine3, Engine4,
    TouchdownVelocity, TouchdownPitch, TouchdownBank,
    ParkingBrake, Temperature, Visibility, SeaLevelPressure,
    GForce, FlapsIndex, GearHandle, SimRate, Slew, Localiser, GlideSlope, HasGlideSlope,
    AtcModel, AtcType, AtcId, AtcAirline, AtcFlightNumber,
    Mach, Autopilot, FlapPositions,
    Altimeter, Pitch, TimeOfDay, DayOfMonth, MonthOfYear, Year, AbsoluteTime,
    TouchdownLatitude, TouchdownLongitude,
    OnRunway, OnParkingSpot, PushbackAttached, PushbackState, ForwardSpeed, HeadingTrue,
    Thrust1, Thrust2, Thrust3, Thrust4,
}

/// <param name="Unit">Null for a text variable.</param>
/// <param name="Optional">May not be there: a round doesn't wait for it.</param>
/// <param name="Peak">Asked for at every sim frame: a sample carries the highest value since the one before.</param>
public sealed record SimVariable(SimField Field, string Name, string? Unit, double Min, double Max, bool Optional = false, bool Peak = false);

/// <summary>The sim's own variables that are read. What a plugin declares is read after them (<see cref="SimReadList"/>).</summary>
public static class SimVariables
{
    public static IReadOnlyList<SimVariable> All { get; } =
    [
        new(SimField.Title, "TITLE", null, 0, 0),
        new(SimField.Latitude, "PLANE LATITUDE", "degrees", -90, 90),
        new(SimField.Longitude, "PLANE LONGITUDE", "degrees", -180, 180),
        new(SimField.Altitude, "PLANE ALTITUDE", "feet", -2000, 100000),
        new(SimField.PressureAltitude, "PRESSURE ALTITUDE", "feet", -3000, 100000),
        new(SimField.HeightAboveGround, "PLANE ALT ABOVE GROUND", "feet", -100, 100000),
        new(SimField.IndicatedSpeed, "AIRSPEED INDICATED", "knots", 0, 1000),
        new(SimField.GroundSpeed, "GROUND VELOCITY", "knots", 0, 2000),
        new(SimField.VerticalSpeed, "VERTICAL SPEED", "feet per minute", -30000, 30000),
        new(SimField.HeadingMagnetic, "PLANE HEADING DEGREES MAGNETIC", "degrees", -360, 360),
        new(SimField.WindFrom, "AMBIENT WIND DIRECTION", "degrees", 0, 360),
        new(SimField.WindSpeed, "AMBIENT WIND VELOCITY", "knots", 0, 500),
        new(SimField.FuelWeight, "FUEL TOTAL QUANTITY WEIGHT", "pounds", 0, 2_000_000),
        new(SimField.OnGround, "SIM ON GROUND", "bool", 0, 1),
        new(SimField.Engine1, "GENERAL ENG COMBUSTION:1", "bool", 0, 1),
        new(SimField.Engine2, "GENERAL ENG COMBUSTION:2", "bool", 0, 1),
        new(SimField.Engine3, "GENERAL ENG COMBUSTION:3", "bool", 0, 1),
        new(SimField.Engine4, "GENERAL ENG COMBUSTION:4", "bool", 0, 1),
        new(SimField.TouchdownVelocity, "PLANE TOUCHDOWN NORMAL VELOCITY", "feet per second", -50, 50),
        new(SimField.TouchdownPitch, "PLANE TOUCHDOWN PITCH DEGREES", "degrees", -90, 90),
        new(SimField.TouchdownBank, "PLANE TOUCHDOWN BANK DEGREES", "degrees", -90, 90),
        // Only a 1 says anything: it stays 0 on some aircraft.
        new(SimField.ParkingBrake, "BRAKE PARKING POSITION", "bool", 0, 1, true),
        new(SimField.Temperature, "AMBIENT TEMPERATURE", "celsius", -100, 70, true),
        new(SimField.Visibility, "AMBIENT VISIBILITY", "meters", 0, 1_000_000, true),
        new(SimField.SeaLevelPressure, "SEA LEVEL PRESSURE", "millibars", 850, 1090, true),
        new(SimField.GForce, "G FORCE", "gforce", -20, 20, Peak: true),
        new(SimField.FlapsIndex, "FLAPS HANDLE INDEX", "number", 0, 50),
        new(SimField.GearHandle, "GEAR HANDLE POSITION", "bool", 0, 1),
        new(SimField.SimRate, "SIMULATION RATE", "number", 0, 1000),
        new(SimField.Slew, "IS SLEW ACTIVE", "bool", 0, 1),
        new(SimField.Localiser, "NAV CDI:1", "number", -127, 127),
        new(SimField.GlideSlope, "NAV GSI:1", "number", -119, 119),
        new(SimField.HasGlideSlope, "NAV HAS GLIDE SLOPE:1", "bool", 0, 1),
        new(SimField.AtcModel, "ATC MODEL", null, 0, 0),
        // Read because the aircraft test names it; no value uses it.
        new(SimField.AtcType, "ATC TYPE", null, 0, 0),
        new(SimField.AtcId, "ATC ID", null, 0, 0),
        new(SimField.AtcAirline, "ATC AIRLINE", null, 0, 0),
        new(SimField.AtcFlightNumber, "ATC FLIGHT NUMBER", null, 0, 0),
        // Documented, not seen live yet.
        new(SimField.Mach, "AIRSPEED MACH", "mach", 0, 3),
        // Optional and only a 1 says anything: one aircraft read 0 all through a flight flown on autopilot.
        new(SimField.Autopilot, "AUTOPILOT MASTER", "bool", 0, 1, true),
        // Documented, not seen live yet.
        new(SimField.FlapPositions, "FLAPS NUM HANDLE POSITIONS", "number", 0, 50),
        // The first altimeter. By the documentation it gives standard pressure while the altimeter is on standard.
        new(SimField.Altimeter, "KOHLSMAN SETTING MB:1", "millibars", 870, 1085, true),
        // Radians by the documentation, so the unit is asked for. Negative with the nose up, as at the touchdown.
        new(SimField.Pitch, "PLANE PITCH DEGREES", "degrees", -90, 90, true),
        // The sim's own UTC time, in seconds of the day.
        new(SimField.TimeOfDay, "ZULU TIME", "seconds", 0, 86400, true),
        new(SimField.DayOfMonth, "ZULU DAY OF MONTH", "number", 1, 31, true),
        new(SimField.MonthOfYear, "ZULU MONTH OF YEAR", "number", 1, 12, true),
        new(SimField.Year, "ZULU YEAR", "number", 1, 9999, true),
        // Seconds since the start of the year 1, UTC. It stands in when one of the four above is not given.
        new(SimField.AbsoluteTime, "ABSOLUTE TIME", "seconds", 1, 315_537_897_599, true),
        // Until a landing they hold the place of an earlier one.
        new(SimField.TouchdownLatitude, "PLANE TOUCHDOWN LATITUDE", "degrees", -90, 90),
        new(SimField.TouchdownLongitude, "PLANE TOUCHDOWN LONGITUDE", "degrees", -180, 180),
        new(SimField.OnRunway, "ON ANY RUNWAY", "bool", 0, 1, true),
        // 1 also while the aircraft rolls over a stand.
        new(SimField.OnParkingSpot, "ATC ON PARKING SPOT", "bool", 0, 1, true),
        new(SimField.PushbackAttached, "PUSHBACK ATTACHED", "bool", 0, 1, true),
        // 3 is no pushback. The others change back and forth during one push, so only 3 or not 3 says anything.
        new(SimField.PushbackState, "PUSHBACK STATE", "enum", 0, 3, true),
        // Along the aircraft's own axis: minus is backwards.
        new(SimField.ForwardSpeed, "VELOCITY BODY Z", "knots", -2000, 2000, true),
        new(SimField.HeadingTrue, "PLANE HEADING DEGREES TRUE", "degrees", -360, 360, true),
        // The fan of a jet, the gas generator of a turboprop, which idles far higher. Some aircraft leave it at 0.
        new(SimField.Thrust1, "TURB ENG N1:1", "percent", 0, 200, true),
        new(SimField.Thrust2, "TURB ENG N1:2", "percent", 0, 200, true),
        new(SimField.Thrust3, "TURB ENG N1:3", "percent", 0, 200, true),
        new(SimField.Thrust4, "TURB ENG N1:4", "percent", 0, 200, true),
    ];

    /// <summary>
    /// The names of the temperature, visibility and pressure are from the documentation and not seen live yet
    /// (integrations.md section 26): until a probe proves them their values go nowhere.
    /// </summary>
    public static readonly bool WeatherProven;

    /// <summary>
    /// The altimeter setting, the pitch and the sim's time: their names are from the documentation too, but they are
    /// read. One that turns out wrong on a real sim is turned off here by itself; its value then goes nowhere.
    /// </summary>
    public static readonly bool AltimeterRead = true, PitchRead = true, TimeRead = true;

    public static SimVariable Get(SimField field) => All[(int)field];

    /// <summary>The value when it is a finite number within the variable's range, else null.</summary>
    public static double? Within(SimField field, double? value) =>
        value is { } v && double.IsFinite(v) && v >= Get(field).Min && v <= Get(field).Max ? v : null;

    public static string DisplayName(string applicationName) => applicationName == "SunRise" ? "MSFS 2024" : "MSFS";
}
