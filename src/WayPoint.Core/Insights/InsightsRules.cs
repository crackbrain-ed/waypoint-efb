namespace WayPoint.Core.Insights;

/// <summary>"insights 1": every number of the Insights pages and the goals, in one place.</summary>
public static class InsightsRules
{
    public const string Method = "insights 1";

    /// <summary>Completed flights before a trend is drawn, and the told values it needs.</summary>
    public const int TrendFlights = 5, TrendValues = 2;
    /// <summary>Flights before a goal: on one type, or completed ones in all, whichever comes first.</summary>
    public const int GoalTypeFlights = 10, GoalFlights = 20;
    /// <summary>Misses in the last 20 flights before wayPoint names a goal by itself.</summary>
    public const int GoalMisses = 3;
    /// <summary>The two goals of the place on the runway, in feet, both met at the figure itself. No rule sets them.</summary>
    public const double GoalPointFeet = 2500, GoalCentrelineFeet = 20;
    /// <summary>Told values before the pilot's own range and first against last.</summary>
    public const int RangeValues = 20;
    /// <summary>The newest values before a flight that say what is usual, and the fewest that can.</summary>
    public const int UsualWindow = 20, UsualFrom = 10;
    /// <summary>Values left out of the usual at each end: while there are fewer than the window holds, and with all of it.</summary>
    public const int UsualDrop = 1, UsualDropFull = 2;
    /// <summary>Flights in each of two groups before they are put side by side.</summary>
    public const int GroupFlights = 8;
    /// <summary>
    /// Points of 100 between two shares before the first page says it. This and the numbers of a change are set by one aim:
    /// of 100 pilots who look after each of 100 flights where nothing changed and nothing goes together, about 5 at most
    /// ever read one of these sentences, whether they fly one type or several.
    /// </summary>
    public const int GroupPoints = 46;
    /// <summary>
    /// What the flights have to carry before that sentence: as much as two groups of 10 on one type. On each type it is the
    /// product of its two groups over their sum, so 50 flights beside a single late one carry no more than about 1.
    /// </summary>
    public const double GroupCarries = 5;
    /// <summary>Points between the two plain counts that sentence shows, the same way round. With less nobody would believe it.</summary>
    public const int GroupShown = 25;
    /// <summary>
    /// A change: at least <see cref="ChangedCount"/> of the last values are each beyond <see cref="ChangedBeyond"/> of those
    /// before them, all on the same side.
    /// </summary>
    public const int ChangedLast = 20, ChangedBefore = 40, ChangedFrom = ChangedLast + ChangedBefore, ChangedCount = 16, ChangedBeyond = 30;
    /// <summary>Feet between two middles off the centreline before any sentence rests on them: the places carry no less.</summary>
    public const double CentrelineFeet = 20;
    /// <summary>G between two middles at touchdown before any sentence rests on them.</summary>
    public const double TouchdownG = 0.05;
    /// <summary>
    /// How far two groups of values have to lie apart before their middles are told as different, in spreads of what chance gives:
    /// the ranks of all values are compared, so it needs no guess of how far a pilot's values go up and down. It is set by the aim of
    /// <see cref="GroupPoints"/>, for each question by itself.
    /// </summary>
    public const double GroupSpreads = 3.5;
    /// <summary>Flights an answer counts before it tells a middle or a count. Under it, it is that of the last flight.</summary>
    public const int AnswerFlights = 5;
    /// <summary>An air time is as planned within so many whole minutes.</summary>
    public const double PlanMinutes = 5;
    /// <summary>Evenings of the last 20 before one that the middle of a step needs.</summary>
    public const int StepEvenings = 8;
    /// <summary>Taxis at an airport before one that their middle needs, and that the longest of them needs.</summary>
    public const int TaxiMiddle = 8, TaxiLongest = 2;
    /// <summary>The flights of each kind that can be put beside one, and the most points of a line of its height.</summary>
    public const int BesideFlights = 6, HeightPoints = 120;
    /// <summary>The wind across a landing, kt: with crosswind from the first, without it under the second.</summary>
    public const double CrosswindFrom = 10, CrosswindUnder = 5;
    /// <summary>Night is the sun more than this many degrees under the horizon.</summary>
    public const double NightSunUnder = 6;
    /// <summary>Earlier scored flights before one is called the best.</summary>
    public const int BestNeedsEarlier = 3;
    /// <summary>The rolling medians of a trend: over rates, and over scores and evenings.</summary>
    public const int Window = 10, ShortWindow = 5;
    /// <summary>Flights, approaches and evenings the "last 20" lists hold.</summary>
    public const int Last = 20;
    /// <summary>Approaches drawn on one axis, and the numbers of them a page may ask for: one more than the usual holds is the newest and all of its usual.</summary>
    public const int Approaches = 10;
    public static readonly IReadOnlyList<int> ApproachCounts = [10, 20, UsualWindow + 1, 50];
    /// <summary>Landings with a place before the page of the runway counts them.</summary>
    public const int PlaceLandings = 10;
    /// <summary>Landings the pages of the crosswind and of the night draw.</summary>
    public const int DrawnLandings = 60;
    public const int GoalWindow = 5;
    public const int StreakFrom = 5;
    /// <summary>Flights in the logbook before the run is told.</summary>
    public const int RunFlights = 3;
    /// <summary>Flights in the logbook before there are marks, and the step of its round numbers.</summary>
    public const int MarkFlights = 5, RoundFlights = 50;
    /// <summary>Landings on one type in a year before their middle is told.</summary>
    public const int MiddleLandings = 5;
    public const double PushbackMinutes = 45;
    public const double DescentMinutes = 2;
    /// <summary>Within this of the planned or typed destination a flight ended there.</summary>
    public const double ArrivedNm = 10;
    /// <summary>A plan whose off blocks is farther than this from the flight's own is of another day.</summary>
    public const double SamePlanHours = 12;
    /// <summary>Landings at an airport before its runways are counted, and before the taxi in and the stable ones are.</summary>
    public const int RunwayLandings = 2, AirportLandings = 3;
    /// <summary>How much of a stretch told to be rough has to be flown before "did not come" is said. First value.</summary>
    public const double RoughFlownShare = 0.8;
    /// <summary>A direct is on the planned route while no point of the plan it leaves out lies farther than this from it. First value.</summary>
    public const double DirectLeavesOutNm = 60;
    /// <summary>How many of the plan's points with a wind have to be passed before its wind is set beside the one met. First value.</summary>
    public const double WindPassedShare = 0.8;
    /// <summary>The newest flights a set may be cut to, and the most signs it may be written in.</summary>
    public static readonly IReadOnlyList<int> SetLasts = [Last, 50];
    public const int SetLength = 400;
    /// <summary>Flights in the range before they are split, and the airports that stand by their names then.</summary>
    public const int SplitFlights = 10, SplitAirports = 5;
    /// <summary>The most rows the minutes of a flight have. A longer one has one every few minutes, and its moments.</summary>
    public const int MomentRows = 1000;
    /// <summary>A Start from this hour on is one of the evening, and a flight this long in the air is a long one.</summary>
    public const int EveningHour = 18, LongAirMinutes = 120;
    public const int CaughtDays = 30;
    public const int MuteDays = 30;
}
