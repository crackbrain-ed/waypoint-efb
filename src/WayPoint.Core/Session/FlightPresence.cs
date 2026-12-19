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

    public static bool EngineRuns(SimSample s) => s.EnginesRunning.Any(e => e == true);

    public static bool Moves(SimSample s) => s.GroundSpeedKt >= 2 || s.OnGround == false;

    public static bool ParkedEnginesOff(SimSample s, int enginesRead) =>
        s.OnGround == true && s.GroundSpeedKt < 1 && Stages.StageDetector.EnginesRunning(s, enginesRead) == false;

    public bool IsUsable(SimSample s) =>
        !MainMenu && s.Latitude is not null && s.Longitude is not null && !AtNullIsland(s)
        && (Running != false || EngineRuns(s) || Moves(s));
}
