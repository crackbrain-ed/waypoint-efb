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

    public static TheoryData<string, FlightStage?, SimSample?, double?, bool?> Cases => new()
    {
        { "taxi at 15 kt", FlightStage.TaxiOut, Ground(15), 100, false },
        { "take-off roll at 60 kt", FlightStage.TaxiOut, Ground(60), 100, true },
        { "ground speed can't be read", FlightStage.TaxiOut, Ground(null), 100, null },
        { "at the stand it can't be read", FlightStage.Prepare, Ground(null), 100, false },
        { "parked it can't be read", FlightStage.OnStand, Ground(null), 100, false },
        { "after the landing it can't be read", FlightStage.TaxiIn, Ground(null), 100, null },
        { "climb at 1,000 ft", FlightStage.Climb, Air(1_000, 1_100), 100, true },
        { "climb at 4,000 ft", FlightStage.Climb, Air(4_000, 4_100), 100, true },
        { "climb at 9,900 ft", FlightStage.Climb, Air(9_900, 10_000), 100, true },
        { "climb at 10,000 ft", FlightStage.Climb, Air(10_000, 10_100), 100, false },
        { "climb, neither height is read", FlightStage.Climb, Air(null) with { AltitudeFt = null }, 100, null },
        { "climb, slewed", FlightStage.Climb, Air(4_000) with { Slew = true }, 100, null },
        { "at the stand, slewed", FlightStage.Prepare, Ground(60) with { Slew = true }, 100, false },
        { "climb over falling terrain, field is high", FlightStage.Climb, Air(4_000, 4_000), 3_000, true },
        { "cruise", FlightStage.Cruise, Air(30_000, 35_000), 100, false },
        { "low cruise at 6,000 ft", FlightStage.Cruise, Air(5_900, 6_000), 100, false },
        { "level circuit at 2,000 ft", FlightStage.Cruise, Air(2_000, 2_100), 100, true },
        { "descent at 11,000 ft", FlightStage.Descent, Air(11_000, 11_100), 100, false },
        { "descent at 9,900 ft", FlightStage.Descent, Air(9_900, 10_000), 100, true },
        { "descent over mountains, the field is low", FlightStage.Descent, Air(6_000, 14_000), 100, false },
        { "descent over a valley, the field is high", FlightStage.Descent, Air(12_000, 14_000), 5_000, true },
        { "descent, the field's elevation is not known", FlightStage.Descent, Air(9_900, 14_000), null, true },
        { "descent, the height is not read, the altitude is", FlightStage.Descent, Air(null, 12_000), 100, false },
        { "descent, neither is read", FlightStage.Descent, Air(null) with { AltitudeFt = null }, 100, true },
        { "approach, neither is read", FlightStage.Approach, Air(null) with { AltitudeFt = null }, 100, true },
        { "stage not known at 5,000 ft", null, Air(5_000), 100, null },
        { "stage not known at 2,000 ft", null, Air(2_000), 100, true },
        { "descent at 2,900 ft", FlightStage.Descent, Air(2_900), 100, true },
        { "approach", FlightStage.Approach, Air(8_000), 100, true },
        { "landing roll", FlightStage.Approach, Ground(80), 100, true },
        { "landing roll, no way down was told", FlightStage.Climb, Ground(80), 100, true },
        { "slow after it, no taxi in told yet", FlightStage.Climb, Ground(30), 100, null },
        { "slow on the ground out of a cruise", FlightStage.Cruise, Ground(30), 100, null },
        { "slow on the ground out of a descent", FlightStage.Descent, Ground(30), 100, null },
        { "taxi in at 10 kt", FlightStage.TaxiIn, Ground(10), 100, true },
        { "height can't be read", FlightStage.Cruise, Air(null), null, null },
        { "no sample yet", FlightStage.Cruise, null, null, false },
    };

    [Theory, MemberData(nameof(Cases))]
    public void The_phase_is_critical_as_listed(string name, FlightStage? stage, SimSample? sample, double? field, bool? expected) =>
        Assert.True(expected == CriticalPhase.Holds(stage, sample, field, Rules), name);

    [Fact]
    public void Lined_up_is_critical_and_a_taxi_after_the_runway_or_a_level_climb_is_not()
    {
        bool? Holds(FlightStage stage, SimSample sample, GroundPart? part = null, bool left = false, bool level = false) => CriticalPhase.Holds(stage, sample, 100, Rules, part, left, level);
        Assert.True(Holds(FlightStage.TaxiOut, Ground(0), GroundPart.LinedUp));
        Assert.True(Holds(FlightStage.TaxiOut, Ground(35), GroundPart.TakeOffRoll));
        Assert.Null(Holds(FlightStage.TaxiOut, Ground(null), GroundPart.TakeOffRoll));
        Assert.False(Holds(FlightStage.TaxiOut, Ground(15), GroundPart.TaxiOut));
        Assert.False(Holds(FlightStage.TaxiIn, Ground(45), left: true));
        Assert.True(Holds(FlightStage.TaxiIn, Ground(45), GroundPart.TakeOffRoll, left: true));
        Assert.False(Holds(FlightStage.Climb, Air(5_900, 6_000), level: true));
        Assert.True(Holds(FlightStage.Climb, Air(2_000, 2_100), level: true));
    }
}
