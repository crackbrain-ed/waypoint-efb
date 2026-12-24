namespace WayPoint.Core.Insights;

/// <summary>
/// The time from Start to pushback, split by what is stored. What can't be told apart is called that. Other programs get
/// no piece: their marks say when wayPoint tried them, not when they were seen running.
/// </summary>
public static class Evenings
{
    public const string WayPoint = "waypoint", Pilot = "pilot", Tool = "tool", Unknown = "unknown";
    /// <summary>The steps of wayPoint's own that a recording holds a press and an end of.</summary>
    public const string Book = "book", Plan = "plan", File = "file";
    private const string LoadAtOrigin = "loadAtOrigin", Sim = "msfs2024";

    /// <summary>Only a flight with a Start and a known off blocks after it has an evening.</summary>
    public static double? Minutes(LogbookFlight flight) =>
        flight is { StartAt: { } start, OffBlocks: { } off } && off > start ? (off - start).TotalMinutes : null;

    public static IReadOnlyList<Piece> Split(LogbookFlight flight)
    {
        if (Minutes(flight) is not { } total) return [];
        var (start, end) = (flight.StartAt!.Value, flight.OffBlocks!.Value);
        var facts = flight.Evening;
        List<(string Kind, string? Step, DateTimeOffset From, DateTimeOffset To)> spans = [];

        void Add(string kind, DateTimeOffset? from, DateTimeOffset? to, string? step = null)
        {
            if (from is not { } a) return;
            var (x, y) = (a > start ? a : start, to is { } b && b < end ? b : end);
            if (y > x) spans.Add((kind, step, x, y));
        }

        // The kinds in the order they win.
        foreach (var press in facts.PlanPressed)
            if (facts.PlanPicked.Where(p => p >= press).Order().Cast<DateTimeOffset?>().FirstOrDefault() is { } picked)
                Add(WayPoint, press, picked, Plan);
        if (facts.Booked is { } booked) Add(WayPoint, facts.BookingPressed, booked, Book);
        // The press is wayPoint's until the feed proved it.
        if (facts.Asks.FirstOrDefault(a => a.Id == "submitFiling")?.ClosedAt is { } proof) Add(WayPoint, facts.FilingPressed, proof, File);

        foreach (var ask in facts.Asks.Where(a => a.Id != LoadAtOrigin)) Add(Pilot, ask.RaisedAt, ask.ClosedAt);
        // A program that didn't start, or that wayPoint left to the pilot, is an ask too.
        foreach (var mark in facts.Tools.Where(m => m.State is "didntStart" or "cantTell" or "left" || m.ClosedHow is not null))
            Add(Pilot, mark.RaisedAt, mark.ClosedAt);

        foreach (var mark in facts.Tools.Where(m => m is { Tool: Sim, State: "running" }))
            Add(Tool, mark.TriedAt, flight.FirstSampleAt);

        foreach (var ask in facts.Asks.Where(a => a.Id == LoadAtOrigin))
            Add(Pilot, ask.RaisedAt > flight.FirstSampleAt ? ask.RaisedAt : flight.FirstSampleAt, ask.ClosedAt);

        var cuts = spans.SelectMany(s => new[] { s.From, s.To }).Append(start).Append(end).Distinct().Order().ToList();
        List<Piece> pieces = [];
        for (var i = 1; i < cuts.Count; i++)
        {
            var (from, to) = (cuts[i - 1], cuts[i]);
            var span = spans.FirstOrDefault(s => s.From <= from && s.To >= to);
            var (kind, step) = (span.Kind ?? Unknown, span.Step);
            var (a, b) = ((from - start).TotalMinutes, to == end ? total : (to - start).TotalMinutes);
            if (pieces.Count > 0 && pieces[^1].Kind == kind && pieces[^1].Step == step) pieces[^1] = pieces[^1] with { To = b };
            else pieces.Add(new(kind, a, b) { Step = step });
        }
        return pieces;
    }

    /// <summary>When a newer plan was read between Start and pushback, in minutes from Start.</summary>
    public static IReadOnlyList<double> NewPlans(LogbookFlight flight) =>
        Minutes(flight) is null ? [] : flight.Evening.PlanPicked.Order().Skip(1)
            .Where(at => at >= flight.StartAt && at <= flight.OffBlocks).Select(at => (at - flight.StartAt!.Value).TotalMinutes).ToList();

    /// <summary>What the checks stored at off blocks said differed, and each newer plan that was read.</summary>
    public static CaughtView Caught(IReadOnlyList<BookRow> rows, DateOnly today, TimeZoneInfo zone)
    {
        var from = today.AddDays(1 - InsightsRules.CaughtDays);
        DateOnly Date(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        var items = rows.SelectMany(r =>
                r.Flight.Evening.Checks.Where(c => c.State == "differs").Select(c => (c.At, Item: new CaughtItem(Date(c.At), c.Id, c.Note, true)))
                    .Concat(r.Flight.Evening.PlanPicked.Order().Skip(1).Select(at => (At: at, Item: new CaughtItem(Date(at), "planRead", null, false)))))
            .Where(c => c.Item.Date >= from && c.Item.Date <= today)
            .OrderByDescending(c => c.At).Select(c => c.Item).ToList();
        return new(items.Count, items.Select(i => i.Date).Distinct().Count(), items);
    }
}
