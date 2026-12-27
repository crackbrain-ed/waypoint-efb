using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.Core.Aircraft;

namespace WayPoint.Core.Insights;

/// <summary>What a set asks beside the flights themselves.</summary>
/// <param name="CentrelineTold">As <see cref="Usual.Of"/> asks it.</param>
/// <param name="Rate">The goal of the landing rate with its band: the pilot's own, or the one it is judged by without one.</param>
public sealed record SetRules(Func<BookRow, bool> CentrelineTold, GoalChoice Rate)
{
    public SetRules(Func<BookRow, bool> centrelineTold) : this(centrelineTold, FocusGoals.RateOf([], ScoreDraft.Current)) { }
}

/// <summary>The flights of a book as a set parts them, each list oldest first. A flight is in one of the four or was not looked at.</summary>
/// <param name="Met">They meet every condition.</param>
/// <param name="Others">Of the same type, the same time and the same last ones: they are known not to meet one. For a set of these alone the older ones.</param>
/// <param name="CantTell">One of the values it asks for can't be told, and none of the others rules the flight out.</param>
/// <param name="ToCome">The same, but the value is still being worked out.</param>
public sealed record SetParts(IReadOnlyList<BookRow> Met, IReadOnlyList<BookRow> Others, IReadOnlyList<BookRow> CantTell, IReadOnlyList<BookRow> ToCome);

/// <summary>
/// Which flights are behind a number: a list of conditions, each at most once. A flight whose value is not known meets neither a
/// condition nor its opposite. What a condition says is asked of the same place the numbers go by, and never worked out here.
/// </summary>
public sealed partial class FlightSet
{
    /// <summary>In the order they are written. Those of <see cref="Window"/> are taken first, and the last ones from what these leave.</summary>
    private static readonly string[] Order = ["type", "since", "before", "last", "reg", "from", "to", "route", "rwy", "year", "month", "day", "wd", "hour", "eve", "len", "wind", "down", "app", "word", "missed"];

    private static readonly string[] Window = ["type", "since", "before"];

    /// <param name="Keys">The values of a flight it rests on. None: it is known as soon as the flight is read.</param>
    private sealed record Condition(string Key, string Value, Func<BookRow, SetRules, bool?> Of, IReadOnlyList<string> Keys)
    {
        public bool? Meets(BookRow row, SetRules rules) => row.Flight.WaitsFor(Keys) ? null : Of(row, rules);
    }

    private readonly Condition? _type;
    /// <summary>The time a set looks at: from one moment on, or before it.</summary>
    private readonly IReadOnlyList<Condition> _time;
    private readonly int? _last;
    private readonly IReadOnlyList<Condition> _rest;

    /// <summary>As it is written in an address, each value percent-encoded.</summary>
    public string Text { get; }

    private FlightSet(IReadOnlyList<Condition> conditions)
    {
        var sorted = conditions.OrderBy(c => Array.IndexOf(Order, c.Key)).ToList();
        _type = sorted.Find(c => c.Key == "type");
        _last = sorted.Find(c => c.Key == "last") is { } last ? int.Parse(last.Value, CultureInfo.InvariantCulture) : null;
        _time = sorted.Where(c => c.Key != "type" && Window.Contains(c.Key)).ToList();
        _rest = sorted.Where(c => c.Key != "last" && !Window.Contains(c.Key)).ToList();
        Text = string.Join(";", sorted.Select(c => $"{c.Key}={Uri.EscapeDataString(c.Value)}"));
    }

    // What no page writes unencoded is refused, so nothing is left to be guessed.
    [GeneratedRegex(@"\A([a-z]+)=((?:[A-Za-z0-9_.~!'()*-]|%[0-9A-Fa-f]{2})+)\z")]
    private static partial Regex Written();

    /// <summary>A set from outside. Null as soon as one part of it is not known: a condition left out would show more flights than were asked for.</summary>
    public static FlightSet? Read(string? text)
    {
        if (text is not { Length: > 0 and <= InsightsRules.SetLength }) return null;
        List<Condition> conditions = [];
        foreach (var part in text.Split(';'))
        {
            if (Written().Match(part) is not { Success: true } said || conditions.Any(c => c.Key == said.Groups[1].Value)
                || Known(said.Groups[1].Value, Uri.UnescapeDataString(said.Groups[2].Value)) is not { } condition) return null;
            conditions.Add(condition);
        }
        return Fits(conditions) ? new(conditions) : null;
    }

    /// <summary>A runway is one of an airport: without it the name says nothing.</summary>
    private static bool Fits(IReadOnlyList<Condition> conditions) => conditions.All(c => c.Key != "rwy") || conditions.Any(c => c.Key == "to");

    /// <summary>The set of these conditions. Null when a value is not known, or it is too long for an address.</summary>
    internal static FlightSet? Of(params IReadOnlyList<(string Key, string? Value)> conditions)
    {
        List<Condition> known = [];
        foreach (var (key, value) in conditions)
        {
            if (value is not { Length: > 0 }) return null;
            if (Known(key, value) is not { } condition) return null;
            known.Add(condition);
        }
        return known.Count > 0 && Fits(known) && new FlightSet(known) is { Text.Length: <= InsightsRules.SetLength } set ? set : null;
    }

    /// <summary>The conditions that ask a flight for one text.</summary>
    private static readonly Dictionary<string, Func<BookRow, string?>> Texts =
        new() { ["type"] = r => r.Aircraft, ["reg"] = r => r.Flight.Registration, ["from"] = r => r.Flight.Departure, ["to"] = r => r.End };

    private static Condition? Known(string key, string value)
    {
        Condition When(Func<BookRow, bool?> of, params string[] keys) => new(key, value, (r, _) => of(r), keys);
        Condition Same() => When(r => Texts[key](r) is { } has ? has == value : null);
        int? Number(int below) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n < below && n.ToString(CultureInfo.InvariantCulture) == value ? n : null;
        DateOnly? Date(string text) => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on) ? on : null;
        switch (key)
        {
            case "type": return Same();
            case "reg": return Same();
            case "last": return InsightsRules.SetLasts.Any(n => n.ToString(CultureInfo.InvariantCulture) == value) ? When(_ => true) : null;
            case "from": return KnownAirports.IsCode(value) ? Same() : null;
            case "to": return KnownAirports.IsCode(value) ? Same() : null;
            // Both directions. From an airport back to it is one, and is said with from and to.
            case "route":
                return value.Split('-') is [var a, var b] && KnownAirports.IsCode(a) && KnownAirports.IsCode(b) && string.CompareOrdinal(a, b) < 0
                    ? When(r => Either(r.Flight.Departure, r.End, a, b)) : null;
            case "rwy": return RunwayEnd().IsMatch(value) ? When(r => BeforeYouGo.RunwayOf(r) is { } on ? on == value : null, MetricKeys.LandingRunway) : null;
            case "since": return Moment(value) is { } since ? When(r => r.Flight.At >= since) : null;
            case "before": return Moment(value) is { } before ? When(r => r.Flight.At < before) : null;
            case "year": return value.Length == 4 && Date(value + "-01-01") is { } year ? When(r => r.Date.Year == year.Year) : null;
            case "month": return Date(value + "-01") is { } month ? When(r => (r.Date.Year, r.Date.Month) == (month.Year, month.Month)) : null;
            case "day": return Date(value) is { } day ? When(r => r.Date == day) : null;
            case "wd": return Number(7) is { } weekday ? When(r => r.Began?.Weekday is { } on ? on == weekday : null) : null;
            case "hour": return Number(24) is { } hour ? When(r => r.Began?.Hour is { } at ? at == hour : null) : null;
            case "eve": return Number(2) is { } eve ? When(r => r.Began?.Hour is { } at ? at >= InsightsRules.EveningHour == (eve == 1) : null) : null;
            case "len": return Number(2) is { } len ? When(r => r.Flight.Metric("flight.airTime") is { } air ? Answers.Whole(air) >= InsightsRules.LongAirMinutes == (len == 1) : null, "flight.airTime") : null;
            case "wind":
                return Number(3) is { } wind ? When(r => Together.WindAcross(r) is { } across
                    ? (across >= InsightsRules.CrosswindFrom ? 2 : across >= InsightsRules.CrosswindUnder ? 1 : 0) == wind : null, MetricKeys.LandingCrosswind) : null;
            case "down":
                Func<BookRow, bool?>? down = value switch
                {
                    "on" => r => !Together.IsLate(r) & !Together.IsEarly(r),
                    "late" => Together.IsLate,
                    "early" => Together.IsEarly,
                    "off" => r => Together.IsLate(r) | Together.IsEarly(r),
                    "notlate" => r => !Together.IsLate(r),
                    _ => null,
                };
                return down is null ? null : When(down, MetricKeys.Descent);
            case "app":
                return value switch
                {
                    "stable" => When(r => r.Stable1000, MetricKeys.Stable),
                    "un" => When(r => !r.Stable1000, MetricKeys.Stable),
                    "un5" => When(r => !r.Stable500, MetricKeys.Stable500),
                    "ga" => When(Answers.GoneAround, FlightMetrics.GoArounds),
                    _ => null,
                };
            case "word":
                return value is Touchdown.Soft or Touchdown.Good or Touchdown.Firm or Touchdown.Hard
                    ? When(r => r.Touchdown.Word is { } word ? word == value : null, "landing.g") : null;
            case "missed":
                return FocusGoals.Choices.Contains(value)
                    ? new(key, value, (r, rules) => !FocusGoals.Judge(value == FocusGoals.Rate ? rules.Rate : new(value), r, rules.CentrelineTold), FocusGoals.KeysOf(value)) : null;
            default: return null;
        }
    }

    [GeneratedRegex(@"\A(0[1-9]|[12][0-9]|3[0-6])[LCR]?\z")]
    private static partial Regex RunwayEnd();

    /// <summary>A flight between the two, whichever way. One airport that is neither of them rules it out, also when the other is not known.</summary>
    private static bool? Either(string? from, string? to, string a, string b)
    {
        if ((from is not null && from != a && from != b) || (to is not null && to != a && to != b)) return false;
        return from is null || to is null ? null : from != to;
    }

    /// <summary>A moment as a set has it: the milliseconds since 1970, as the flight file keeps it.</summary>
    public static string Moment(DateTimeOffset at) => at.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

    private static DateTimeOffset? Moment(string value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var ms)
        && ms is > 0 and <= 253_402_300_799_999 && ms.ToString(CultureInfo.InvariantCulture) == value ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;

    /// <summary>A type or a registration it names is in none of these flights.</summary>
    public bool NamesAnUnknown(IReadOnlyList<BookRow> book) =>
        new[] { _type }.Concat(_rest).OfType<Condition>().Any(c => c.Key is "type" or "reg" && !book.Any(r => c.Of(r, null!) == true));

    private bool InTime(BookRow row) => _time.All(c => c.Of(row, null!) == true);

    /// <summary>The flights the type, the time and the last ones leave, of which the rest is asked.</summary>
    private IEnumerable<BookRow> Looked(IReadOnlyList<BookRow> book)
    {
        var on = _type is null && _time.Count == 0 ? book : book.Where(r => (_type is null || _type.Of(r, null!) == true) && InTime(r));
        return _last is { } last ? on.TakeLast(last) : on;
    }

    /// <param name="book">Oldest first.</param>
    public IEnumerable<BookRow> In(IReadOnlyList<BookRow> book, SetRules rules) => Looked(book).Where(r => _rest.All(c => c.Meets(r, rules) == true));

    /// <summary>
    /// These flights by the values of one condition, each looked at once: a flight is in the first group whose condition it meets, as a
    /// set of that condition has it.
    /// </summary>
    /// <param name="values">Null, only of a condition that asks for a text: every one the flights have.</param>
    internal static (IReadOnlyList<(string Value, IReadOnlyList<BookRow> Rows)> Groups, int CantTell, int ToCome) Group(IReadOnlyList<BookRow> rows, SetRules rules, string key, IReadOnlyList<string>? values)
    {
        var conditions = values?.Select(v => Known(key, v)!).ToList();
        OrderedDictionary<string, List<BookRow>> groups = [];
        foreach (var value in values ?? []) groups[value] = [];
        var (cantTell, toCome) = (0, 0);
        foreach (var row in rows)
        {
            if ((conditions is null ? Texts[key](row) : conditions.Find(c => c.Meets(row, rules) == true)?.Value) is { } value)
            {
                if (!groups.TryGetValue(value, out var group)) groups[value] = group = [];
                group.Add(row);
            }
            else if (IsToCome(row, conditions?[0].Keys ?? [])) toCome++;
            else cantTell++;
        }
        return (groups.Select(g => (g.Key, (IReadOnlyList<BookRow>)g.Value)).ToList(), cantTell, toCome);
    }

    /// <summary>Where it began and what it was flown with may stand in a plan that is still being read.</summary>
    private static bool IsToCome(BookRow row, params IEnumerable<IReadOnlyList<string>> unknown) => row.Flight is { PlanUnread: true, PlanGivenUp: false } || unknown.Any(k => row.Flight.WaitsFor(k));

    /// <param name="book">Oldest first.</param>
    public SetParts Part(IReadOnlyList<BookRow> book, SetRules rules)
    {
        var looked = Looked(book).ToList();
        List<BookRow> met = [], others = [], cantTell = [], toCome = [];
        foreach (var row in looked)
        {
            var said = _rest.Select(c => (c.Keys, Meets: c.Meets(row, rules))).ToList();
            if (said.Any(s => s.Meets == false)) others.Add(row);
            else if (said.All(s => s.Meets == true)) met.Add(row);
            else if (IsToCome(row, said.Where(s => s.Meets is null).Select(s => s.Keys))) toCome.Add(row);
            else cantTell.Add(row);
        }
        // One whose type is not known may be of the type that is asked for: of the last ones only when it is as new as they are.
        if (_type is not null)
            foreach (var row in (looked.Count == _last ? book.SkipWhile(r => !ReferenceEquals(r, looked[0])) : book).Where(r => r.Aircraft is null && InTime(r) && !_rest.Any(c => c.Meets(r, rules) == false)))
                (row.Flight is { PlanUnread: true, PlanGivenUp: false } ? toCome : cantTell).Add(row);
        var types = met.Select(r => r.Aircraft).Distinct().ToList();
        // Types are never mixed: beside the flights of one stand those of the same alone.
        return new(met, types is [{ } one] ? (_rest.Count > 0 ? others : book.TakeWhile(r => !ReferenceEquals(r, looked[0]))).Where(r => r.Aircraft == one).ToList() : [], cantTell, toCome);
    }
}

/// <summary>
/// The way from a number to its flights. It is there only where the conditions say exactly the flights that were counted, one by one: a
/// number whose flights no set can name, and one of a book that is not read to its end, has none.
/// </summary>
/// <param name="book">All flights, oldest first.</param>
public sealed class SetWays(IReadOnlyList<BookRow> book, SetRules rules)
{
    private readonly bool _whole = book.All(r => r.Unread == 0);

    /// <param name="counted">The flights the number counts, oldest first.</param>
    /// <returns>The set as it is written in an address.</returns>
    public string? To(IEnumerable<BookRow> counted, params IReadOnlyList<(string Key, string? Value)> conditions)
    {
        if (!_whole || counted.ToList() is not { Count: > 0 } flights || FlightSet.Of(conditions) is not { } set) return null;
        return set.In(book, rules).Select(r => r.Flight.Id).SequenceEqual(flights.Select(r => r.Flight.Id)) ? set.Text : null;
    }

    /// <summary>The conditions of a route, both directions together. From an airport back to it is one direction.</summary>
    internal static (string Key, string? Value)[] Route(string a, string b) => a == b ? [("from", a), ("to", b)] : [("route", a + "-" + b)];

    /// <summary>The two counts of a <see cref="StableShare"/> named "stable" over these flights. It has none while one of them waits.</summary>
    internal IEnumerable<(string Count, string? Set)> Stable(IReadOnlyList<BookRow> flights, params (string Key, string? Value)[] conditions) =>
        !BookRow.Whole(flights, MetricKeys.Stable) ? [] :
        [
            ("stable.stable", To(flights.Where(r => r.Stable1000 == true), [.. conditions, ("app", "stable")])),
            ("stable.judged", To(flights.Where(r => r.Stable1000 is not null), conditions)),
        ];
}

/// <summary>The sets of the counts that stand beside it, by their names there: "stable.judged" is the judged of its stable. A count without a way is not in it.</summary>
public sealed class CountSets : Dictionary<string, string>
{
    /// <returns>Null when no count has a way.</returns>
    public static CountSets? Of(params IEnumerable<(string Count, string? Set)> counts)
    {
        CountSets sets = [];
        foreach (var (count, set) in counts)
            if (set is not null) sets.Add(count, set);
        return sets.Count > 0 ? sets : null;
    }
}

/// <summary>What stands beside each other of two groups of flights of one type.</summary>
/// <param name="G">The middle of each value over the flights that have it. Null under 8 of them, and while one is still to come.</param>
/// <param name="Stable">How many were stable at 1,000 ft, by the same rule.</param>
/// <param name="Descent">Minutes against the plan: plus is late.</param>
public sealed record SetSide(int Count, AnswerFigure G, AnswerFigure Stable, AnswerFigure Descent)
{
    internal static SetSide Of(IReadOnlyList<BookRow> flights, SetRules rules)
    {
        return new(flights.Count, Middle(flights, Usual.Touchdown, rules, "landing.g").Figure, Stables(flights).Figure, Middle(flights, Usual.Descent, rules, MetricKeys.Descent).Figure);
    }

    /// <summary>The middle of a measure over the flights that have it, and what it rests on.</summary>
    internal static (AnswerFigure Figure, IReadOnlyList<double> Told) Middle(IReadOnlyList<BookRow> flights, string measure, SetRules rules, params string[] keys) =>
        FigureOf(flights, r => Usual.Value(r, measure, rules.CentrelineTold), v => Usual.Middle(v, measure)!.Value, keys);

    /// <summary>How many were stable at 1,000 ft, and each: 1 for stable.</summary>
    internal static (AnswerFigure Figure, IReadOnlyList<double> Told) Stables(IReadOnlyList<BookRow> flights) =>
        FigureOf(flights, r => r.Stable1000 is { } stable ? stable ? 1 : 0 : null, v => v.Sum(), MetricKeys.Stable);

    private static (AnswerFigure, IReadOnlyList<double>) FigureOf(IReadOnlyList<BookRow> flights, Func<BookRow, double?> of, Func<List<double>, double> figure, string[] keys)
    {
        var toGo = Answers.ToGo(flights, keys);
        var told = flights.Where(r => !r.Flight.WaitsFor(keys)).Select(of).OfType<double>().ToList();
        return (new(toGo > 0 || told.Count < InsightsRules.GroupFlights ? null : figure(told), told.Count, flights.Count, toGo), told);
    }
}

/// <summary>The flights behind a number.</summary>
/// <param name="Set">As it is written in an address.</param>
/// <param name="Count">How many meet it. Null while flights of the book are still to be read.</param>
/// <param name="Ids">These flights, the newest first.</param>
/// <param name="CantTell">Flights that are in neither, for a value it asks for can't be told.</param>
/// <param name="ToCome">Flights of which it is not known yet: they are still being worked out. The newest first.</param>
/// <param name="Type">The one type they are all on. Null: several, none, or one that is not known. Then nothing stands beside them.</param>
/// <param name="Others">Of the same type, the same time and the same last ones those that do not meet the rest; for a set of these alone the older ones.</param>
/// <param name="Unread">Flights of the book that are still to be read.</param>
public sealed record FlightSetView(string Set, int? Count, IReadOnlyList<string> Ids, int CantTell, IReadOnlyList<string> ToCome, string? Type, SetSide? These, SetSide? Others, int Unread)
{
    /// <param name="book">Oldest first.</param>
    public static FlightSetView Of(FlightSet set, IReadOnlyList<BookRow> book, SetRules rules, int unread)
    {
        // Half a book is no book: the last 20 may be others.
        if (unread > 0) return new(set.Text, null, [], 0, [], null, null, null, unread);
        var (met, others, cantTell, toCome) = set.Part(book, rules);
        var type = met.Select(r => r.Aircraft).Distinct().ToList() is [{ } one] ? one : null;
        static List<string> Newest(IEnumerable<BookRow> rows) => rows.OrderByDescending(r => r.Flight.At).Select(r => r.Flight.Id).ToList();
        return new(set.Text, met.Count, Newest(met), cantTell.Count, Newest(toCome), type,
            type is null ? null : SetSide.Of(met, rules), type is null ? null : SetSide.Of(others, rules), 0);
    }
}
