using WayPoint.Core.Aircraft;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Insights;

/// <summary>What the evening before pushback is worked out from.</summary>
public sealed record EveningFacts(
    IReadOnlyList<StartMark> Tools, IReadOnlyList<AskRow> Asks, IReadOnlyList<CheckRow> Checks, DateTimeOffset? BookingPressed,
    DateTimeOffset? Booked, IReadOnlyList<DateTimeOffset> PlanPressed, IReadOnlyList<DateTimeOffset> PlanPicked,
    DateTimeOffset? FilingPressed = null)
{
    public static EveningFacts None { get; } = new([], [], [], null, null, [], []);
}

/// <summary>The estimated times of the plan a flight has, all from the same plan.</summary>
/// <param name="PickedAt">When it was read for the flight.</param>
public sealed record AccountPlan(DateTimeOffset PickedAt, DateTimeOffset? OffBlocks, DateTimeOffset? TakeOff, DateTimeOffset? Landing, DateTimeOffset? OnBlocks);

/// <summary>One flight as the logbook holds it: what of it never changes once it is done.</summary>
public sealed record LogbookFlight
{
    public required string Id { get; init; }
    /// <summary>When Start was pressed, else the first sample.</summary>
    public required DateTimeOffset At { get; init; }
    public required DateTimeOffset FirstSampleAt { get; init; }
    public string? Departure { get; init; }
    /// <summary>The plan's destination, else the typed one; where the flight really ended is <see cref="Arrival"/>.</summary>
    public string? Destination { get; init; }
    /// <summary>The plan's own position for it.</summary>
    public (double Lat, double Lon)? DestinationPlan { get; init; }
    public TrackPlace? FromPlace { get; init; }
    public TrackPlace? LastPlace { get; init; }
    public string? Type { get; init; }
    public string? Title { get; init; }
    public string? Registration { get; init; }
    public string? Callsign { get; init; }
    /// <summary>The callsign the network showed it connected with.</summary>
    public string? NetworkCallsign { get; init; }
    public string? Scenario { get; init; }
    public DateTimeOffset? StartAt { get; init; }
    public DateTimeOffset? OffBlocks { get; init; }
    public DateTimeOffset? TakeOff { get; init; }
    public DateTimeOffset? Landed { get; init; }
    public DateTimeOffset? OnBlocks { get; init; }
    /// <summary>How it ended, as <see cref="EndJudge.Told"/> has it. Null: an older version ended it.</summary>
    public FlightEnd? Judged { get; init; }
    public double? PlannedBlockMinutes { get; init; }
    public bool HasPlan { get; init; }
    /// <summary>Null without a plan, or with one that can't be read now.</summary>
    public AccountPlan? PlanTimes { get; init; }
    /// <summary>It has a plan that can't be read now: what is here is without it, and is not kept.</summary>
    public bool PlanUnread { get; init; }
    /// <summary>With <see cref="PlanUnread"/>: its planner failed or is switched off, so the plan is not on its way.</summary>
    public bool PlanGivenUp { get; init; }
    /// <summary>Nothing that is worked out of it is kept yet.</summary>
    public bool NotWorkedOut { get; init; }
    /// <summary>Some of its values are still to come: there are none, they are of a method before this one's, or its plan is being read.</summary>
    public bool Waits => NotWorkedOut || (PlanUnread && !PlanGivenUp) || Metrics.Any(m => m.Method != FlightMetrics.Method);
    /// <summary>One of these is still to come. A value of a method before this one's is there when <see cref="MetricMethods"/> says it stands.</summary>
    public bool WaitsFor(params IReadOnlyList<string> keys) => keys.Count > 0 && (NotWorkedOut || (PlanUnread && !PlanGivenUp)
        || (CentrelineToCome && keys.Contains(MetricKeys.LandingCentreline))
        || (Metrics.FirstOrDefault(m => m.Method != FlightMetrics.Method) is not null && keys.Any(StillToCome)));
    /// <summary>Whether its centreline can be told turns on landings that are still to come: see <see cref="BookRow.SceneryBeside"/>.</summary>
    public bool CentrelineToCome { get; init; }
    private bool StillToCome(string key) =>
        Metrics.FirstOrDefault(m => m.Key == key) is { } held ? !MetricMethods.Stands(held.Method, key) : MetricMethods.Has(key);
    /// <summary>The plugins it was flown with.</summary>
    public FlightPlugins On { get; init; } = FlightPlugins.None;
    public IReadOnlyList<Metric> Metrics { get; init; } = [];
    public IReadOnlyList<GateView> Gates { get; init; } = [];
    public EveningFacts Evening { get; init; } = EveningFacts.None;
    /// <summary>When the services at the stand and the pushback ran. One without a row was not called or not read: it can't be told which.</summary>
    public IReadOnlyList<ServiceRow> Services { get; init; } = [];
    /// <summary>The ATC online where the aircraft was. Empty for a flight that kept none: offline, or from before they were kept.</summary>
    public IReadOnlyList<AtcSpanRow> Atc { get; init; } = [];
    /// <summary>It is from before the book kept them.</summary>
    public bool ServicesNotKept { get; init; }

    public double? Metric(string key) => Metrics.FirstOrDefault(m => m.Key == key)?.Value;

    /// <param name="servicesSince">From when the book kept the times of the services; null when it does not say.</param>
    public static LogbookFlight From(StoredFlight flight, PlanSummary? plan, TrackEnds ends, IReadOnlyList<Metric> metrics,
        IReadOnlyList<EventRow> events, NetworkRows network, FlightPlugins on, DateTimeOffset? planPickedAt, DateTimeOffset? servicesSince)
    {
        metrics = MetricKeys.AsEnded(metrics, EndJudge.Told(flight));
        var (offBlocks, takeOff, landed, onBlocks) = FlightFigures.Times(flight.Stages);
        static string? Code(params string?[] codes) =>
            codes.FirstOrDefault(c => !string.IsNullOrEmpty(c)) is { } code && KnownAirports.IsCode(code) ? code : null;
        var times = plan?.Times;
        return new()
        {
            Id = flight.Id,
            At = flight.Start?.At ?? flight.StartedAt,
            FirstSampleAt = flight.StartedAt,
            Departure = Code(plan?.Origin.Icao, flight.Start?.From),
            Destination = Code(plan?.Destination.Icao, flight.Start?.To),
            DestinationPlan = plan?.Destination is { Lat: { } lat, Lon: { } lon } ? (lat, lon) : null,
            // A flight picked up in the air has no departure place.
            FromPlace = offBlocks is null ? null : ends.First,
            LastPlace = ends.Last,
            Type = AircraftOf.Type(flight, plan),
            Title = flight.AircraftTitle,
            Registration = AircraftOf.Registration(flight, plan),
            Callsign = flight.State.Values?.Callsign.Value ?? flight.State.Pick?.Callsign ?? plan?.Callsign,
            NetworkCallsign = Network.NetworkFlow.ConnectedAs(network.External),
            Scenario = flight.Start?.Scenario,
            On = on,
            StartAt = flight.Start?.At,
            Judged = EndJudge.Told(flight),
            OffBlocks = offBlocks, TakeOff = takeOff, Landed = landed, OnBlocks = onBlocks,
            PlannedBlockMinutes = times is { EstOut: { } estOut, EstIn: { } estIn } && estIn > estOut ? (estIn - estOut).TotalMinutes : null,
            HasPlan = plan is not null,
            PlanTimes = times is not null && planPickedAt is { } picked ? new(picked, times.EstOut, times.EstOff, times.EstOn, times.EstIn) : null,
            Metrics = metrics,
            Gates = FlightScores.Gates(metrics, ScoreDraft.Current),
            Evening = new((flight.State.Starts?.Tools ?? []).Where(m => m.Name is null).ToList(), network.Asks, network.Checks,
                flight.State.Booking?.PressedAt, flight.State.Booking?.BookedAt,
                events.Where(e => e.Kind == EventKind.PlanPressed).Select(e => e.At).ToList(),
                events.Where(e => e.Kind == EventKind.PlanPicked).Select(e => e.At).ToList(), flight.State.Filing?.PressedAt),
            Services = flight.Services,
            Atc = flight.Atc,
            ServicesNotKept = flight.StartedAt < servicesSince,
        };
    }

    /// <summary>
    /// The planned or typed destination, unless the flight was judged to end otherwise or, where nobody judged it or could
    /// tell, the recording shows it ended elsewhere. That is worked out when read: a plan stored since may have told
    /// wayPoint where the airport is.
    /// </summary>
    /// <param name="positionOf">Where an airport is; null: nobody knows.</param>
    public (string? To, string? Reason) Arrival(Func<string, (double Lat, double Lon)?> positionOf)
    {
        if (Destination is not { } code) return (null, "noAirport");
        if (Judged?.Kind == EndKind.Arrived) return (code, null);
        if (EndJudge.NotAsPlanned(Judged) is { } end) return (null, EndJudge.WasStopped(end) ? Reasons.NotAsPlanned : "endedElsewhere");
        var there = DestinationPlan ?? positionOf(code);
        return there is { } at && LastPlace is { } last && Geo.DistanceNm(last.Lat, last.Lon, at.Lat, at.Lon) > InsightsRules.ArrivedNm
            ? (null, "endedElsewhere") : (code, null);
    }
}

/// <summary>A flight as one view counts it: what depends on the other flights is worked out for each view.</summary>
public sealed record BookRow(LogbookFlight Flight)
{
    public string? To { get; init; }
    public string? ToReason { get; init; }
    /// <summary>Where it landed, when <see cref="To"/> has none: a diverted flight, or one whose destination nobody told. Null: it can't be told.</summary>
    public string? LandedAt { get; init; }
    /// <summary>It was stopped before it was parked: the logbook has it, and it counts in nothing but the hours.</summary>
    public bool Stopped => EndJudge.WasStopped(Flight.Judged);
    /// <summary>The flights that count. Every reader but the logbook's list and the hours is handed these alone.</summary>
    public static IReadOnlyList<BookRow> Counted(IReadOnlyList<BookRow> rows) => rows.Any(r => r.Stopped) ? rows.Where(r => !r.Stopped).ToList() : rows;
    /// <summary>The airport it ended at, as the counts of the airports take it.</summary>
    public string? End => To ?? LandedAt;
    /// <summary>Its type as the pages group it: the code, else the title.</summary>
    public string? Aircraft { get; init; }
    public int NumberOnType { get; init; } = 1;
    /// <summary>The next completed flight can't be read, so it has no row: no run goes on across it.</summary>
    public bool UnreadableAfter { get; init; }
    /// <summary>It landed on a runway whose scenery does not fit the list, so its centreline can't be told: see <see cref="RunwayMatch.SceneryIsBeside"/>.</summary>
    public bool SceneryBeside { get; init; }
    /// <summary>It began before the book kept what 1.0.16 keeps, or that can't be told.</summary>
    public bool FromEarlierVersion { get; init; }
    /// <summary>What the pages ask of a landing before its centreline is counted anywhere.</summary>
    public static bool CentrelineTold(BookRow row) => !row.SceneryBeside;
    public ScoreView Landing { get; init; } = new("landing", "none", null, 0, 0, []);
    public ScoreView Score { get; init; } = new("flight", "none", null, 0, 0, []);
    /// <summary>The PC's local time of <see cref="LogbookFlight.At"/>.</summary>
    public DateTime Local { get; init; }
    /// <summary>Flights of the book that are still to be read. They are in no row, and nobody knows what they hold.</summary>
    public int Unread { get; init; }
    /// <summary>
    /// None of these flights is still to be read, and none still to be worked out for one of these values. Only then something that
    /// rests on them may be said of all of them.
    /// </summary>
    public static bool Whole(IEnumerable<BookRow> rows, params IReadOnlyList<string> keys) => rows.All(r => r.Unread == 0 && !r.Flight.WaitsFor(keys));
    /// <summary>Its landing score is still to come. The place on the runway has a part in it only since 1.0.16.</summary>
    public bool ScoreWaits => Flight.WaitsFor(MetricKeys.Score)
        || (Landing.Parts.Any(p => p.Id is "aiming" or "centreline" && p.Reason != Reasons.Before1016) && Flight.WaitsFor(MetricKeys.Place));
    public DateOnly Date => DateOnly.FromDateTime(Local);
    /// <summary>The local weekday (0 is Monday) and hour of its Start. Null without one.</summary>
    public (int Weekday, int Hour)? Began => Flight.StartAt is null ? null : (((int)Local.DayOfWeek + 6) % 7, Local.Hour);
    public double? BlockMinutes => Flight is { OffBlocks: { } off, OnBlocks: { } on } && on > off ? (on - off).TotalMinutes : null;
    public double? Rate => Flight.Metric("landing.rate");
    public TouchdownG Touchdown => Insights.Touchdown.Judge(Flight.Metric("landing.g"), Aircraft,
        reason: Flight.Metrics.FirstOrDefault(m => m.Key == "landing.g")?.Reason);
    public bool? Stable1000 => Flight.Gates.FirstOrDefault(g => g.Feet == 1000)?.Stable;
    public bool? Stable500 => Flight.Gates.FirstOrDefault(g => g.Feet == 500)?.Stable;

    /// <summary>The rows of a view, oldest first.</summary>
    /// <param name="completed">Every completed flight, oldest first, as the store counts them: also the unreadable.</param>
    /// <param name="read">The flights whose rows could be read.</param>
    /// <param name="since">When the book came to 1.0.16: see <see cref="ScoreContext.Counts"/>.</param>
    /// <param name="unread">Of the completed ones, those still to be read.</param>
    /// <param name="places">Where a flight that ended elsewhere landed. Null: such a landing is on no known runway.</param>
    /// <param name="beside">The flights whose landing is on a runway whose scenery does not fit the list, by all landings of the file.</param>
    public static IReadOnlyList<BookRow> Of(IReadOnlyList<EarlierFlight> completed, IReadOnlyDictionary<string, LogbookFlight> read,
        KnownAirports airports, TimeZoneInfo zone, ScoreDraft draft, DateTimeOffset? since, int unread = 0, PlacesFlown? places = null,
        IReadOnlySet<string>? beside = null)
    {
        var codeOfTitle = AircraftOf.Codes(completed);

        List<BookRow> rows = [];
        for (var i = 0; i < completed.Count; i++)
        {
            if (!read.TryGetValue(completed[i].Id, out var flight))
            {
                if (!completed[i].Stopped && rows.FindLastIndex(r => !r.Stopped) is >= 0 and var before) rows[before] = rows[before] with { UnreadableAfter = true };
                continue;
            }
            var onType = 0;
            for (var k = 0; k < i; k++)
                if (!completed[k].Stopped && AircraftOf.SameType(completed[k], flight.Type, flight.Title)) onType++;
            var type = AircraftOf.Group(completed[i], codeOfTitle, flight.Type);
            var (to, why) = flight.Arrival(places is null ? airports.PositionOf : places.PositionOf);
            rows.Add(new(flight)
            {
                To = to, ToReason = why,
                Aircraft = type,
                NumberOnType = onType + 1,
                Local = TimeZoneInfo.ConvertTime(flight.At, zone).DateTime,
                Unread = unread,
                SceneryBeside = beside?.Contains(flight.Id) == true,
            });
        }
        if (places is not null) WithPlacesLandedAt(rows, places);
        WithCentrelinesToCome(rows, places, unread);
        for (var i = 0; i < rows.Count; i++)
        {
            var (row, flight) = (rows[i], rows[i].Flight);
            var counts = ScoreContext.Counts(flight.FirstSampleAt, since);
            if (row.Stopped)
            {
                rows[i] = row with { FromEarlierVersion = !counts };
                continue;
            }
            var (landing, score) = FlightScores.From(flight.Metrics, new(row.NumberOnType - 1, flight.On, flight.HasPlan, row.Aircraft, flight.PlanUnread,
                counts, row.SceneryBeside), draft);
            rows[i] = row with { Landing = landing, Score = score, FromEarlierVersion = !counts };
        }
        return rows;
    }

    /// <summary>An airport the book has under another code keeps the book's.</summary>
    private static void WithPlacesLandedAt(List<BookRow> rows, PlacesFlown places)
    {
        List<string>? known = null;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].To is not null || places.EndOf(rows[i]) is not { } end) continue;
            known ??= rows.SelectMany(r => new[] { r.Flight.Departure, r.To }).OfType<string>().Distinct().ToList();
            rows[i] = rows[i] with { LandedAt = known.Contains(end) ? end : known.FirstOrDefault(c => places.Same(c, end)) ?? end };
        }
    }

    /// <summary>
    /// All landings on a runway end say together whether its scenery fits the list. So while one of them can still come, and those there
    /// are leave it open, the centreline of each is still to come.
    /// </summary>
    private static void WithCentrelinesToCome(List<BookRow> rows, PlacesFlown? places, int unread)
    {
        string? At(BookRow r) => places is null ? r.To : places.EndOf(r);
        string[] keys = [MetricKeys.LandingRunway, MetricKeys.LandingCentreline];
        List<string?>? waiting = null;
        var landings = rows.Select((r, i) => (Row: r, At: i, End: r.Stopped ? null : r.Flight.Metric(MetricKeys.LandingRunway), Off: r.Flight.Metric(MetricKeys.LandingCentreline)))
            .Where(l => l.End is not null && l.Off is not null);
        foreach (var end in landings.GroupBy(l => (Airport: At(l.Row), l.End)))
        {
            var off = end.Select(l => l.Off!.Value).ToList();
            if (end.Key.Airport is not { } airport || !RunwayMatch.SceneryMayBeBeside(off)) continue;
            waiting ??= rows.Where(r => !r.Stopped && r.Flight.WaitsFor(keys)).Select(At).ToList();
            if (unread == 0 && !waiting.Any(w => w is null || w == airport)) continue;
            foreach (var l in end)
                rows[l.At] = l.Row with { Flight = l.Row.Flight with { CentrelineToCome = true } };
        }
    }
}
