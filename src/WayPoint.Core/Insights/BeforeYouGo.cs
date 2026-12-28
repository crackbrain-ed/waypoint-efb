using System.Globalization;
using System.Text.Json.Serialization;

namespace WayPoint.Core.Insights;

/// <summary>The flight that is planned or booked.</summary>
/// <param name="Type">As the pages group it: the code, else the title.</param>
/// <param name="TaxiInPlan">Minutes, from its own plan.</param>
/// <param name="Began">When Start was pressed for it. What began from then on, and a session that was still on then, is this flight and none before it.</param>
public sealed record NextFlight(string? From, string To, string? Type, double? TaxiInPlan = null, DateTimeOffset? Began = null);

/// <summary>What the pilot's flights know of the airport.</summary>
/// <param name="Flights">All recorded flights that are counted here.</param>
/// <param name="MayHaveBeen">Of those, the ones that can't be told where they began or ended, and it may have been here.</param>
/// <param name="NotRecorded">Flights that are not among them: they can't be read, or were not recorded to their end.</param>
/// <param name="SessionsHere">Sessions brought in that name it.</param>
/// <param name="SessionsUnknown">Sessions brought in that do not say from where or to where.</param>
public sealed record BeenThere(
    int Landings, int Starts, int Flights, int MayHaveBeen, int NotRecorded, int ToCome, int SessionsHere, int SessionsUnknown)
{
    /// <summary>Nothing that is known, and nothing that can't be told, was there before.</summary>
    public bool First => Flights > 0 && (Landings, Starts, MayHaveBeen, NotRecorded, ToCome, SessionsHere, SessionsUnknown) == (0, 0, 0, 0, 0, 0, 0);
}

/// <summary>The last landing there.</summary>
/// <param name="Runway">Null, like the wind and the G: can't tell, and <see cref="Missing"/> says why.</param>
/// <param name="Across">Whole knots, without the side.</param>
/// <param name="Sure">False: a later one may have been, that can't be told.</param>
public sealed record LastLanding(string Id, DateOnly Date, string? Type, string? Runway, double? Across, double? G, bool Sure)
{
    /// <summary>What is said in the place of the runway, the wind and the G when there is none: what is missing and why.</summary>
    [JsonIgnore] public (string Runway, string Across, string G) Missing { get; init; }
}

public sealed record RunwayCount(string Runway, int Landings)
{
    /// <summary>Its scenery does not fit the list: how far off its centreline a landing was can't be told. Null: a landing that decides it is still to come.</summary>
    public bool? SceneryBeside { get; init; }
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}
/// <param name="Runways">The one landed on most first; of two as often, the one of the last landing.</param>
/// <param name="Counted">Landings whose runway is known, out of <paramref name="Of"/>.</param>
public sealed record RunwaysThere(IReadOnlyList<RunwayCount> Runways, int Counted, int Of);

/// <summary>The air times on this route, in this direction, on this type alone. Whole minutes. A flight that was going elsewhere and landed here is none of them.</summary>
public sealed record RouteTimes(double From, double To, int Counted, int Of, string Type);

/// <param name="Last">Null: no landing there is known.</param>
/// <param name="Runways">From 2 landings there. Null, as the next three, while there are too few or some are still being worked out.</param>
/// <param name="TaxiIn">The middle, in whole minutes, from 3 on.</param>
/// <param name="Stable">At 1,000 ft, from 3 that can be judged.</param>
/// <param name="Waiting">Flights that count here and lack values, because they are still being worked out.</param>
/// <param name="Goals">As the page has them, so they are not sent again.</param>
public sealed record BeforeView(
    string? From, string To, string? Type, BeenThere Been, LastLanding? Last, RunwaysThere? Runways, Figure? TaxiIn, double? TaxiInPlan,
    StableShare? Stable, RouteTimes? AirTime, int Waiting, [property: JsonIgnore] IReadOnlyList<GoalView> Goals)
{
    /// <summary>They lack the runway alone: the other lines are told.</summary>
    public bool OnlyRunways { get; init; }
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
    /// <summary>It as it is said.</summary>
    public IReadOnlyList<GoLine> Lines => BeforeYouGo.Say(this);
}

/// <summary>One line as it is said. The page puts the name of the line and the day before it.</summary>
public sealed record GoLine(string Id, DateOnly? On, string Words);

/// <summary>What the pilot's own flights say before the next one. No clock and no I/O; it reads and offers nothing else.</summary>
public static class BeforeYouGo
{
    public static BeforeView Of(NextFlight next, OwnFlights own, PlacesFlown places, IReadOnlyList<GoalView> goals)
    {
        var rows = own.Rows.Where(r => next.Began is not { } began || r.Flight.At < began).ToList();
        var sessions = own.Sessions.Where(s => next.Began is not { } began || s.Imported.Session.End < began).ToList();
        var unfinished = own.Unfinished.Count(at => next.Began is not { } began || at < began);

        var ends = rows.Select(places.EndOf).ToList();
        bool LandedHere(int i) => ends[i] is { } end && places.Same(end, next.To);
        var here = Enumerable.Range(0, rows.Count).Where(LandedHere).ToList();
        var starts = rows.Select(places.StartOf).ToList();
        var mayHaveLanded = rows.Select(r => places.MayHaveLandedAt(r, next.To)).ToList();
        bool Named(string? code) => code is not null && places.Same(code, next.To);

        var been = new BeenThere(here.Count, starts.Count(Named), rows.Count,
            Enumerable.Range(0, rows.Count).Count(i => !LandedHere(i) && !Named(starts[i])
                && (mayHaveLanded[i] || places.MayHaveStartedAt(rows[i], next.To))),
            own.Unreadable + unfinished, own.ToCome,
            sessions.Count(s => Named(s.From) || Named(s.To)),
            sessions.Count(s => !Named(s.From) && !Named(s.To) && (s.From is null || s.To is null)));

        var landings = here.Select(i => rows[i]).ToList();
        LastLanding? last = null;
        if (here.Count > 0)
        {
            var (at, row) = (here[^1], rows[here[^1]]);
            var sure = own.ToCome == 0 && own.UnreadableSince(row.Flight.At) == 0 && !mayHaveLanded.Skip(at + 1).Any(may => may)
                && !own.Unfinished.Any(u => u > row.Flight.At && !(u >= next.Began))
                && !sessions.Any(s => s.Imported.Session.Start > row.Flight.At && (s.To is null || Named(s.To)));
            last = new(row.Flight.Id, row.Date, row.Aircraft, RunwayOf(row), Together.WindAcross(row), row.Touchdown.G, sure)
            {
                Missing = (Why(row, "the runway", MetricKeys.LandingRunway), Why(row, "the wind across", MetricKeys.LandingCrosswind), Why(row, "the G", "landing.g")),
            };
        }

        var route = next is { From: { } from, Type: { } type }
            ? here.Where(i => starts[i] is { } start && places.Same(start, from) && (rows[i].Flight.Destination is null || Named(rows[i].Flight.Destination)) && string.Equals(rows[i].Aircraft, type, StringComparison.OrdinalIgnoreCase))
                .Select(i => rows[i]).ToList() : [];
        // Each line waits for what it is made of alone.
        var counts = Enumerable.Range(0, rows.Count).Where(i => LandedHere(i) || mayHaveLanded[i]).Select(i => rows[i].Flight).ToList();
        int WaitFor(params string[] keys) => own.ToCome + counts.Count(f => f.WaitsFor(keys));
        string[] others = ["flight.airTime", .. MetricKeys.Stable];
        var (ready, waiting) = (WaitFor(others) == 0, WaitFor([.. others, MetricKeys.LandingRunway]));
        var stable = LogbookQueries.StableOf(landings.Select(r => r.Stable1000).ToList());
        var (ways, to) = (new SetWays(own.Rows, new(BookRow.CentrelineTold)), ("to", (string?)next.To));
        var taxi = LogbookQueries.MedianOf(landings.Select(TaxiIn).ToList());
        return new(next.From, next.To, next.Type, been, last,
            waiting == 0 ? RunwaysOf(landings, ways, next.To) : null,
            ready && taxi.Counted >= InsightsRules.AirportLandings ? taxi with { Value = Whole(taxi.Value!.Value) } : null,
            next.TaxiInPlan is >= 0 and var plan && FlightWords.Sane(plan) ? Whole(plan) : null,
            ready && stable.Judged >= InsightsRules.AirportLandings ? stable : null,
            ready ? TimesOf(route, next.Type) : null,
            waiting, goals)
        {
            OnlyRunways = ready && waiting > 0,
            Sets = CountSets.Of([("been.landings", ways.To(landings, to)), ("been.starts", ways.To(rows.Where((_, i) => Named(starts[i])), ("from", next.To))),
                .. ready && stable.Judged >= InsightsRules.AirportLandings ? ways.Stable(landings, to) : []]),
        };
    }

    private const string Unknown = "wayPoint doesn't know ";

    /// <summary>What is said of a value of the landing that is not there.</summary>
    private static string Why(BookRow row, string what, string key) =>
        row.Flight.WaitsFor(key) ? $"{what["the ".Length..]} not worked out yet"
            : Answers.Why(row, key) switch
            {
                Reasons.NoRunwayMatch or Reasons.NoRunwayData when key != MetricKeys.LandingRunway => $"{Unknown}{what} without the runway",
                Reasons.NoRunwayMatch => $"{Unknown}{what} (no single one fits the landing)",
                Reasons.NoRunwayData => $"{Unknown}{what} (it has no runway data there)",
                _ => $"{Unknown}{what}",
            };

    /// <summary>"1.42 G. wayPoint doesn't know the runway, nor the wind across.": what is known stands first, and who doesn't know is said once.</summary>
    private static string KnownFirst(params string?[] parts)
    {
        var said = parts.OfType<string>().ToLookup(p => p.StartsWith(Unknown, StringComparison.Ordinal));
        string known = string.Join(", ", said[false]), missing = string.Join(", nor ", said[true].Select(p => p[Unknown.Length..]));
        return string.Join(" ", new[] { known, missing.Length > 0 ? Unknown + missing : "" }.Where(s => s.Length > 0).Select(s => s + "."));
    }

    /// <summary>The name of the runway end a landing was on: 241 is "24L". Null: can't tell.</summary>
    public static string? RunwayOf(BookRow row) =>
        row.Flight.Metric(MetricKeys.LandingRunway) is { } code && code == Math.Floor(code) && code is >= 10 and <= 363 && code % 10 <= 3
            ? ((int)code / 10).ToString("00", CultureInfo.InvariantCulture) + ((int)code % 10) switch { 1 => "L", 2 => "C", 3 => "R", _ => "" } : null;

    private static RunwaysThere? RunwaysOf(IReadOnlyList<BookRow> landings, SetWays ways, string code) =>
        landings.Count >= InsightsRules.RunwayLandings && Counted(landings, ways, code) is { Counted: > 0 } counted ? counted : null;

    /// <param name="code">The airport they were at.</param>
    internal static RunwaysThere Counted(IReadOnlyList<BookRow> landings, SetWays ways, string code)
    {
        var told = landings.Select((r, i) => (Name: RunwayOf(r), At: i, Row: r)).Where(r => r.Name is not null).ToList();
        return new(told.GroupBy(r => r.Name!).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(r => r.At))
            .Select(g => new RunwayCount(g.Key, g.Count()) { SceneryBeside = g.Any(r => r.Row.Flight.WaitsFor(MetricKeys.LandingCentreline)) ? null : g.Any(r => r.Row.SceneryBeside),
                Sets = CountSets.Of(("landings", ways.To(g.Select(r => r.Row), ("to", code), ("rwy", g.Key)))) }).ToList(), told.Count, landings.Count);
    }

    private static double? TaxiIn(BookRow row) => LogbookQueries.Minutes(row.Flight.Landed, row.Flight.OnBlocks);

    private static RouteTimes? TimesOf(IReadOnlyList<BookRow> route, string? type)
    {
        var told = route.Select(r => r.Flight.Metric("flight.airTime")).OfType<double>().Where(t => t > 0 && FlightWords.Sane(t)).Select(Whole).ToList();
        return told.Count == 0 ? null : new(told.Min(), told.Max(), told.Count, route.Count, type!);
    }

    private static double Whole(double minutes) => Math.Round(minutes, MidpointRounding.AwayFromZero);

    /// <summary>The lines that have something to say, each with what it counts.</summary>
    public static IReadOnlyList<GoLine> Say(BeforeView view)
    {
        List<GoLine> lines = [new("been", null, Say(view.Been))];
        if (view.Last is { } last)
            lines.Add(new("last", last.Date, (last.Sure || last is { Runway: null, Across: null, G: null } ? "" : "The last landing wayPoint knows enough about: ")
                + KnownFirst(last.Runway is { } runway ? $"runway {runway}" : last.Missing.Runway,
                    last.Across is { } across ? Text($"{across} kt across") : last.Missing.Across,
                    last.G is { } g ? Text($"{g:0.00} G") : last.Missing.G,
                    last.Type is { } flown && !string.Equals(flown, view.Type, StringComparison.OrdinalIgnoreCase) ? $"on the {flown}" : null)));
        if (view.Runways is { } runways)
            lines.Add(new("runways", null, string.Join(", ", runways.Runways.Select((r, i) =>
                Text($"{r.Runway} on {r.Landings}") + (i == 0 ? Text($" of {Of(runways.Of, "landing")}") : ""))) + "." + CantTell(runways.Of - runways.Counted)));
        if (view.TaxiIn is { Value: { } taxi } figure)
            lines.Add(new("taxiIn", null, Text($"{Minutes(taxi)}, the middle of {Of(figure.Counted, "landing")}")
                + (view.TaxiInPlan is { } plan ? $". The plan gives {Minutes(plan)}." : ".") + CantTell(figure.Of - figure.Counted)));
        if (view.Stable is { } stable)
            lines.Add(new("stable", null, Text($"Stable at 1,000 ft on {stable.Stable} of {Of(stable.Judged, "landing")}.") + CantTell(stable.CantTell)));
        if (view.AirTime is { } air)
            lines.Add(new("airTime", null, (air.Counted == 1 ? $"{Hours(air.From)}, on 1 flight"
                : air.From == air.To ? Text($"{Hours(air.From)} on each of {air.Counted} flights") : Text($"{Hours(air.From)} to {Hours(air.To)} over {air.Counted} flights"))
                + $" on this route on the {air.Type}." + CantTell(air.Of - air.Counted)));
        if (view.Waiting > 0)
            lines.Add(new("waiting", null, Text($"Still being worked out: {Of(view.Waiting, "flight")}. Until then ")
                + (view.OnlyRunways ? "the runways there are not told." : "nothing is said of what is usual there.")));
        lines.AddRange(view.Goals.Select(g => new GoLine("goal:" + g.Id, null, g.Last.Count == 0 ? "No flight yet that can be judged."
            : Text($"Met on {g.Met} of your last {Of(g.Last.Count, "flight")} that can be judged") + (g.Type is { } type ? $", on the {type}." : "."))));
        return lines;
    }

    private static string Say(BeenThere been)
    {
        if (been.First) return "First time for you.";
        // The one flight there is: said once, so that it does not read as two.
        var onlyOne = been is { Flights: 1, MayHaveBeen: 1 };
        List<string> said =
        [
            been.Flights == 0 ? been.NotRecorded + been.ToCome == 0 ? "No flight with wayPoint yet." : "No flight with wayPoint that can be counted yet."
                : onlyOne ? "Your 1 flight with wayPoint may have been there."
                : been.Landings > 0 ? Text($"{Of(been.Landings, "landing")} there in {Of(been.Flights, "flight")} with wayPoint.")
                : Text($"No landing there is known in {Of(been.Flights, "flight")} with wayPoint."),
        ];
        // Beside landings the starts are nothing new.
        if (been is { Landings: 0, Starts: > 0 }) said.Add(Text($"{Of(been.Starts, "flight")} began there."));
        if (been.MayHaveBeen > 0 && !onlyOne)
            said.Add(been.Landings + been.Starts > 0 ? Text($"{Of(been.MayHaveBeen, "other flight")} may have been there.") : Text($"{been.MayHaveBeen} of them may have been there."));
        if (been.NotRecorded > 0) said.Add(Text($"{been.NotRecorded}{(been.Flights == 0 ? "" : " more")} can't be read, or {(been.NotRecorded == 1 ? "was" : "were")} not recorded to the end."));
        if (been.ToCome > 0) said.Add(Text($"Still to be read: {Of(been.ToCome, "flight")}."));
        if (been.SessionsHere > 0) said.Add(Text($"Brought in with this airport: {Of(been.SessionsHere, "session")}."));
        if (been.SessionsUnknown > 0) said.Add(Text($"Brought in without both airports: {Of(been.SessionsUnknown, "session")}."));
        return string.Join(" ", said);
    }

    internal static string Text(FormattableString text) => FormattableString.Invariant(text);
    internal static string Of(int count, string what) => Text($"{count} {what}{(count == 1 ? "" : "s")}");
    /// <summary>"3:05 h", as the page has an air time.</summary>
    internal static string Hours(double minutes) => Text($"{(int)minutes / 60}:{(int)minutes % 60:00} h");
    private static string Minutes(double minutes) => minutes < 1 ? "under 1 min" : Text($"{minutes} min");
    private static string CantTell(int others) => others == 0 ? "" : Text($" Can't tell on {others}.");
}
