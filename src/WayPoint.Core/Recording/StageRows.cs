using WayPoint.Core.Stages;

namespace WayPoint.Core.Recording;

/// <summary>What a flight's stage rows say once more of them are there. The rows themselves are never deleted or rewritten.</summary>
public static class StageRows
{
    /// <summary>Without each descent that was none: a cruise followed it at once, or before any cruise the climb went on.</summary>
    public static IEnumerable<StageRow> Standing(this IReadOnlyList<StageRow> rows) => rows.Where((_, i) => !TakenBack(rows, i));

    /// <summary>The last descent was none, and the aircraft is still in the cruise or the climb that followed it.</summary>
    public static bool LevelChanged(this IReadOnlyList<StageRow> rows) => rows.Count > 1 && TakenBack(rows, rows.Count - 2);

    /// <summary>In the descent or the approach now; one before a climb is over.</summary>
    public static bool Descends(this IReadOnlyList<StageRow> rows) =>
        rows.LastOrDefault(r => r.Stage is not null)?.Stage is FlightStage.Descent or FlightStage.Approach;

    private static bool TakenBack(IReadOnlyList<StageRow> rows, int i) =>
        rows[i].Stage == FlightStage.Descent && i + 1 < rows.Count
        && (rows[i + 1].Stage == FlightStage.Cruise || rows[i + 1].Stage == FlightStage.Climb && rows[i].Basis == StageBasis.Observed && InFirstClimb(rows, i));

    /// <summary>Since the ground no cruise, no approach and no gap.</summary>
    private static bool InFirstClimb(IReadOnlyList<StageRow> rows, int i)
    {
        while (--i >= 0 && rows[i].Stage is not (FlightStage.Prepare or FlightStage.TaxiOut or FlightStage.TaxiIn or FlightStage.OnStand))
            if (rows[i].Stage is null or FlightStage.Cruise or FlightStage.Approach) return false;
        return true;
    }
}
