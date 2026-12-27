namespace WayPoint.Core.Insights;

/// <summary>The last values of a measure are all on one side of the middle of the ones before them.</summary>
/// <param name="Measure">One of <see cref="Usual"/>'s.</param>
/// <param name="Over">Over the middle, else under it. That is no judgement.</param>
/// <param name="Middle">Of the 20 before the last 8.</param>
/// <param name="Since">The flight with which it became so, and has been so without a break.</param>
/// <param name="Gaps">Among the last flights there is one whose value can't be told, or that can't be read.</param>
public sealed record ChangedView(string Measure, bool Over, double Middle, BookRow Since, bool Gaps);

/// <summary>The one place that says whether something changed: eight in a row on one side of the middle of the twenty before them.</summary>
public static class Changed
{
    /// <summary>Null: nothing changed, or there are too few values to say.</summary>
    /// <param name="rows">Oldest first.</param>
    /// <param name="type">The flights of this type alone, for a measure that is compared inside one.</param>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    public static ChangedView? Of(IReadOnlyList<BookRow> rows, string measure, string? type, Func<BookRow, bool> centrelineTold)
    {
        var flights = Usual.Values(rows, measure, type, centrelineTold);
        var told = flights.Where(f => f.Value is not null).Select(f => (f.Row, Value: f.Value!.Value)).ToList();

        // The run that ends with this one: over, under, or null for none.
        (bool Over, double Middle)? RunTo(int last)
        {
            var from = last + 1 - InsightsRules.ChangedFrom;
            if (from < 0) return null;
            var middle = LogbookQueries.Median(told.GetRange(from, InsightsRules.ChangedBefore).Select(f => f.Value))!.Value;
            var run = told.GetRange(from + InsightsRules.ChangedBefore, InsightsRules.ChangedRun);
            return run.All(f => f.Value > middle) ? (true, middle) : run.All(f => f.Value < middle) ? (false, middle) : null;
        }

        if (RunTo(told.Count - 1) is not { } now) return null;
        var since = told.Count - 1;
        while (RunTo(since - 1) is { } before && before.Over == now.Over) since--;
        var first = told[^InsightsRules.ChangedRun].Row;
        // A flight that can't be read has no type: it may have been of this one.
        var gaps = flights.SkipWhile(f => !ReferenceEquals(f.Row, first)).Any(f => f.Value is null)
            || rows.SkipWhile(r => !ReferenceEquals(r, first)).Any(r => r.UnreadableAfter);
        return new(measure, now.Over, now.Middle, told[since].Row, gaps);
    }

    /// <summary>The rule itself as a sentence. It never says that it got better: that is for a measure's goal to say.</summary>
    public static string Say(ChangedView changed)
    {
        var (what, over, under) = changed.Measure switch
        {
            Usual.Descent => ("starts of descent", "later against the plan than", "earlier against the plan than"),
            Usual.Speed => ("approaches", "faster at 1,000 ft, over the touchdown speed, than", "slower at 1,000 ft, over the touchdown speed, than"),
            Usual.Touchdown => ("landings", "over", "under"),
            Usual.Point => ("landings", "farther past the threshold than", "nearer to the threshold than"),
            Usual.Centreline => ("landings", "farther off the centreline than", "nearer to the centreline than"),
            Usual.AirTime => ("air times, without the wind,", "longer against the plan than", "shorter against the plan than"),
            Usual.Pushback => ("times from Dispatch to off blocks", "longer than", "shorter than"),
            _ => throw new ArgumentOutOfRangeException(nameof(changed), changed.Measure, null),
        };
        return $"Your last {InsightsRules.ChangedRun} {what}{(changed.Gaps ? " that can be told" : "")} were all "
            + $"{(changed.Over ? over : under)} the middle of the {InsightsRules.ChangedBefore} before them.";
    }
}
