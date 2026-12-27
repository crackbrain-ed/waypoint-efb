namespace WayPoint.Core.Insights;

/// <summary>What is usual, as it is said: <paramref name="Inside"/> of the last <paramref name="All"/> were from <paramref name="From"/> to <paramref name="To"/>.</summary>
public sealed record UsualRange(double From, double To, int Inside, int All);

/// <summary>One measure of a flight beside the same measure of the flights before it.</summary>
/// <param name="Value">As it is shown. Null: can't tell.</param>
/// <param name="Before">The values before it that count, oldest first, 20 at most.</param>
/// <param name="Usual">Null while there are too few values before it, and while one that belongs among them is still to come.</param>
/// <param name="Outside">Null without a value or without a usual.</param>
public sealed record MeasureView(string Id, double? Value, IReadOnlyList<double> Before, UsualRange? Usual, bool? Outside)
{
    /// <summary>Why it can't be told. Null with a value, and while it is still to come.</summary>
    public string? Reason { get; init; }
}

/// <summary>A flight's measures, in their fixed order, and the one that stood out.</summary>
/// <param name="OnType">Flights on its type before it.</param>
/// <param name="Ready">There are enough of them to say what stood out. Until then nothing did.</param>
/// <param name="Counted">The measures that have a value and a usual: the N of "All N values inside your usual."</param>
/// <param name="StoodOut">The measure's id. Null: nothing was outside, or it can't be said yet.</param>
public sealed record UsualView(int OnType, bool Ready, int Counted, string? StoodOut, IReadOnlyList<MeasureView> Measures)
{
    /// <summary>A value of the flight, or one that belongs to what is usual for it, is still to come. The other measures are told, and not yet which one stood out.</summary>
    public bool Waits { get; init; }
}

/// <summary>The one place that says what is usual for this pilot, and which value of a flight is outside it.</summary>
public static class Usual
{
    public const string Descent = "descent", Speed = "speed", Touchdown = "touchdown", Point = "point",
        Centreline = "centreline", AirTime = "airTime", Pushback = "pushback";

    /// <param name="Step">The finest it is told in. Values are compared as they are shown, so the counts agree with the sentence.</param>
    /// <param name="OneType">Compared inside one type only.</param>
    /// <param name="Ground">Leads only when no value of the flying is outside.</param>
    /// <param name="OnlyMore">Outside only above the usual, never below it.</param>
    /// <param name="Keys">What it is made of. None: it is there as soon as the flight is read.</param>
    private sealed record Measure(string Id, double Step, bool OneType, string[] Keys, Func<BookRow, double?> Of, bool Ground = false, bool OnlyMore = false);

    private static readonly Measure[] Measures =
    [
        // Plus is late.
        new(Descent, 1, true, MetricKeys.Descent, r => r.Flight.Metric("flight.topOfDescent") - r.Flight.Metric("flight.topOfDescentPlan")),
        new(Speed, 1, true, ["gate1000.speed", MetricKeys.LandingSpeed], r => r.Flight.Metric("gate1000.speed") - r.Flight.Metric(MetricKeys.LandingSpeed)),
        new(Touchdown, 0.01, true, ["landing.g"], r => r.Touchdown.G),
        // A place that is worked out is good to about 100 ft, and is compared as that also where the sim gave it.
        new(Point, 100, true, [MetricKeys.LandingPoint], r => r.Flight.Metric(MetricKeys.LandingPoint)),
        new(Centreline, 10, true, [MetricKeys.LandingCentreline], r => r.Flight.Metric(MetricKeys.LandingCentreline) is { } off ? Math.Abs(off) : null, OnlyMore: true),
        new(AirTime, 1, false, ["flight.airTime", "flight.airTimeExpected"], r => r.Flight.Metric("flight.airTime") - r.Flight.Metric("flight.airTimeExpected")),
        new(Pushback, 1, false, [], r => Evenings.Minutes(r.Flight), Ground: true),
    ];

    /// <summary>The measures' ids, in the order each flight has them.</summary>
    public static IReadOnlyList<string> Order { get; } = Measures.Select(m => m.Id).ToList();

    /// <summary>One view for each row, in their order. Each flight is judged by the ones before it alone.</summary>
    /// <param name="rows">Oldest first.</param>
    /// <param name="centrelineTold">False for a landing on a runway whose scenery does not fit the list: its centreline can't be told.</param>
    public static IReadOnlyList<UsualView> Of(IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold)
    {
        Dictionary<string, int> flights = [];
        // By measure, and by type where it is compared inside one: the newest values so far. Null: one that is still to come.
        Dictionary<(string Id, string? Type), List<double?>> values = [];
        // Flights still to be read lie before the others: every list begins with them.
        List<double?> Begun() => rows[0].Unread > 0 ? [null] : [];
        List<UsualView> views = [];
        foreach (var row in rows)
        {
            // Two flights whose type is not known may be of two types: they are compared with none.
            var type = row.Aircraft;
            var onType = type is null ? 0 : flights.GetValueOrDefault(type);
            var measures = Measures.Select(m =>
            {
                var value = ValueOf(m, row, centrelineTold);
                var held = m.OneType && type is null ? [] : values.GetValueOrDefault(Key(m, type)) ?? Begun();
                var before = held.OfType<double>().ToList();
                var usual = held.Contains(null) ? null : RangeOf(before);
                return new MeasureView(m.Id, value, before, usual,
                    value is { } v && usual is not null ? StepsOutside(m, v, usual) > 0 : null) { Reason = value is null && !row.Flight.WaitsFor(m.Keys) ? Why(m, row) : null };
            }).ToList();
            var waits = Measures.Any(m => row.Flight.WaitsFor(m.Keys)) || Measures.Any(m => !(m.OneType && type is null) && (values.GetValueOrDefault(Key(m, type)) ?? Begun()).Contains(null));
            var ready = onType >= InsightsRules.UsualFrom && row.Unread == 0;
            views.Add(new(onType, ready, measures.Count(m => m.Outside is not null),
                ready && !waits ? Farthest(measures, ground: false) ?? Farthest(measures, ground: true) : null, measures) { Waits = waits });

            if (type is not null) flights[type] = onType + 1;
            foreach (var (m, view) in Measures.Zip(measures))
            {
                if ((view.Value is null && !row.Flight.WaitsFor(m.Keys)) || (m.OneType && type is null)) continue;
                if (!values.TryGetValue(Key(m, type), out var list)) values[Key(m, type)] = list = Begun();
                list.Add(view.Value);
                // With the window full of values, what lies before them has no part in it any more.
                while (list.Count > InsightsRules.UsualWindow && list.Skip(1).Count(v => v is not null) >= InsightsRules.UsualWindow) list.RemoveAt(0);
            }
        }
        return views;
    }

    /// <summary>One measure of each flight it is compared over, in their order, as it is shown. Null: can't tell.</summary>
    /// <param name="type">The flights of this type alone, for a measure that is compared inside one.</param>
    internal static IReadOnlyList<(BookRow Row, double? Value)> Values(IReadOnlyList<BookRow> rows, string measure, string? type, Func<BookRow, bool> centrelineTold)
    {
        var m = Measures.Single(x => x.Id == measure);
        return rows.Where(r => !m.OneType || (type is not null && r.Aircraft == type)).Select(r => (r, ValueOf(m, r, centrelineTold))).ToList();
    }

    /// <summary>None of the flights a measure is compared over is still to come for it, nor for the other keys.</summary>
    internal static bool Whole(IReadOnlyList<BookRow> rows, string measure, string? type, params string[] others)
    {
        var m = Measures.Single(x => x.Id == measure);
        return BookRow.Whole(rows.Where(r => !m.OneType || r.Aircraft == type), [.. m.Keys, .. others]);
    }

    /// <summary>One measure of one flight, as it is shown. Null: can't tell.</summary>
    internal static double? Value(BookRow row, string measure, Func<BookRow, bool> centrelineTold) =>
        ValueOf(Measures.Single(m => m.Id == measure), row, centrelineTold);

    /// <summary>The middle of a measure's values, as it is shown. Null for none.</summary>
    internal static double? Middle(IEnumerable<double> values, string measure) =>
        Shown(LogbookQueries.Median(values), Measures.Single(m => m.Id == measure).Step);

    private static double? ValueOf(Measure measure, BookRow row, Func<BookRow, bool> centrelineTold) =>
        row.Flight.WaitsFor(measure.Keys) || (measure.Id == Centreline && !centrelineTold(row)) ? null : Shown(measure.Of(row), measure.Step);

    private static string Why(Measure measure, BookRow row) => measure.Id switch
    {
        Pushback => row.Flight.StartAt is null ? Reasons.NotRecorded : Reasons.NoTimes,
        Touchdown => row.Touchdown.Reason ?? Answers.Why(row, measure.Keys),
        // There is one, and the scenery does not fit the list.
        Centreline when measure.Of(row) is not null => Reasons.SceneryBeside,
        _ => Answers.Why(row, measure.Keys),
    };

    /// <summary>The values without the lowest and the highest, two of each once the window is full. Null under 10.</summary>
    private static UsualRange? RangeOf(IReadOnlyList<double> values)
    {
        if (values.Count < InsightsRules.UsualFrom) return null;
        var drop = values.Count < InsightsRules.UsualWindow ? InsightsRules.UsualDrop : InsightsRules.UsualDropFull;
        var sorted = values.Order().ToList();
        var (from, to) = (sorted[drop], sorted[^(drop + 1)]);
        return new(from, to, values.Count(v => v >= from && v <= to), values.Count);
    }

    private static (string Id, string? Type) Key(Measure measure, string? type) => (measure.Id, measure.OneType ? type : null);

    // Adding zero turns a minus zero into zero.
    private static double? Shown(double? value, double step) =>
        value is { } v ? Math.Round(Math.Round(v / step, MidpointRounding.AwayFromZero) * step, 2) + 0.0 : null;

    /// <summary>In whole steps, so that two equally far are equal.</summary>
    private static long Steps(double distance, Measure measure) => (long)Math.Round(distance / measure.Step);

    private static long StepsOutside(Measure measure, double value, UsualRange usual) =>
        value > usual.To ? Steps(value - usual.To, measure)
        : value < usual.From && !measure.OnlyMore ? Steps(usual.From - value, measure) : 0;

    /// <summary>The one farthest outside, in widths of its usual; the first of two equally far.</summary>
    private static string? Farthest(IReadOnlyList<MeasureView> views, bool ground)
    {
        (string Id, long Out, long Width)? far = null;
        foreach (var (m, view) in Measures.Zip(views))
        {
            if (m.Ground != ground || view is not { Outside: true, Value: { } value, Usual: { } usual }) continue;
            var (outside, width) = (StepsOutside(m, value, usual), Math.Max(1, Steps(usual.To - usual.From, m)));
            // Whole numbers: outside / width against far.Out / far.Width.
            if (far is not { } f || outside * f.Width > f.Out * width) far = (m.Id, outside, width);
        }
        return far?.Id;
    }
}
