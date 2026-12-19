using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using Xunit;

namespace WayPoint.Tests;

public class CriticalPhaseTests
{
    private static readonly StageRules Rules = new();

    private static SimSample Ground(double? speed, double altitude = 100) =>
        new() { OnGround = true, GroundSpeedKt = speed, AltitudeFt = altitude, HeightAboveGroundFt = 0 };

    private static SimSample Air(double? height, double altitude = 5_000) =>
        new() { OnGround = false, HeightAboveGroundFt = height, AltitudeFt = altitude, GroundSpeedKt = 200 };

    public static TheoryData<string, FlightStage?, SimSample?, double?, bool> Cases => new()
    {
        { "taxi at 15 kt", FlightStage.TaxiOut, Ground(15), 100, false },
        { "take-off roll at 60 kt", FlightStage.TaxiOut, Ground(60), 100, true },
        { "ground speed can't be read", FlightStage.TaxiOut, Ground(null), 100, true },
        { "climb at 1,000 ft", FlightStage.Climb, Air(1_000, 1_100), 100, true },
        { "climb at 4,000 ft", FlightStage.Climb, Air(4_000, 4_100), 100, false },
        { "climb over falling terrain, field is high", FlightStage.Climb, Air(4_000, 4_000), 3_000, true },
        { "cruise", FlightStage.Cruise, Air(30_000, 35_000), 100, false },
        { "level circuit at 2,000 ft", FlightStage.Cruise, Air(2_000, 2_100), 100, true },
        { "descent at 5,000 ft", FlightStage.Descent, Air(5_000), 100, false },
        { "descent at 2,900 ft", FlightStage.Descent, Air(2_900), 100, true },
        { "approach", FlightStage.Approach, Air(8_000), 100, true },
        { "landing roll", FlightStage.Approach, Ground(80), 100, true },
        { "taxi in at 10 kt", FlightStage.TaxiIn, Ground(10), 100, true },
        { "height can't be read", FlightStage.Cruise, Air(null), null, true },
        { "no sample yet", FlightStage.Cruise, null, null, false },
    };

    [Theory, MemberData(nameof(Cases))]
    public void The_phase_is_critical_as_listed(string name, FlightStage? stage, SimSample? sample, double? field, bool expected) =>
        Assert.True(expected == CriticalPhase.Holds(stage, sample, field, Rules), name);
}
