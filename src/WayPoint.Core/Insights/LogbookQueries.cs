using System.Globalization;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Insights;

/// <summary>Every number of the pages, one method each. No clock and no I/O; rows come oldest first.</summary>
public static class LogbookQueries
{
    public static double? Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? null : (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2;
    }

    /// <summary>The median of what could be told of <paramref name="values"/>.</summary>
    public static Figure MedianOf(IReadOnlyCollection<double?> values) =>
        new(Median(values.OfType<double>()), values.OfType<double>().Count(), values.Count);

    public static Figure SumOf(IReadOnlyCollection<double?> values) =>
        new(values.OfType<double>().Any() ? values.OfType<double>().Sum() : null, values.OfType<double>().Count(), values.Count);

    /// <summary>Null unless both are known and the second is the later one. So a taxi is counted.</summary>
    internal static double? Minutes(DateTimeOffset? from, DateTimeOffset? to) => from is { } a && to is { } b && b > a ? (b - a).TotalMinutes : null;

    /// <summary>The middle of a value of these flights: none while it is still to come for one of them.</summary>
    private static Figure Middle(IReadOnlyCollection<BookRow> flights, Func<BookRow, double?> of, params string[] keys) =>
        BookRow.Whole(flights, keys) ? MedianOf(flights.Select(of).ToList()) : new(null, 0, flights.Count);

    private static SetWays Ways(IReadOnlyList<BookRow> rows) => new(rows, new(BookRow.CentrelineTold));

    private static StableShare Stable(IReadOnlyCollection<BookRow> flights) =>
        BookRow.Whole(flights, MetricKeys.Stable) ? StableOf(flights.Select(r => r.Stable1000).ToList()) : new(0, 0, flights.Count);

    /// <summary>A rolling median, from the point the window has five values.</summary>
    public static IReadOnlyList<double?> Rolling(IReadOnlyList<double> values, int window) => values
        .Select((_, i) => i + 1 < InsightsRules.ShortWindow ? null : Median(values.Take(i + 1).TakeLast(window))).ToList();

    public static StableShare StableOf(IReadOnlyCollection<bool?> gates) =>
        new(gates.Count(g => g == true), gates.Count(g => g is not null), gates.Count(g => g is null));

    public static InsightsView View(IReadOnlyList<BookRow> rows, int completed, int unreadable, CoachingView coaching,
        DateTimeOffset now, TimeZoneInfo zone, ScoreDraft draft, IReadOnlyList<ImportedSession>? imported = null, int unread = 0, BesideTheBook? beside = null)
    {
        // Half a book is no book: until each flight is read nothing is added up.
        var (book, all, flown) = (rows, BookRow.Counted(rows), rows);
        rows = all;
        if (unread > 0) (rows, flown, imported) = ([], [], null);
        imported ??= [];
        // Everything that is not handed these counts recorded flights alone.
        var counted = ImportedHistory.Counted(imported, flown, zone);
        var usual = Usual.Of(all, BookRow.CentrelineTold);
        // These say themselves how many flights are still to be read, so they are handed the ones that are there.
        var own = beside is null ? null : new OwnFlights(all, unread, unreadable, beside.Unfinished, counted);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        return new(InsightsRules.Method, draft.Name, now, today, all.Count + unread, unreadable, all.Count == 0 ? null : all[^1].Date,
            new(draft.BandFromFpm, draft.BandToFpm),
            new(Week(rows, today, draft), Scores(rows), Form(rows))
                { Run = rows.Count < InsightsRules.RunFlights || !BookRow.Whole(rows, MetricKeys.Touchdown) ? null : Milestones.TouchdownRun(rows), ScoresMixed = ScoresMixed(rows) },
            You(rows, today, draft, counted, flown),
            Types(rows, draft, flown),
            Airports(rows, counted),
            EveningsOf(rows, today, zone),
            all.Zip(usual, Row).Reverse().ToList(),
            coaching,
            ImportedHistory.View(imported, counted, rows, Codes(rows).ToHashSet()))
            {
                Waiting = all.Count(r => r.Flight.Waits) + unread, Unread = unread,
                WithoutValues = all.Count(r => r.Flight.WaitsFor(MetricKeys.Score)) + unread,
                Last = all.Count == 0 ? null : new(all[^1].Flight.Id, usual[^1], Account(all[^1])),
                Before = own is not null && beside!.Next is { } next ? BeforeYouGo.Of(next, own, beside.Places, coaching.Goals) : null,
                FlyNext = own is not null && beside!.Next is null ? FlyNext.Of(own, beside.Places, beside.SimNow) : null,
                Answers = Answers.Of(all, unread, BookRow.CentrelineTold, beside?.Seen ?? new Dictionary<(string, string?), DateTimeOffset>()),
                Chapters = InWholeMinutes(Chapters.Of(book, unreadable, counted)),
                Marks = Marks.Of(all, unreadable),
                Stopped = all.Count == book.Count ? null : book.Reverse().Select((r, at) => (Row: r, At: at)).Where(s => s.Row.Stopped)
                    .Select(s => new StoppedRow(s.At, Row(s.Row, new(0, false, 0, null, [])))).ToList(),
            };
    }

    internal static AccountView Account(BookRow row) => Account(EveningAccount.Of(row));

    internal static AccountView Account(AccountView account)
    {
        return account with { NewPlanAt = account.NewPlanAt.Select(WholeMinutes).ToList() };
    }

    private static double WholeMinutes(double minutes) => Math.Round(minutes, MidpointRounding.AwayFromZero);

    /// <summary>The sums of the months and the years, as fine as a page has them.</summary>
    private static ChaptersView InWholeMinutes(ChaptersView view)
    {
        static Figure Whole(Figure figure) => figure with { Value = figure.Value is { } v ? WholeMinutes(v) : null };
        static ChapterView Of(ChapterView c) => c with { AirMinutes = Whole(c.AirMinutes), PushbackMinutes = Whole(c.PushbackMinutes) };
        return view with
        {
            Months = view.Months.Select(Of).ToList(),
            Years = view.Years.Select(y => y with { Year = Of(y.Year), AirMinutes = y.AirMinutes.Select(Whole).ToList() }).ToList(),
        };
    }

    public static LogRow Row(BookRow r, UsualView usual) => new(r.Flight.Id, r.Date, r.Flight.Departure, r.To, r.ToReason, r.Aircraft,
        r.Flight.Registration, r.Flight.Callsign, r.BlockMinutes, r.Rate, new(r.Landing.State, r.Landing.Number),
        new(r.Score.State, r.Score.Number), r.Stable1000, r.Stable500)
    { G = r.Touchdown.G, Word = r.Touchdown.Word, GReason = r.Touchdown.Reason,
        StoodOut = usual.StoodOut ?? (usual.Waits ? "waits" : usual.Ready ? "nothing" : "tooFew"),
        Measures = usual.Measures.Select(m => m.Value).ToList(),
        LandedAt = r.LandedAt, Ended = Session.EndedView.Of(r.Flight.Judged),
        PlannedTo = r.ToReason is "endedElsewhere" or Reasons.NotAsPlanned && r.LandedAt != r.Flight.Destination ? r.Flight.Destination : null,
        AtStand = usual is { StoodOut: null, Waits: false, Ready: false } ? EveningAccount.Of(r).AtStand : null,
        RunwayToCome = r.Flight.WaitsFor(MetricKeys.LandingRunway, MetricKeys.LandingPoint, MetricKeys.LandingCrosswind), Runway = BeforeYouGo.RunwayOf(r), Across = Together.WindAcross(r),
        WindLeft = AnswerPages.Told(r, MetricKeys.LandingCrosswind), WindAhead = AnswerPages.Told(r, MetricKeys.LandingHeadwind),
        Side = SideOf(r, BookRow.CentrelineTold), Exact = ExactOf(r) };

    /// <summary>Feet from the centreline as they are shown, plus to the right. Null: can't tell.</summary>
    internal static double? SideOf(BookRow r, Func<BookRow, bool> centrelineTold) =>
        Usual.Value(r, Usual.Centreline, centrelineTold) is { } off ? off * Math.Sign(r.Flight.Metric(MetricKeys.LandingCentreline)!.Value) + 0.0 : null;

    /// <summary>The place is the sim's own; false: it is "about". Null without a place.</summary>
    internal static bool? ExactOf(BookRow r) =>
        (r.Flight.Metric(MetricKeys.LandingPoint) ?? r.Flight.Metric(MetricKeys.LandingCentreline)) is null ? null : r.Flight.Metric(MetricKeys.LandingExact) == 1;

    public static WeekView Week(IReadOnlyList<BookRow> rows, DateOnly today, ScoreDraft draft)
    {
        var week = rows.Where(r => r.Date > today.AddDays(-7) && r.Date <= today).ToList();
        // A count of some of its flights would read as one of the week.
        var judged = BookRow.Whole(week, [.. MetricKeys.Touchdown, .. MetricKeys.Stable]) ? week : [];
        var rates = judged.Select(r => r.Rate).OfType<double>().ToList();
        var latest = rows.Count == 0 ? null : rows[^1];
        return new(week.Count, rates.Count, rates.Count(r => Milestones.InBand(r, draft)),
            judged.Count(r => r.Stable1000 is not null), judged.Count(r => r.Stable1000 == true),
            latest is null ? null : new(latest.Date, latest.Flight.Departure, latest.To, latest.Rate, latest.Stable1000)
                { G = latest.Touchdown.G, Word = latest.Touchdown.Word });
    }

    /// <summary>The scores of the last 20 flights, with the rolling median of five landing scores.</summary>
    public static IReadOnlyList<ScorePoint> Scores(IReadOnlyList<BookRow> rows)
    {
        List<double> landings = [];
        List<ScorePoint> points = [];
        foreach (var r in rows)
        {
            // The five start anew after a flight that waits: which ones they are is not known before it is there.
            if (r.ScoreWaits) landings.Clear();
            if (r.Landing.Number is { } n) landings.Add(n);
            var median = r.Landing.Number is not null && landings.Count >= InsightsRules.ShortWindow
                ? Median(landings.TakeLast(InsightsRules.ShortWindow)) : null;
            points.Add(new(r.Flight.Id, r.Date, r.Landing.Number, r.Score.Number, median));
        }
        return points.TakeLast(InsightsRules.Last).ToList();
    }

    /// <summary>
    /// Whether <see cref="Scores"/> puts landing scores without the place on the runway beside ones that count it: those shown, and the
    /// earlier ones their medians go over.
    /// </summary>
    public static bool ScoresMixed(IReadOnlyList<BookRow> rows)
    {
        var shown = rows.TakeLast(InsightsRules.Last).Count(r => r.Landing.Number is not null);
        return shown > 0 && Mixed(rows.Where(r => r.Landing.Number is not null).TakeLast(shown + InsightsRules.ShortWindow - 1));
    }

    /// <summary>Landing scores of both kinds: from before 1.0.16, when the place did not count, and later ones in which it does.</summary>
    private static bool Mixed(IEnumerable<BookRow> scored)
    {
        var parts = scored.SelectMany(r => r.Landing.Parts).Where(p => p.Id is "aiming" or "centreline").ToList();
        return parts.Any(p => p.Reason == Reasons.Before1016) && parts.Any(p => p.Points is not null);
    }

    /// <summary>A point per told touchdown rate.</summary>
    /// <param name="draw">How many of the newest points are drawn; the median is worked out over all of them.</param>
    public static TrendView Trend(IReadOnlyList<BookRow> rows, ScoreDraft draft, int? draw = null)
    {
        var told = rows.Where(r => r.Rate is not null).ToList();
        var medians = BookRow.Whole(rows, "landing.rate") ? Rolling(told.Select(r => r.Rate!.Value).ToList(), InsightsRules.Window) : new double?[told.Count];
        var scored = rows.Where(r => r.Landing.Number is not null).ToList();
        // The latest on a tie.
        var best = !rows.Any(r => r.ScoreWaits) && scored.Count > InsightsRules.BestNeedsEarlier ? scored.MaxBy(r => (r.Landing.Number, r.Local))?.Flight.Id : null;
        var points = told.Select((r, i) => new TrendPoint(r.Flight.Id, r.Date, r.Rate!.Value, Milestones.InBand(r.Rate.Value, draft),
            medians[i], r.Flight.Id == rows[^1].Flight.Id, r.Flight.Id == best)
            { G = r.Touchdown.G, Word = r.Touchdown.Word }).ToList();
        return new(draw is { } n ? points.TakeLast(n).ToList() : points, rows.Count) { BestMixed = best is not null && Mixed(scored) };
    }

    public static RateView Rates(IReadOnlyList<BookRow> rows)
    {
        var (lastTen, firstTen, _) = FirstAgainstLast(rows, r => r.Rate, Median, ["landing.rate"]);
        if (firstTen is null) return new(lastTen, null, null, null);
        // The middle half of the last 20.
        var recent = rows.Select(r => r.Rate).OfType<double>().TakeLast(InsightsRules.Last).Order().ToList();
        return new(lastTen, firstTen, Median(recent.Take(recent.Count / 2)), Median(recent.TakeLast(recent.Count / 2)));
    }

    public static FormView Form(IReadOnlyList<BookRow> rows)
    {
        return new(
            Approaches(rows),
            Descents(rows),
            FirstAgainstLast(rows, r => OffPlan(r, "flight.airTime"), Median, ["flight.airTime", "flight.airTimePlan"]),
            FirstAgainstLast(rows, r => Evenings.Minutes(r.Flight), Median, []))
        { Touchdown = Touchdowns(rows) };
    }

    private static double? OffPlan(BookRow r, string key) =>
        r.Flight.Metric(key) is { } flown && r.Flight.Metric(key + "Plan") is { } plan ? Math.Abs(flown - plan) : null;

    /// <summary>How many of the first ten approaches and of the last ten were stable at 1,000 ft.</summary>
    internal static FormRow Approaches(IReadOnlyList<BookRow> rows) =>
        FirstAgainstLast(rows, r => r.Stable1000 is { } stable ? stable ? 1 : 0 : null, told => told.Any() ? told.Sum() : null, MetricKeys.Stable);

    /// <summary>The middle of how far off the plan the first ten starts of the descent were, and the last ten.</summary>
    internal static FormRow Descents(IReadOnlyList<BookRow> rows) => FirstAgainstLast(rows, r => OffPlan(r, "flight.topOfDescent"), Median, MetricKeys.Descent);

    /// <summary>The middle G of the first ten landings and of the last ten.</summary>
    internal static FormRow Touchdowns(IReadOnlyList<BookRow> rows) => FirstAgainstLast(rows, r => r.Touchdown.G, Median, ["landing.g"]);

    /// <summary>The middle of how far the air time was off the plan, first ten against last ten. The first ten only from as many flights as a change needs.</summary>
    internal static FormRow AirTimes(IReadOnlyList<BookRow> rows)
    {
        var form = FirstAgainstLast(rows, r => Answers.OffPlan(r) is { } off ? Math.Abs(off) : null, told => Median(told) is { } m ? Answers.Whole(m) : null, Answers.AirTimeKeys);
        return form.Told < InsightsRules.ChangedFrom ? form with { First10 = null } : form;
    }

    /// <summary>The first ten told values against the last ten; no first before there are 20, and none while a flight waits.</summary>
    /// <param name="keys">What the value is made of. None: it is there as soon as the flight is read.</param>
    private static FormRow FirstAgainstLast(IReadOnlyList<BookRow> rows, Func<BookRow, double?> of, Func<IEnumerable<double>, double?> figure, string[] keys)
    {
        var told = rows.Select(of).OfType<double>().ToList();
        var whole = BookRow.Whole(rows, keys);
        // The last ten are whole once the newest flights are: the ones after the last that waits.
        var since = whole ? told : rows.Reverse().TakeWhile(r => !r.Flight.WaitsFor(keys)).Reverse().Select(of).OfType<double>().ToList();
        var last = whole || since.Count >= InsightsRules.Window ? since.TakeLast(InsightsRules.Window).ToList() : [];
        return new(new(figure(last), last.Count, Math.Min(rows.Count, InsightsRules.Window)),
            !whole || told.Count < InsightsRules.RangeValues ? null : figure(told.Take(InsightsRules.Window)), told.Count);
    }

    /// <param name="flown">The flights whose hours count, the stopped ones among them.</param>
    public static YouView You(IReadOnlyList<BookRow> rows, DateOnly today, ScoreDraft draft,
        IReadOnlyList<CountedSession>? counted = null, IReadOnlyList<BookRow>? flown = null)
    {
        flown ??= rows;
        var latelySince = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        var last = rows.TakeLast(InsightsRules.Last).ToList();
        return new(rows.Count == 0 ? null : rows[0].Date,
            rows.Count(r => r.Flight.On.Online),
            rows.Count(r => r.Flight.Scenario is null),
            SumOf(flown.Select(r => r.BlockMinutes).ToList()),
            latelySince,
            flown.Where(r => r.Date >= latelySince).Sum(r => r.BlockMinutes ?? 0),
            Rates(rows),
            Stable(last),
            Codes(rows).Union(counted?.SelectMany(c => c.Codes) ?? []).Count(),
            Trend(rows, draft),
            rows.TakeLast(InsightsRules.Last).Select(r => new Square(r.Date, r.Stable1000, r.Stable500, r == rows[^1])).ToList(),
            Calendar(rows, today, counted),
            Hours(rows, counted),
            Milestones.From(rows),
            Milestones.Next(rows),
            ByAircraft(flown, today))
            { Sets = CountSets.Of([.. Ways(rows).Stable(last, ("last", "20"))]) };
    }

    public static CalendarView Calendar(IReadOnlyList<BookRow> rows, DateOnly today, IReadOnlyList<CountedSession>? counted = null)
    {
        var from = today.AddYears(-1).AddDays(1);
        var ways = Ways(rows);
        var on = rows.ToLookup(r => r.Date);
        return new(from, today, rows.Select(r => (r.Date, Imported: false))
            .Concat((counted ?? []).Select(c => (c.Date, Imported: true)))
            .Where(d => d.Date >= from && d.Date <= today).GroupBy(d => d.Date).OrderBy(g => g.Key)
            .Select(g => new DayCount(g.Key, g.Count(d => !d.Imported), g.Count(d => d.Imported))
                { Sets = CountSets.Of(("flights", ways.To(on[g.Key], ("day", g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))))) }).ToList());
    }

    public static HoursView Hours(IReadOnlyList<BookRow> rows, IReadOnlyList<CountedSession>? counted = null)
    {
        // A flight with a Start has its local time at it; an imported session the time it began.
        var begun = rows.Where(r => r.Began is not null).ToList();
        var starts = begun.Select(r => (r.Began!.Value.Weekday, r.Began.Value.Hour, Imported: false))
            .Concat((counted ?? []).Select(c => (Weekday: ((int)c.Local.DayOfWeek + 6) % 7, c.Local.Hour, Imported: true))).ToList();
        var cells = starts.GroupBy(t => (t.Weekday, Hour: t.Hour / 2 * 2)).OrderBy(g => g.Key)
            .Select(g => new HourCell(g.Key.Weekday, g.Key.Hour, g.Count(t => !t.Imported), g.Count(t => t.Imported))).ToList();
        return new(cells.Select(c => c.Hour).Append(8).Min(), cells.Select(c => c.Hour + 2).Append(22).Max(), cells,
            rows.Count - begun.Count)
        {
            ByHour = Counts(24, "hour", b => b.Hour), ByWeekday = Counts(7, "wd", b => b.Weekday),
        };

        IReadOnlyList<StartCount> Counts(int slots, string key, Func<(int Weekday, int Hour), int> of)
        {
            var ways = Ways(rows);
            return Enumerable.Range(0, slots).Select(at => new StartCount(at, starts.Count(s => !s.Imported && of((s.Weekday, s.Hour)) == at),
                    starts.Count(s => s.Imported && of((s.Weekday, s.Hour)) == at))
                { Sets = CountSets.Of(("flights", ways.To(begun.Where(r => of(r.Began!.Value) == at), (key, at.ToString(CultureInfo.InvariantCulture))))) }).ToList();
        }
    }

    public static AircraftHours ByAircraft(IReadOnlyList<BookRow> rows, DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-11);
        var months = Enumerable.Range(0, 12).Select(i => first.AddMonths(i).ToString("yyyy-MM", CultureInfo.InvariantCulture)).ToList();
        var top = rows.GroupBy(r => r.Aircraft).OrderByDescending(g => g.Count()).Take(3).Select(g => g.Key).ToList();
        IReadOnlyList<double> Minutes(Func<BookRow, bool> of) => months.Select(m => rows
            .Where(r => r.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture) == m && of(r)).Sum(r => r.BlockMinutes ?? 0)).ToList();
        var series = top.Select(name => new MonthSeries(name, false, Minutes(r => r.Aircraft == name))).ToList();
        if (rows.Any(r => !top.Contains(r.Aircraft))) series.Add(new(null, true, Minutes(r => !top.Contains(r.Aircraft))));
        return new(months, series);
    }

    /// <param name="flown">As <see cref="You"/> has it.</param>
    public static IReadOnlyList<TypeCard> Types(IReadOnlyList<BookRow> rows, ScoreDraft draft, IReadOnlyList<BookRow>? flown = null)
    {
        Figure Block(Func<BookRow, bool> on) => SumOf((flown ?? rows).Where(on).Select(r => r.BlockMinutes).ToList());
        var ways = Ways(rows);
        return rows.GroupBy(r => r.Aircraft ?? "").Select(g =>
        {
            var flights = g.ToList();
            var last = flights.TakeLast(InsightsRules.Last).ToList();
            var type = ("type", flights[0].Aircraft);
            var whole = BookRow.Whole(flights, MetricKeys.Touchdown);
            var fuel = flights[^1].Flight.Metrics.FirstOrDefault(m => m.Key == "flight.fuelBurn")?.Reason ?? Reasons.FuelUnproven;
            return new TypeCard(g.Key, g.Key.Length == 0 ? null : g.Key, flights.Count, flights[0].Date, flights[^1].Date,
                Block(r => (r.Aircraft ?? "") == g.Key), Middle(flights, r => r.Rate, "landing.rate"),
                Stable(last), fuel,
                !whole ? [] : flights.Select(r => r.Rate).OfType<double>().Select(r => new RatePoint(r, Milestones.InBand(r, draft))).ToList(),
                flights.GroupBy(r => r.Flight.Registration).Select(a => new Airframe(a.Key, a.Count(),
                        Block(r => (r.Aircraft ?? "") == g.Key && r.Flight.Registration == a.Key), Middle(a.ToList(), r => r.Rate, "landing.rate"), a.Last().Date)
                    { Sets = CountSets.Of(("flights", ways.To(a, type, ("reg", a.Key)))) })
                    .OrderByDescending(a => a.Flights).ThenBy(a => a.Registration, StringComparer.Ordinal).ToList(),
                Trend(flights, draft, InsightsRules.Last))
            {
                G = Middle(flights, r => r.Touchdown.G, "landing.g"),
                Landings = !whole ? [] : flights.Select(r => r.Touchdown).Where(t => t.G is not null).Select(t => new LandingPoint(t.G!.Value, t.Word!)).ToList(),
                Limit = Touchdown.LimitOf(g.Key),
                Sets = CountSets.Of([("flights", ways.To(flights, type)), .. ways.Stable(last, type, ("last", "20"))]),
            };
        })
        .OrderByDescending(t => t.Flights).ThenByDescending(t => t.LastFlown).ToList();
    }

    private static IEnumerable<string> Codes(IReadOnlyList<BookRow> rows) =>
        rows.SelectMany(r => new[] { r.Flight.Departure, r.End }).OfType<string>().Distinct();

    public static AirportsView Airports(IReadOnlyList<BookRow> rows, IReadOnlyList<CountedSession>? counted = null)
    {
        counted ??= [];
        var codes = Codes(rows).ToList();
        var ways = Ways(rows);
        var airports = codes.Union(counted.SelectMany(c => c.Codes)).Select(code =>
        {
            var landings = rows.Where(r => r.End == code).ToList();
            var departures = rows.Where(r => r.Flight.Departure == code).ToList();
            var visits = landings.Select(landing =>
            {
                double? taxiOut = null;
                // The next departure from here, unless another landing here comes first. A flight departs before it lands.
                foreach (var later in rows.SkipWhile(r => r != landing).Skip(1))
                {
                    if (later.Flight.Departure == code) { taxiOut = Minutes(later.Flight.OffBlocks, later.Flight.TakeOff); break; }
                    if (later.End == code) break;
                }
                return new Visit(landing.Date, Minutes(landing.Flight.Landed, landing.Flight.OnBlocks), taxiOut);
            }).ToList();
            return new AirportView(code, landings.Count, rows.Count(r => r.Flight.Departure == code || r.End == code),
                landings.Count == 0 ? null : landings[0].Date, Middle(landings, r => r.Rate, "landing.rate"),
                Stable(landings),
                MedianOf(visits.Select(v => v.In).ToList()),
                MedianOf(departures.Select(r => Minutes(r.Flight.OffBlocks, r.Flight.TakeOff)).ToList()),
                visits, counted.Count(c => c.From == code || c.To == code))
            {
                G = Middle(landings, r => r.Touchdown.G, "landing.g"),
                Runways = landings.Count > 0 && BookRow.Whole(landings, MetricKeys.LandingRunway) ? BeforeYouGo.Counted(landings, ways, code) : null,
                Across = landings.Count > 0 ? Marks.Across(landings) : null,
                Sets = CountSets.Of([("visits", ways.To(landings, ("to", code))),
                    .. !BookRow.Whole(landings, MetricKeys.LandingRunway) ? Array.Empty<(string, string?)>() :
                    [
                        ("runways.counted", ways.To(landings.Where(r => BeforeYouGo.RunwayOf(r) is not null), ("to", code))), ("runways.of", ways.To(landings, ("to", code))),
                    ],
                    ("taxiOut.of", ways.To(departures, ("from", code))), .. ways.Stable(landings, ("to", code))]),
            };
        }).OrderByDescending(a => a.Flights).ThenBy(a => a.Code, StringComparer.Ordinal).ToList();

        // A plan for another airport is no plan for this route.
        var routes = rows.Where(r => r.Flight.Departure is not null && r.End is not null)
            .GroupBy(r => string.CompareOrdinal(r.Flight.Departure, r.End) <= 0 ? (A: r.Flight.Departure!, B: r.End!) : (A: r.End!, B: r.Flight.Departure!))
            .Select(g => new RouteView(g.Key.A, g.Key.B, g.Count(), MedianOf(g.Select(r => r.BlockMinutes).ToList()),
                MedianOf(g.Select(r => r.To is null ? null : r.BlockMinutes - r.Flight.PlannedBlockMinutes).ToList()), Weight(g.Count()), g.Key.A == g.Key.B)
                { Sets = CountSets.Of(("flights", ways.To(g, SetWays.Route(g.Key.A, g.Key.B)))) })
            .OrderByDescending(r => r.Flights).ThenBy(r => r.A, StringComparer.Ordinal).ThenBy(r => r.B, StringComparer.Ordinal).ToList();

        var places = codes.Select(code =>
        {
            // The newest recorded position there.
            var newest = rows.Reverse().Select(r => r.End == code && r.Flight.LastPlace is { } end ? end
                : r.Flight.Departure == code ? r.Flight.FromPlace : null).FirstOrDefault(p => p is not null);
            return newest is null ? null : new MapPlace(code, Math.Round(newest.Lat, 2), Math.Round(newest.Lon, 2), airports.Single(a => a.Code == code).Flights);
        }).OfType<MapPlace>().ToList();

        var home = rows.Select(r => r.Flight.Departure).OfType<string>().GroupBy(c => c).OrderByDescending(g => g.Count())
            .Select(g => g.Key).FirstOrDefault();
        return new(airports, routes, places, home);
    }

    private static int Weight(int flights) => flights >= 8 ? 4 : flights >= 5 ? 3 : flights >= 3 ? 2 : 1;

    public static EveningsView EveningsOf(IReadOnlyList<BookRow> rows, DateOnly today, TimeZoneInfo zone)
    {
        var told = rows.Where(r => Evenings.Minutes(r.Flight) is not null).ToList();
        var minutes = told.Select(r => Evenings.Minutes(r.Flight)!.Value).ToList();
        var medians = Rolling(minutes, InsightsRules.ShortWindow);
        var bars = told.Select((r, i) => new EveningBar(r.Flight.Id, r.Date, minutes[i], medians[i], i == told.Count - 1))
            .TakeLast(InsightsRules.Last).ToList();
        return new(Answers.StepsOf(rows) is not ({ } last, { } account, { } middles) ? null : new(last.Flight.Id, last.Date, last.Flight.StartAt!.Value, last.Flight.OffBlocks!.Value,
                minutes[^1], EveningAccount.Split(last.Flight), Evenings.NewPlans(last.Flight), Account(account), middles),
            bars, new(Median(minutes.TakeLast(InsightsRules.Last)), told.Count, rows.Count), Evenings.Caught(rows, today, zone));
    }
}
