using WayPoint.Core.Stages;

namespace WayPoint.Core.Recording;

/// <summary>What a flight's stage rows say once more of them are there. The rows themselves are never deleted or rewritten.</summary>
public static class StageRows
{
    /// <summary>Without each descent that a cruise followed at once: it was a change of level.</summary>
    public static IEnumerable<StageRow> Standing(this IReadOnlyList<StageRow> rows) => rows.Where((_, i) => !TakenBack(rows, i));

    /// <summary>The last descent was a change of level, and the aircraft still cruises at the new one.</summary>
    public static bool LevelChanged(this IReadOnlyList<StageRow> rows) => rows.Count > 1 && TakenBack(rows, rows.Count - 2);

    /// <summary>In the descent or the approach now; one before a climb is over.</summary>
    public static bool Descends(this IReadOnlyList<StageRow> rows) =>
        rows.LastOrDefault(r => r.Stage is not null)?.Stage is FlightStage.Descent or FlightStage.Approach;

    private static bool TakenBack(IReadOnlyList<StageRow> rows, int i) =>
        rows[i].Stage == FlightStage.Descent && i + 1 < rows.Count && rows[i + 1].Stage == FlightStage.Cruise;
}
