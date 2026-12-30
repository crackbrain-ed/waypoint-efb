using System.Text.Json.Serialization;
using WayPoint.Core.Session;

namespace WayPoint.Core.Insights;

/// <summary>A number with what it was worked out from: <paramref name="Counted"/> values could be told out of <paramref name="Of"/>.</summary>
public sealed record Figure(double? Value, int Counted, int Of);

/// <summary>Stable at 1,000 ft. "Not yet" and "can't tell" stay apart.</summary>
public sealed record StableShare(int Stable, int Judged, int CantTell);

/// <summary>A score as a row or a point shows it. State is scored, partsOnly or none.</summary>
public sealed record ScoreSummary(string State, int? Number);

/// <param name="Method">"insights 1".</param>
/// <param name="Today">The PC's local date, by the session's clock.</param>
/// <param name="Unreadable">Completed flights left out because their rows can't be read.</param>
/// <param name="Through">The local date of the newest flight.</param>
public sealed record InsightsView(
    string Method, string ScoreMethod, DateTimeOffset Now, DateOnly Today, int Flights, int Unreadable, DateOnly? Through,
    BandView Band, HomeView Home, YouView You, IReadOnlyList<TypeCard> Types, AirportsView Airports, EveningsView Evenings,
    IReadOnlyList<LogRow> Logbook, CoachingView Coaching, ImportedView? Imported)
{
    /// <summary>Flights that are still being worked out, the unread ones among them. A figure that needs a value they lack is not told.</summary>
    public int Waiting { get; init; }
    /// <summary>Of these, the ones without the values every page needs. While it is not 0 the middles, the runs and the best that rest on one are not told.</summary>
    public int WithoutValues { get; init; }
    /// <summary>Of these, the ones that are still to be read. While it is not 0 only the logbook's rows and the goals say something, of the flights read so far.</summary>
    public int Unread { get; init; }

    /// <summary>The newest flight beside the ones before it. Null without a flight.</summary>
    public LastFlightView? Last { get; init; }
    /// <summary>What the pilot's flights say of the one that is planned or booked. Null when none is; then there is <see cref="FlyNext"/>. Never both.</summary>
    public BeforeView? Before { get; init; }
    public FlyNextView? FlyNext { get; init; }
    public required AnswersView Answers { get; init; }
    public required ChaptersView Chapters { get; init; }
    /// <summary>Null while there are too few flights for a mark, and while some are still to be read.</summary>
    public MarksView? Marks { get; init; }
    /// <summary>The flights that were stopped, the newest first. They are in no other number here but the hours. Null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<StoppedRow>? Stopped { get; init; }
    /// <summary>The ids of <see cref="LogRow.Measures"/>, in their order.</summary>
    public IReadOnlyList<string> Measures { get; } = Usual.Order;
}

/// <param name="At">Its place in the list of all flights, the newest being 0.</param>
public sealed record StoppedRow(int At, LogRow Row);

/// <param name="Usual">Its measures beside what is usual, and which one stood out.</param>
/// <param name="Account">Its minutes between the plan and the stand.</param>
public sealed record LastFlightView(string Id, UsualView Usual, AccountView Account);

/// <summary>What the first page takes from beside the logbook.</summary>
/// <param name="Next">The flight that is planned or booked. Null: none is.</param>
/// <param name="Unfinished">As <see cref="OwnFlights"/> has it.</param>
/// <param name="SimNow">Where the aircraft stands, read from the sim in this moment. Null: not read.</param>
/// <param name="Seen">When each answer was opened last, as <see cref="Insights.Answers.Of"/> asks it.</param>
public sealed record BesideTheBook(PlacesFlown Places, NextFlight? Next, IReadOnlyList<DateTimeOffset> Unfinished, (double Lat, double Lon)? SimNow,
    IReadOnlyDictionary<(string Id, string? Type), DateTimeOffset> Seen);

public sealed record HomeView(WeekView Week, IReadOnlyList<ScorePoint> Scores, FormView Form)
{
    /// <summary>The debrief of the newest flight in the logbook. Null without a flight, and when that one can't be read.</summary>
    public DebriefView? Latest { get; init; }
    /// <summary>The soft or good landings in a row, by <see cref="Milestones.TouchdownRun"/>. Null below 3 flights.</summary>
    public RunView? Run { get; init; }
    /// <summary>The scores and their medians hold landings from before 1.0.16, whose place on the runway did not count, and later ones that count it.</summary>
    public bool ScoresMixed { get; init; }
}
/// <param name="Now">Up to the newest flight.</param>
/// <param name="Longest">The most in the logbook; the run now counts too.</param>
public sealed record RunView(int Now, int Longest);

/// <summary>The first 10 flights against the last 10; the landing rate's, beside the G, are in <see cref="RateView"/>.</summary>
/// <param name="Approach">How many were stable at 1,000 ft.</param>
/// <param name="Descent">Median minutes between the top of descent and the plan's, early or late.</param>
/// <param name="AirTime">Median minutes between the air time and the plan's, shorter or longer.</param>
/// <param name="Pushback">Median minutes from Start to pushback.</param>
public sealed record FormView(FormRow Approach, FormRow Descent, FormRow AirTime, FormRow Pushback)
{
    /// <summary>Median G at touchdown.</summary>
    public required FormRow Touchdown { get; init; }
    /// <summary>The aim: a G up to this, soft and good alike.</summary>
    public double TouchdownTo { get; init; } = Insights.Touchdown.GoodTo;
}
/// <summary>Both tens are of the flights that have the value, so no flight is in both.</summary>
/// <param name="First10">Null below 20 told values.</param>
/// <param name="Told">Flights that have the value, of all.</param>
public sealed record FormRow(Figure Last10, double? First10, int Told);

/// <summary>The last 7 local days. <paramref name="Latest"/> is the newest flight of all.</summary>
public sealed record WeekView(int Flights, int RatesJudged, int InBand, int ApproachesJudged, int Stable, LeadFlight? Latest);
public sealed record LeadFlight(DateOnly Date, string? From, string? To, double? Rate, bool? Stable1000)
{
    /// <summary>The G at touchdown and its word, by <see cref="Touchdown.Judge"/>; both null without a reading.</summary>
    public double? G { get; init; }
    public string? Word { get; init; }
}
public sealed record ScorePoint(string Id, DateOnly Date, int? Landing, int? Flight, double? Median);

/// <summary>The last approaches on one axis, the newest first.</summary>
/// <param name="LeftOut">Newer flights than the oldest one here that have no approach to draw.</param>
public sealed record ApproachesView(IReadOnlyList<FlownApproach> Approaches, int LeftOut)
{
    /// <summary>Flights of the book that are still to be read, so there may be more. Not sent when there is none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Unread { get; init; }
    /// <summary>Only when a range was asked for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BandOfApproaches? Band { get; init; }
}
/// <param name="TouchdownSpeedKt">The pilot's own: the aircraft's approach speed is not read.</param>
/// <param name="FlapsReason">Why no point has a flap position, or null; the same for the gear.</param>
public sealed record FlownApproach(
    string Id, DateOnly Date, string? From, string? To, string? Aircraft, double? TouchdownSpeedKt, bool? Stable1000, bool? Stable500,
    string? FlapsReason, string? GearReason, IReadOnlyList<Session.ApproachPoint> Points);

public sealed record YouView(
    DateOnly? Since, int Online, int ScenarioUnknown, Figure BlockMinutes, DateOnly LatelySince, double LatelyMinutes,
    RateView Rate, StableShare Stable, int Airports, TrendView Trend, IReadOnlyList<Square> Squares, CalendarView Calendar,
    HoursView Hours, IReadOnlyList<Milestone> Milestones, NextMilestone? Next, AircraftHours ByAircraft)
{
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}

/// <param name="First10">This and the range are null below 20 told rates.</param>
public sealed record RateView(Figure Last10, double? First10, double? RangeFrom, double? RangeTo);

/// <param name="Points">A point per told rate, oldest first.</param>
/// <param name="Of">Flights the chart is over.</param>
public sealed record TrendView(IReadOnlyList<TrendPoint> Points, int Of)
{
    /// <summary>The best landing score was found among landings from before 1.0.16, whose place on the runway did not count, and later ones that count it.</summary>
    public bool BestMixed { get; init; }
}
public sealed record TrendPoint(string Id, DateOnly Date, double Rate, bool InBand, double? Median, bool Latest, bool Best)
{
    /// <summary>The G at touchdown and its word; both null without a reading.</summary>
    public double? G { get; init; }
    public string? Word { get; init; }
}
public sealed record Square(DateOnly Date, bool? High, bool? Low, bool Latest);

public sealed record CalendarView(DateOnly From, DateOnly To, IReadOnlyList<DayCount> Days);
/// <param name="Imported">Imported sessions that began on it.</param>
public sealed record DayCount(DateOnly Date, int Flights, int Imported)
{
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}

/// <summary>Flights by weekday (0 is Monday) and two hour block of the local Start.</summary>
public sealed record HoursView(int FirstHour, int LastHour, IReadOnlyList<HourCell> Cells, int NoStart)
{
    /// <summary>The same flights by each hour of the day, 0 to 23, and by weekday, Monday first.</summary>
    public required IReadOnlyList<StartCount> ByHour { get; init; }
    public required IReadOnlyList<StartCount> ByWeekday { get; init; }
}
/// <param name="At">The hour, or the weekday.</param>
public sealed record StartCount(int At, int Flights, int Imported)
{
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}
public sealed record HourCell(int Weekday, int Hour, int Flights, int Imported);

/// <summary>Block hours per month, oldest month first, "yyyy-MM".</summary>
public sealed record AircraftHours(IReadOnlyList<string> Months, IReadOnlyList<MonthSeries> Series);
/// <param name="Name">The type, or null for a flight whose type can't be told and for the other types.</param>
public sealed record MonthSeries(string? Name, bool Other, IReadOnlyList<double> Minutes);

/// <param name="Kind">firstFlight, firstLanding, firstType, bandStreak (soft or good landings in a row), stableStreak, flights, hours or bestScore.</param>
public sealed record Milestone(
    string Kind, DateOnly Date, string? Code = null, string? From = null, string? To = null, double? Value = null,
    int? Count = null, string? Type = null);
/// <summary>The next hours mark, and the next mark of landings in a row.</summary>
/// <param name="Streak">Null while flights are still being worked out.</param>
public sealed record NextMilestone(int Hours, int ToGo, NextStreak? Streak);
/// <param name="Landings">The next full ten of soft or good landings in a row.</param>
public sealed record NextStreak(int Landings, int ToGo);

/// <param name="Name">The type's code, else the title; null when neither is known.</param>
public sealed record TypeCard(
    string Key, string? Name, int Flights, DateOnly FirstFlown, DateOnly LastFlown, Figure BlockMinutes, Figure Rate,
    StableShare Stable, string FuelReason, IReadOnlyList<RatePoint> Rates, IReadOnlyList<Airframe> Airframes, TrendView Trend)
{
    /// <summary>The median G at touchdown.</summary>
    public required Figure G { get; init; }
    /// <summary>Each landing with a G reading, oldest first, also one without a rate.</summary>
    public required IReadOnlyList<LandingPoint> Landings { get; init; }
    public required TouchdownLimit Limit { get; init; }
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}
public sealed record RatePoint(double Rate, bool InBand);
public sealed record LandingPoint(double G, string Word);
public sealed record Airframe(string? Registration, int Flights, Figure BlockMinutes, Figure Rate, DateOnly LastFlown)
{
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}

public sealed record AirportsView(
    IReadOnlyList<AirportView> Airports, IReadOnlyList<RouteView> Routes, IReadOnlyList<MapPlace> Places, string? Home);
/// <param name="Visits">Landings there.</param>
/// <param name="Flights">Flights from or to it.</param>
/// <param name="Imported">Imported sessions filed from or to it.</param>
public sealed record AirportView(
    string Code, int Visits, int Flights, DateOnly? FirstVisit, Figure Rate, StableShare Stable, Figure TaxiIn, Figure TaxiOut,
    IReadOnlyList<Visit> Log, int Imported)
{
    /// <summary>The median G at touchdown.</summary>
    public required Figure G { get; init; }
    /// <summary>The runways landed on. Null without a landing, and while one of them is still to be worked out.</summary>
    public RunwaysThere? Runways { get; init; }
    /// <summary>The most wind across at a landing there. Null without a landing.</summary>
    public MostView? Across { get; init; }
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}
/// <summary>Taxi in of one landing, and taxi out of the next departure from there before another landing there.</summary>
public sealed record Visit(DateOnly Date, double? In, double? Out);
/// <summary>Both directions together. <paramref name="Weight"/> is 1 to 4; a local flight has one code twice.</summary>
public sealed record RouteView(string A, string B, int Flights, Figure BlockMinutes, Figure AgainstPlan, int Weight, bool Local)
{
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}
/// <summary>Its place as a globe draws it: to about a mile.</summary>
public sealed record MapPlace(string Code, double Lat, double Lon, int Flights);

/// <param name="Median">Of the last 20 told; counted and of are over every flight.</param>
public sealed record EveningsView(EveningView? Last, IReadOnlyList<EveningBar> Bars, Figure Median, CaughtView Caught);
/// <summary>Start to pushback of one flight; pieces are minutes from Start and add up to <paramref name="Minutes"/>.</summary>
/// <param name="Middles">Of the steps of <paramref name="Account"/>, as on the page of the evening's question.</param>
public sealed record EveningView(
    string Id, DateOnly Date, DateTimeOffset Start, DateTimeOffset Pushback, double Minutes, IReadOnlyList<Piece> Pieces,
    IReadOnlyList<double> NewPlanAt, AccountView Account, IReadOnlyList<StepMiddle> Middles);
/// <param name="Kind">waypoint, pilot, tool, services or unknown.</param>
public sealed record Piece(string Kind, double From, double To)
{
    /// <summary>Which step of wayPoint's own it was: book, plan or file, by the press that is stored. Null for the other kinds.</summary>
    public string? Step { get; init; }
}
public sealed record EveningBar(string Id, DateOnly Date, double Minutes, double? Median, bool Latest);
public sealed record CaughtView(int Catches, int Days, IReadOnlyList<CaughtItem> Items);
/// <param name="What">A check's id, or planRead for a newer plan.</param>
public sealed record CaughtItem(DateOnly Date, string What, string? Note, bool StillSo);

/// <param name="To">Null with <paramref name="ToReason"/>: endedElsewhere, noAirport, or notAsPlanned for one that was stopped.</param>
/// <param name="Aircraft">The type as the pages group it.</param>
public sealed record LogRow(
    string Id, DateOnly Date, string? From, string? To, string? ToReason, string? Aircraft, string? Registration,
    string? Callsign, double? BlockMinutes, double? Rate, ScoreSummary Landing, ScoreSummary Flight, bool? Stable1000,
    bool? Stable500)
{
    /// <summary>The G at touchdown and its word; both null without a reading, and then <see cref="GReason"/> says why.</summary>
    public double? G { get; init; }
    public string? Word { get; init; }
    public string? GReason { get; init; }
    /// <summary>
    /// The id of the measure that stood out, or one of three words: nothing (all that can be told were inside the usual), tooFew (flights on
    /// the type before it) and waits (something it rests on is still to come).
    /// </summary>
    public required string StoodOut { get; init; }
    /// <summary>Each measure as it is shown, in the order of <see cref="InsightsView.Measures"/>. Null: can't tell.</summary>
    public required IReadOnlyList<double?> Measures { get; init; }
    /// <summary>Where it landed when <see cref="To"/> is null. Null: it can't be told.</summary>
    public string? LandedAt { get; init; }
    /// <summary>How it ended, where that is not as planned. Null for all others, and for a flight an older version ended.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Session.EndedView? Ended { get; init; }
    /// <summary>Where a flight that did not end there was going. Null for all others.</summary>
    public string? PlannedTo { get; init; }
    /// <summary>Minutes on stand against the plan, plus is late: what leads a flight with too few before it. Null for all others, and when it can't be told.</summary>
    public int? AtStand { get; init; }
    /// <summary>Its runway, its place on it or the wind across is still being worked out: without a value it is not known yet.</summary>
    public bool RunwayToCome { get; init; }
    /// <summary>"24L". Null: can't tell.</summary>
    public string? Runway { get; init; }
    /// <summary>The wind across it, in whole knots without its side.</summary>
    public double? Across { get; init; }
    /// <summary>The two parts of that wind in whole knots: plus from the left, and plus from ahead. Null: can't tell.</summary>
    public double? WindLeft { get; init; }
    public double? WindAhead { get; init; }
    /// <summary>Feet from the centreline as in the measures, plus to the right. Null: can't tell.</summary>
    public double? Side { get; init; }
    /// <summary>The place is the sim's own; false: it is "about". Null without a place.</summary>
    public bool? Exact { get; init; }
}

/// <param name="Version">The stored goals as this view shows them; a change posts it back.</param>
/// <param name="Open">True from 10 flights on one type, or 20 completed flights in all.</param>
/// <param name="Choices">The goals on offer: one of the place on the runway only once a flight can be judged for it.</param>
public sealed record CoachingView(
    string Version, bool Open, IReadOnlyList<GoalView> Goals, IReadOnlyList<string> Choices, IReadOnlyList<BandView> Bands,
    IReadOnlyList<MutedView> Muted)
{
    /// <summary>Flights still to be read or worked out that wayPoint's own pick of a goal has to look at: until it is 0 it names none.</summary>
    public int Waiting { get; init; }
    /// <summary>How often each goal on offer was missed in the last 20 flights on the type flown last, or of all types while that one has under 10. Empty until the goals open.</summary>
    public IReadOnlyList<GoalMisses> Missed { get; init; } = [];
}
/// <param name="Misses">Null: one of these flights is still to come.</param>
public sealed record GoalMisses(string Id, double? From, double? To, string? Type, MissView? Misses)
{
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}
/// <param name="Met">Null: it can't be judged.</param>
public sealed record GoalFlight(string Id, bool? Met);
/// <param name="Chosen">False for wayPoint's own pick.</param>
/// <param name="Type">The type whose flights are counted. Null: all flights.</param>
/// <param name="Last">The last five flights it can be judged on, oldest first.</param>
/// <param name="Unjudged">The flights passed over to find them, which can't be judged.</param>
public sealed record GoalView(
    string Id, bool Chosen, string? Type, double? From, double? To, IReadOnlyList<bool> Last, int Met, int Unjudged, NoteView? Try)
{
    /// <summary>A flight that belongs to the last five is still to come, so none is counted.</summary>
    public bool Waits { get; init; }
    /// <summary>The last 20 flights it is counted over, oldest first. Empty while one of them is still to come.</summary>
    public IReadOnlyList<GoalFlight> Flights { get; init; } = [];
    /// <summary>How often it was missed on those. Null while one of them is still to come.</summary>
    public MissView? Misses { get; init; }
    /// <summary>Its misses since the pilot picked it, and before. Null for wayPoint's own pick.</summary>
    public SinceView? Since { get; init; }
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}
/// <param name="Until">Null: for good.</param>
public sealed record MutedView(string Topic, DateOnly? Until);
