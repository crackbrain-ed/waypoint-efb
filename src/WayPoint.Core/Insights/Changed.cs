namespace WayPoint.Core.Insights;

/// <summary>Most of the last values of a measure are higher, or lower, than most of the ones before them.</summary>
/// <param name="Measure">One of <see cref="Usual"/>'s.</param>
/// <param name="Over">Higher, else lower. That is no judgement.</param>
/// <param name="Count">How many of the last 20.</param>
/// <param name="Since">The flight with which it became so, and has been so without a break.</param>
/// <param name="Gaps">Among the last flights there is one whose value can't be told, or that can't be read.</param>
public sealed record ChangedView(string Measure, bool Over, int Count, BookRow Since, bool Gaps);

/// <summary>The one place that says whether something changed. The numbers of the rule are in <see cref="InsightsRules"/>.</summary>
public static class Changed
{
    /// <summary>Null: nothing changed, there are too few values to say, or some are still to come.</summary>
    /// <param name="rows">Oldest first.</param>
    /// <param name="type">The flights of this type alone, for a measure that is compared inside one.</param>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    public static ChangedView? Of(IReadOnlyList<BookRow> rows, string measure, string? type, Func<BookRow, bool> centrelineTold)
    {
        if (!Usual.Whole(rows, measure, type)) return null;
        var flights = Usual.Values(rows, measure, type, centrelineTold);
        var told = flights.Where(f => f.Value is not null).Select(f => (f.Row, Value: f.Value!.Value)).ToList();

        // What the last values that end with this one say: on which side, and how many are beyond. Null for no change.
        (bool Over, int Count)? At(int last)
        {
            var from = last + 1 - InsightsRules.ChangedFrom;
            if (from < 0) return null;
            var before = told.GetRange(from, InsightsRules.ChangedBefore).Select(f => f.Value).Order().ToList();
            var values = told.GetRange(from + InsightsRules.ChangedBefore, InsightsRules.ChangedLast);
            var over = values.Count(f => f.Value > before[InsightsRules.ChangedBeyond - 1]);
            var under = values.Count(f => f.Value < before[^InsightsRules.ChangedBeyond]);
            if (over < InsightsRules.ChangedCount && under < InsightsRules.ChangedCount) return null;
            if (measure == Usual.Centreline && !(Math.Abs(LogbookQueries.Median(values.Select(f => f.Value))!.Value
                - LogbookQueries.Median(before)!.Value) >= InsightsRules.CentrelineFeet)) return null;
            return over >= InsightsRules.ChangedCount ? (true, over) : (false, under);
        }

        if (At(told.Count - 1) is not { } now) return null;
        var since = told.Count - 1;
        while (At(since - 1) is { } before && before.Over == now.Over) since--;
        var first = told[^InsightsRules.ChangedLast].Row;
        // A flight that can't be read has no type: it may have been of this one.
        var gaps = flights.SkipWhile(f => !ReferenceEquals(f.Row, first)).Any(f => f.Value is null)
            || rows.SkipWhile(r => !ReferenceEquals(r, first)).Any(r => r.UnreadableAfter);
        return new(measure, now.Over, now.Count, told[since].Row, gaps);
    }

    /// <summary>The rule itself as a sentence. It never says that it got better: that is for a measure's goal to say.</summary>
    public static string Say(ChangedView changed)
    {
        var (what, over, under) = changed.Measure switch
        {
            Usual.Descent => ("starts of descent", "later against the plan than", "earlier against the plan than"),
            Usual.Speed => ("approaches", "faster at 1,000 ft, over the touchdown speed, than", "slower at 1,000 ft, over the touchdown speed, than"),
            Usual.Touchdown => ("landings", "higher in G than", "lower in G than"),
            Usual.Point => ("landings", "farther past the threshold than", "nearer to the threshold than"),
            Usual.Centreline => ("landings", "farther off the centreline than", "nearer to the centreline than"),
            Usual.AirTime => ("air times, without the wind,", "longer against the plan than", "shorter against the plan than"),
            Usual.Pushback => ("times from Dispatch to off blocks", "longer than", "shorter than"),
            _ => throw new ArgumentOutOfRangeException(nameof(changed), changed.Measure, null),
        };
        return $"{changed.Count} of your last {InsightsRules.ChangedLast} {what}{(changed.Gaps ? " wayPoint knows enough about" : "")} were "
            + $"{(changed.Over ? over : under)} {InsightsRules.ChangedBeyond} of the {InsightsRules.ChangedBefore} before them.";
    }
}
