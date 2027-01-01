using WayPoint.Core.Recording;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class StageRowsTests
{
    // "Descent?" is a descent nobody saw begin, "-" a row without a stage.
    private static StageRow[] Rows(string words) => [.. words.Split(' ').Select((word, i) => new StageRow(i, word == "-" ? null : Enum.Parse<FlightStage>(word.TrimEnd('?')),
        At(i), word.EndsWith('?') ? StageBasis.Inferred : StageBasis.Observed, At(i), 1))];

    private static string Words(IEnumerable<StageRow> rows) => string.Join(' ', rows.Select(r => r.Stage?.ToString() ?? "-"));

    [Theory]
    [InlineData("Prepare TaxiOut Climb Descent Climb", "Prepare TaxiOut Climb Climb")]
    [InlineData("Prepare TaxiOut Climb Descent Climb Descent Climb Cruise", "Prepare TaxiOut Climb Climb Climb Cruise")]
    // The flight before it on the same rows ends at the ground.
    [InlineData("Climb Cruise Descent Approach TaxiIn OnStand TaxiOut Climb Descent Climb", "Climb Cruise Descent Approach TaxiIn OnStand TaxiOut Climb Climb")]
    public void A_descent_before_any_cruise_that_turned_into_a_climb_does_not_stand(string rows, string standing)
    {
        Assert.Equal(standing, Words(Rows(rows).Standing()));
        Assert.Equal(rows.EndsWith("Descent Climb"), Rows(rows).LevelChanged());
    }

    [Theory]
    [InlineData("TaxiOut Climb Descent")]
    [InlineData("TaxiOut Climb Cruise Descent Climb")]
    [InlineData("TaxiOut Climb Descent Approach Climb")]
    [InlineData("TaxiOut Climb Descent Approach Climb Descent Climb")]
    [InlineData("TaxiOut Climb Descent? Climb")]
    [InlineData("TaxiOut Climb - Descent Climb")]
    public void A_descent_that_is_flown_or_came_after_a_cruise_an_approach_or_a_gap_stands(string rows)
    {
        Assert.Equal(rows.Replace("?", ""), Words(Rows(rows).Standing()));
        Assert.False(Rows(rows).LevelChanged());
    }
}
