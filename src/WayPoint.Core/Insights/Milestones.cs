namespace WayPoint.Core.Insights;

/// <summary>Firsts, streaks and round numbers from the pilot's own flights.</summary>
public static class Milestones
{
    /// <summary>Newest first; of one day, the rarer first.</summary>
    public static IReadOnlyList<Milestone> From(IReadOnlyList<BookRow> rows)
    {
        List<(int Flight, int Rank, Milestone Milestone)> found = [];
        var landed = new HashSet<string>();
        var types = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var minutes = 0d;
        var scored = 0;
        (int Number, int Flight)? best = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (i == 0) found.Add((i, 0, new("firstFlight", row.Date, From: row.Flight.Departure, To: row.To)));
            if (row.To is { } code && landed.Add(code)) found.Add((i, 2, new("firstLanding", row.Date, Code: code, Value: row.Rate)));
            if (row.Aircraft is { } type && types.Add(type))
                found.Add((i, 3, new("firstType", row.Date, Type: type, Code: row.Flight.Registration)));
            if (IsFlightsMark(i + 1)) found.Add((i, 1, new("flights", row.Date, Count: i + 1)));
            var before = minutes;
            minutes += row.BlockMinutes ?? 0;
            for (var mark = 50; mark * 60 <= minutes; mark += 50)
                if (mark * 60 > before) found.Add((i, 1, new("hours", row.Date, Count: mark)));
            if (row.Landing.Number is { } number)
            {
                scored++;
                // The latest on a tie.
                if (best is null || number >= best.Value.Number) best = (number, i);
            }
        }
        if (best is { } top && scored > InsightsRules.BestNeedsEarlier)
            found.Add((top.Flight, 4, new("bestScore", rows[top.Flight].Date, Code: rows[top.Flight].To, Value: top.Number)));

        void Streak(string kind, Func<BookRow, bool?> met)
        {
            if (InARow(rows, met).Now is not (>= InsightsRules.StreakFrom and var count)) return;
            // Its day is that of the newest flight it counts, not of one passed over since.
            var newest = rows.Count - 1;
            while (met(rows[newest]) is null) newest--;
            found.Add((newest, 5, new(kind, rows[newest].Date, Count: count)));
        }
        Streak("bandStreak", SoftOrGood);
        Streak("stableStreak", r => r.Stable1000 == true);

        return found.OrderByDescending(f => f.Flight).ThenByDescending(f => f.Rank).Select(f => f.Milestone).ToList();
    }

    public static NextMilestone? Next(IReadOnlyList<BookRow> rows)
    {
        if (rows.Count == 0) return null;
        var hours = rows.Sum(r => r.BlockMinutes ?? 0) / 60;
        var mark = ((int)(hours / 50) + 1) * 50;
        var streak = TouchdownRun(rows).Now;
        var ten = (streak / 10 + 1) * 10;
        return new(mark, (int)Math.Ceiling(mark - hours), new(ten, ten - streak));
    }

    /// <summary>The one count of soft or good landings in a row: for the hero, the next full ten and the milestone.</summary>
    public static RunView TouchdownRun(IReadOnlyList<BookRow> rows) => InARow(rows, SoftOrGood);

    /// <summary>Null for a landing known by its rate alone, which a run passes over. One nothing is known of is no landing to count on across.</summary>
    private static bool? SoftOrGood(BookRow row) => Touchdown.IsSoftOrGood(row.Touchdown.Word) ?? (row.Rate is null ? false : null);

    /// <summary>
    /// Flights in a row, whatever days lie between: up to the newest, and the most there ever were. A flight whose rows
    /// can't be read ends the run, for nobody knows how it went.
    /// </summary>
    /// <param name="met">Null: passed over, it neither adds to the run nor ends it.</param>
    private static RunView InARow(IReadOnlyList<BookRow> rows, Func<BookRow, bool?> met)
    {
        var (now, longest) = (0, 0);
        foreach (var row in rows)
        {
            now = met(row) is { } counts ? counts ? now + 1 : 0 : now;
            longest = Math.Max(longest, now);
            if (row.UnreadableAfter) now = 0;
        }
        return new(now, longest);
    }

    /// <summary>Judged in whole ft/min, as the rate is shown.</summary>
    public static bool InBand(double rate, ScoreDraft draft) =>
        Math.Round(rate, MidpointRounding.AwayFromZero) is var shown && shown >= draft.BandFromFpm && shown <= draft.BandToFpm;

    private static bool IsFlightsMark(int n) => n is 25 or 50 || (n >= 100 && n % 100 == 0);
}
