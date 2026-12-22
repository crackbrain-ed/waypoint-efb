namespace WayPoint.Core.Sim;

public enum SimField
{
    Title, Latitude, Longitude, Altitude, PressureAltitude, HeightAboveGround, IndicatedSpeed, GroundSpeed,
    VerticalSpeed, HeadingMagnetic, WindFrom, WindSpeed, FuelWeight, OnGround, Engine1, Engine2, Engine3, Engine4,
    TouchdownVelocity, TouchdownPitch, TouchdownBank,
    GsxRefuelState, GsxBoardingState, GsxBoarded, Any2GsxPort,
    GForce, FlapsIndex, GearHandle, SimRate, Slew, Localiser, GlideSlope, HasGlideSlope,
    AtcModel, AtcType, AtcId, AtcAirline, AtcFlightNumber,
    ParkingBrake, ParkingBrakeSwitch,
    Temperature, Visibility, SeaLevelPressure,
    Mach, Autopilot, FlapPositions,
    GsxCargoPercent,
}

/// <param name="Unit">Null for a text variable.</param>
/// <param name="Optional">Belongs to a tool that may not be there: a round doesn't wait for it.</param>
/// <param name="Peak">Asked for at every sim frame: a sample carries the highest value since the one before.</param>
public sealed record SimVariable(SimField Field, string Name, string? Unit, double Min, double Max, bool Optional = false, bool Peak = false);

/// <summary>The only list of variables read from the sim.</summary>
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
        new(SimField.GsxRefuelState, "L:FSDT_GSX_REFUELING_STATE", "number", 0, 65535, true),
        new(SimField.GsxBoardingState, "L:FSDT_GSX_BOARDING_STATE", "number", 0, 65535, true),
        new(SimField.GsxBoarded, "L:FSDT_GSX_NUMPASSENGERS_BOARDING_TOTAL", "number", 0, 65535, true),
        new(SimField.Any2GsxPort, "L:ANY2GSX_API_PORT", "number", 0, 65535, true),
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
        // Only a 1 says anything: the stock one stays 0 on some aircraft, and the aircraft's own is not seen yet.
        new(SimField.ParkingBrake, "BRAKE PARKING POSITION", "bool", 0, 1, true),
        new(SimField.ParkingBrakeSwitch, "L:S_MIP_PARKING_BRAKE", "number", 0, 1, true),
        new(SimField.Temperature, "AMBIENT TEMPERATURE", "celsius", -100, 70, true),
        new(SimField.Visibility, "AMBIENT VISIBILITY", "meters", 0, 1_000_000, true),
        new(SimField.SeaLevelPressure, "SEA LEVEL PRESSURE", "millibars", 850, 1090, true),
        // Documented, not seen live yet.
        new(SimField.Mach, "AIRSPEED MACH", "mach", 0, 3),
        // Optional and only a 1 says anything: one aircraft read 0 all through a flight flown on autopilot.
        new(SimField.Autopilot, "AUTOPILOT MASTER", "bool", 0, 1, true),
        // Documented, not seen live yet.
        new(SimField.FlapPositions, "FLAPS NUM HANDLE POSITIONS", "number", 0, 50),
        // GSX's cargo while boarding runs: expected, not seen live yet. Optional; an absent one reads 0, so a 0 says nothing.
        new(SimField.GsxCargoPercent, "L:FSDT_GSX_BOARDING_CARGO_PERCENT", "number", 0, 100, true),
    ];

    /// <summary>
    /// The names of the temperature, visibility and pressure are from the documentation and not seen live yet
    /// (integrations.md section 26): until a probe proves them their values go nowhere.
    /// </summary>
    public static readonly bool WeatherProven;

    public static SimVariable Get(SimField field) => All[(int)field];

    /// <summary>The value when it is a finite number within the variable's range, else null.</summary>
    public static double? Within(SimField field, double? value) =>
        value is { } v && double.IsFinite(v) && v >= Get(field).Min && v <= Get(field).Max ? v : null;

    public static string DisplayName(string applicationName) => applicationName == "SunRise" ? "MSFS 2024" : "MSFS";
}
