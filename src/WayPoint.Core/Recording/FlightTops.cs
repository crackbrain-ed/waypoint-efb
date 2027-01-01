using WayPoint.Core.Stages;

namespace WayPoint.Core.Recording;

/// <summary>
/// Top of climb, top of descent and the level flown, from the samples: a stage row is noticed late and can't name
/// them. The one calculation for the flight screen, the debrief and the metrics.
/// </summary>
public static class FlightTops
{
    private const double TopOfDescentDropFt = 100;
    private static readonly StageRules Rules = new();

    /// <summary>What of a sample the tops need.</summary>
    internal readonly record struct Row(DateTimeOffset At, double? Feet, bool Pressure, bool Paused, bool? OnGround);

    private readonly record struct Point(DateTimeOffset At, double Feet, bool Pressure, double Time);
    private sealed record Level(List<Point> Points, double Median, bool SeenFromStart);

    internal static Row Of(TrackRow row) => new(row.At, row.Sample.PressureAltitudeFt ?? row.Sample.AltitudeFt,
        row.Sample.PressureAltitudeFt is not null, row.Paused, row.Sample.OnGround);

    /// <param name="stages">The flight's stage rows; <paramref name="takeOff"/> and <paramref name="landed"/> are theirs.</param>
    public static (DateTimeOffset? Climb, DateTimeOffset? Descent) From(IReadOnlyList<TrackRow> rows, IReadOnlyList<StageRow> stages,
        DateTimeOffset? takeOff, DateTimeOffset? landed)
    {
        var (climb, descent, _) = Work(rows.Select(Of).ToList(), stages, takeOff, landed);
        return (climb, descent);
    }

    /// <returns>Null for what can't be told. The level is the highest flown for a while, in feet of pressure altitude.</returns>
    internal static (DateTimeOffset? Climb, DateTimeOffset? Descent, double? FlownLevelFt) Work(IReadOnlyList<Row> rows,
        IReadOnlyList<StageRow> stages, DateTimeOffset? takeOff, DateTimeOffset? landed)
    {
        stages = [.. stages.Standing()];
        var levels = Levels(rows);
        var approach = stages.FirstOrDefault(s => s.Stage == FlightStage.Approach);
        var anchor = approach is not null ? approach.At ?? approach.NoticedAt
            : landed ?? stages.LastOrDefault(s => s.Stage == FlightStage.TaxiIn)?.NoticedAt ?? DateTimeOffset.MaxValue;

        // The last level part near the highest one: a level-off well below it is part of the climb or descent.
        var highest = levels.Count == 0 ? 0 : levels.Max(l => l.Median);
        // Up to the descent so is the level the last step climb began at. On the way down it is one on the way.
        var first = levels.FindIndex(l => l.Median >= highest - Rules.LevelRangeFt);
        var below = first > 0 && levels[first].Median - levels[first - 1].Median <= Rules.StepClimbFt ? levels[first - 1].Median - Rules.LevelRangeFt / 2 : highest;
        var descent = stages.Where(s => s.Stage == FlightStage.Descent).Select(s => s.At ?? s.NoticedAt).LastOrDefault(at => at <= anchor, DateTimeOffset.MaxValue);
        var cruise = levels.LastOrDefault(l => l.Points[0].At < anchor
            && (l.Median >= highest - Rules.CruiseToClimbFt || l.Median >= below && l.Points[0].At < descent));

        // The cruise at the planned level is told before its level is long enough to be found here.
        var told = stages.FirstOrDefault(s => s is { Stage: FlightStage.Cruise, Basis: StageBasis.Observed } && (s.At ?? s.NoticedAt) >= takeOff);
        var toldEarly = told is not null && !levels.Exists(l => l.Points[^1].At >= (told.At ?? told.NoticedAt));

        return (toldEarly ? told!.At : cruise is null ? null : TopOfClimb(levels, cruise, takeOff),
            cruise is null ? null : TopOfDescent(stages, rows, cruise, anchor),
            levels.Where(l => l.Points[0].Pressure).Select(l => (double?)l.Median).Max());
    }

    private static DateTimeOffset? TopOfClimb(List<Level> levels, Level cruise, DateTimeOffset? takeOff)
    {
        if (takeOff is not { } from) return null;
        // The first level part at the cruise or above it: a later step down, to the cruise, is not the climb's end.
        var first = levels.First(l => l == cruise
            || (l.Points[0].At >= from && l.Median >= cruise.Median - Rules.LevelRangeFt));
        return first.SeenFromStart ? first.Points[0].At : null;
    }

    private static DateTimeOffset? TopOfDescent(IReadOnlyList<StageRow> stages, IReadOnlyList<Row> rows, Level cruise, DateTimeOffset anchor)
    {
        if (stages.Any(s => s is { Stage: FlightStage.Descent, Basis: StageBasis.Inferred })) return null;
        var held = cruise.Points.LastOrDefault(p => p.At <= anchor && p.Feet >= cruise.Median - TopOfDescentDropFt);
        if (held.At == default) return null;

        // The level part may have been closed at its last level sample: the aircraft holds on while it stays near.
        var left = held.At;
        foreach (var row in rows)
        {
            if (row.At <= held.At || row.At > anchor) continue;
            if ((row.At - left).TotalSeconds > Rules.GapSeconds || row.Feet is not { } feet
                || feet < cruise.Median - TopOfDescentDropFt || feet > cruise.Median + Rules.LevelRangeFt) break;
            left = row.At;
        }

        // Everything from there to the anchor has to be there, and no climb may follow.
        var previous = left;
        foreach (var row in rows)
        {
            if (row.At <= left || row.At > anchor) continue;
            if ((row.At - previous).TotalSeconds > Rules.GapSeconds) return null;
            previous = row.At;
            if (row.Paused) continue;
            if (row.Feet is not { } feet || feet > cruise.Median + Rules.LevelRangeFt) return null;
        }
        if (anchor != DateTimeOffset.MaxValue && (anchor - previous).TotalSeconds > Rules.GapSeconds) return null;
        return left;
    }

    /// <summary>
    /// Every airborne stretch of at least two unpaused minutes within 300 ft, from one altitude source and with no
    /// recording gap inside.
    /// </summary>
    private static List<Level> Levels(IReadOnlyList<Row> rows)
    {
        List<Level> levels = [];
        List<Point> window = [];
        // The window's range: kept as points come in, worked out again only when the window is cut.
        double low = 0, high = 0;
        var time = 0.0;
        Row? previous = null;
        var seen = false; // the sample before the window's first was there to show it was not level yet

        void Close()
        {
            if (window.Count > 0 && window[^1].Time - window[0].Time >= Rules.LevelSeconds)
            {
                var sorted = window.Select(p => p.Feet).Order().ToList();
                var median = (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2;
                levels.Add(new([.. window], median, seen));
            }
            window.Clear();
        }

        bool Fits(Point point) => window[0].Pressure == point.Pressure
            && Math.Max(point.Feet, high) - Math.Min(point.Feet, low) <= Rules.LevelRangeFt;

        var continuous = false;
        foreach (var row in rows)
        {
            var gap = previous is { } p && (row.At - p.At).TotalSeconds > Rules.GapSeconds;
            if (previous is { Paused: false } q && !row.Paused && !gap) time += (row.At - q.At).TotalSeconds;
            previous = row;
            if (gap) { Close(); continuous = false; }
            if (row.Paused) continue;
            if (row.OnGround != false || row.Feet is not { } feet)
            {
                Close();
                continuous = row.OnGround == true;
                continue;
            }
            var point = new Point(row.At, feet, row.Pressure, time);
            if (window.Count > 0 && !Fits(point))
            {
                if (window[^1].Time - window[0].Time >= Rules.LevelSeconds) Close();
                else
                {
                    // Keeps the longest run of latest samples that is still within range.
                    while (window.Count > 0 && !Fits(point))
                    {
                        window.RemoveAt(0);
                        seen = true;
                        if (window.Count > 0) (low, high) = (window.Min(w => w.Feet), window.Max(w => w.Feet));
                    }
                }
            }
            if (window.Count == 0) (seen, low, high) = (continuous, feet, feet);
            else (low, high) = (Math.Min(low, feet), Math.Max(high, feet));
            window.Add(point);
            continuous = true;
        }
        Close();
        return levels;
    }
}
