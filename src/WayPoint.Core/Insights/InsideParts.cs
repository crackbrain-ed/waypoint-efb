namespace WayPoint.Core.Insights;

/// <summary>
/// What is inside the parts of an evening beside what <see cref="AccountView"/> has: its steps, its services and its pushback are there. Of
/// the air the wind told and met and the start of descent are in the flight's page already.
/// </summary>
/// <param name="Steps">The middle of each step over the last 20 evenings before this one, over all aircraft. Empty when there is no evening.</param>
/// <param name="ToGo">Flights still to be read. Until then no step has a middle.</param>
/// <param name="Level">Minutes flown level on the way down. Null without a reason: still to come.</param>
public sealed record InsideView(IReadOnlyList<StepMiddle> Steps, int ToGo, TaxiInside TaxiOut, TaxiInside TaxiIn, ToldSide Level);

/// <summary>A taxi beside the earlier ones at its airport, over all aircraft. All in whole minutes.</summary>
/// <param name="Airport">Null: can't tell.</param>
/// <param name="Plan">Null: the reason of the part says why.</param>
/// <param name="Middle">Over the flights there before this one. Null under 8 of them, and while one is still to come.</param>
/// <param name="Longest">Of the same flights. Null under 2.</param>
public sealed record TaxiInside(string? Airport, int? Plan, AnswerFigure Middle, double? Longest)
{
    /// <summary>The way to the flights that <paramref name="Middle"/> is of.</summary>
    public CountSets? Sets { get; init; }
}

/// <summary>Only what was before a flight is counted, so what its page says stays the same as the book grows. Pure.</summary>
public static class InsideParts
{
    /// <param name="rows">Oldest first.</param>
    /// <param name="at">Which of them it is.</param>
    /// <param name="account">Its own.</param>
    public static InsideView Of(IReadOnlyList<BookRow> rows, int at, AccountView account)
    {
        var row = rows[at];
        var steps = Answers.StepsOf(rows.Take(at + 1).ToList()) is { } told && ReferenceEquals(told.Row, row) ? told.Steps : [];
        // One that is still to be read may be among the 20.
        if (row.Unread > 0) steps = steps.Select(s => s with { Middle = null }).ToList();

        TaxiInside Taxi(string end, string? airport, string part, Func<LogbookFlight, double?> of)
        {
            var plan = account.Parts.Single(p => p.Id == part).Planned;
            if (FlightSet.Of((end, airport), ("before", FlightSet.Moment(row.Flight.At))) is not { } set) return new(airport, plan, new(null, 0, 0, row.Unread), null);
            var there = set.Part(rows, new(BookRow.CentrelineTold));
            var (taxis, toGo) = (there.Met.Select(r => of(r.Flight)).OfType<double>().ToList(), row.Unread + there.ToCome.Count);
            double? From(int fewest, Func<double> say) => toGo > 0 || taxis.Count < fewest ? null : Answers.Whole(say());
            var way = row.Unread == 0 && there.Met.Count > 0 ? set.Text : null;
            return new(airport, plan, new(From(InsightsRules.TaxiMiddle, () => LogbookQueries.Median(taxis)!.Value), taxis.Count, there.Met.Count, toGo), From(InsightsRules.TaxiLongest, taxis.Max))
            {
                Sets = CountSets.Of(("middle.of", way)),
            };
        }
        return new(steps, row.Unread, Taxi("from", row.Flight.Departure, EveningAccount.TaxiOut, f => LogbookQueries.Minutes(f.OffBlocks, f.TakeOff)),
            Taxi("to", row.End, EveningAccount.TaxiIn, f => LogbookQueries.Minutes(f.Landed, f.OnBlocks)), FlightPage.InWhole(row, MetricKeys.DescentLevel));
    }
}
