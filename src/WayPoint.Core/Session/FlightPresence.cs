using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>Whether the sim holds a flight that is worth recording.</summary>
public sealed class FlightPresence
{
    public bool MainMenu { get; private set; }
    public bool? Running { get; private set; }

    public void Loaded(bool mainMenu) => MainMenu = mainMenu;
    public void SetRunning(bool running) => Running = running;
    public void Reset() => (MainMenu, Running) = (false, null);

    public static bool AtNullIsland(SimSample s) => Math.Abs(s.Latitude ?? 90) <= 0.1 && Math.Abs(s.Longitude ?? 90) <= 0.1;

    /// <summary>Standing at 0N 90E with no engine running: where MSFS holds the aircraft until its flight is loaded.</summary>
    public static bool Loading(SimSample s) => s is { Latitude: >= -0.1 and <= 0.1, Longitude: >= 89.9 and <= 90.1, GroundSpeedKt: < 2 } && !EngineRuns(s);

    public static bool EngineRuns(SimSample s) => s.EnginesRunning.Any(e => e == true);

    /// <summary>
    /// On the ground, in the air, or null when it can't be told. While MSFS loads a flight it says "not on ground" for
    /// seconds at a time, also of an aircraft already on its stand. So that is not believed of one that is read to stand
    /// still with no engine running. A glider or balloon hanging under 2 kt can't be told until it moves.
    /// </summary>
    public static bool? Grounded(SimSample s) =>
        s is { OnGround: false, GroundSpeedKt: < 2 } && !EngineRuns(s) ? null : s.OnGround;

    public static bool InAir(SimSample s) => Grounded(s) == false;

    public static bool Moves(SimSample s) => s.GroundSpeedKt >= 2 || InAir(s);

    public static bool ParkedEnginesOff(SimSample s, int enginesRead) =>
        s.OnGround == true && s.GroundSpeedKt < 1 && Stages.StageDetector.EnginesRunning(s, enginesRead) == false;

    public bool IsUsable(SimSample s) =>
        !MainMenu && s.Latitude is not null && s.Longitude is not null && !AtNullIsland(s) && !Loading(s)
        && (Running != false || EngineRuns(s) || Moves(s));
}
