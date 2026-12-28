using WayPoint.Core.Recording;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Insights;

/// <summary>
/// How long a flight was level on its way down: from the start of descent to 3,000 ft above the height of the wheel contact, or to the
/// climb of the first go-around where that comes before. Pure. What can't be told has a reason and no guess.
/// </summary>
internal static class LevelInDescent
{
    private const double EndsAtFt = 3000, ShortestSeconds = 60;
    private static readonly StageRules Rules = new();

    /// <param name="takeOff">Without one the recording can begin in the descent, and what looks like the cruise is a level on the way down.</param>
    /// <param name="descent">The start of descent, as <see cref="FlightTops"/> tells it: after the last level part of the cruise and its steps.</param>
    /// <param name="flownLevelFt">The highest level flown for a while, in feet of pressure altitude.</param>
    /// <param name="contact">The row of the wheel contact.</param>
    /// <param name="goAround">The climb of the first go-around.</param>
    public static (double? Minutes, string? Reason) Of(IReadOnlyList<TrackRow> rows, Timeline timeline, DateTimeOffset? takeOff, DateTimeOffset? descent,
        double? flownLevelFt, TrackRow? contact, DateTimeOffset? goAround)
    {
        (double?, string?) None(string reason) => (null, reason);
        if (takeOff is not { } off) return None(Reasons.NoTakeOff);
        if (contact?.Sample.AltitudeFt is not { } field) return None(Reasons.NotRecorded);
        // A silence hides the start, and before it the aircraft can have been higher in one.
        if (timeline.Silent(off, descent ?? contact.At)) return None(Reasons.Gap);
        if (descent is not { } start || flownLevelFt is not { } top) return None(Reasons.NoTops);

        List<TrackRow> way = [];
        var (begins, ends) = (false, false);
        foreach (var row in rows)
        {
            if (row.At < off || row.Paused) continue;
            if (row.At < start)
            {
                // It was higher and never level there: the level it left was one on the way down.
                if (row.Sample.PressureAltitudeFt > top + Rules.DescentDropFt) return None(Reasons.NoTops);
                continue;
            }
            if (row.At > goAround) { ends = true; break; }
            if (row.Sample is not { AltitudeFt: { } altitude, PressureAltitudeFt: not null }) return None(Reasons.NotRecorded);
            way.Add(row);
            if (altitude <= field + EndsAtFt) { ends = true; break; }
            begins = true;
        }
        // A flight that was never above that height has no way down to count.
        if (!begins || !ends) return None(Reasons.NoTops);
        if (timeline.Fault(start, way[^1].At) is { } fault) return None(fault);
        return (Level(way, timeline) / 60, null);
    }

    /// <summary>The seconds of every stretch of a minute or more within <see cref="StageRules.LevelRangeFt"/>, no second twice.</summary>
    private static double Level(List<TrackRow> way, Timeline timeline)
    {
        var (sum, first) = (0d, 0);
        double Held(int last) => timeline.Seconds(way[first].At, way[last].At);
        double Feet(int i) => way[i].Sample.PressureAltitudeFt!.Value;
        var (low, high) = (Feet(0), Feet(0));
        for (var i = 1; i < way.Count; i++)
        {
            if (Math.Max(high, Feet(i)) - Math.Min(low, Feet(i)) > Rules.LevelRangeFt)
            {
                if (Held(i - 1) is >= ShortestSeconds and var held) (sum, first) = (sum + held, i);
                // Keeps the longest run of latest samples that is still within the range.
                (low, high) = (Feet(i), Feet(i));
                var from = i;
                while (from > first && Math.Max(high, Feet(from - 1)) - Math.Min(low, Feet(from - 1)) <= Rules.LevelRangeFt)
                {
                    from--;
                    (low, high) = (Math.Min(low, Feet(from)), Math.Max(high, Feet(from)));
                }
                first = from;
            }
            else (low, high) = (Math.Min(low, Feet(i)), Math.Max(high, Feet(i)));
        }
        return Held(way.Count - 1) is >= ShortestSeconds and var last ? sum + last : sum;
    }
}
