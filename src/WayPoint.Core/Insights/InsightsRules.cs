namespace WayPoint.Core.Insights;

/// <summary>"insights 1": every number of the Insights pages and the goals, in one place.</summary>
public static class InsightsRules
{
    public const string Method = "insights 1";

    /// <summary>Completed flights before a trend is drawn, and the told values it needs.</summary>
    public const int TrendFlights = 5, TrendValues = 2;
    /// <summary>Completed flights before a goal.</summary>
    public const int GoalFlights = 20;
    /// <summary>Told values before the pilot's own range and first against last.</summary>
    public const int RangeValues = 20;
    /// <summary>The newest values before a flight that say what is usual, and the fewest that can.</summary>
    public const int UsualWindow = 20, UsualFrom = 10;
    /// <summary>Values left out of the usual at each end: while there are fewer than the window holds, and with all of it.</summary>
    public const int UsualDrop = 1, UsualDropFull = 2;
    /// <summary>Earlier scored flights before one is called the best.</summary>
    public const int BestNeedsEarlier = 3;
    /// <summary>The rolling medians of a trend: over rates, and over scores and evenings.</summary>
    public const int Window = 10, ShortWindow = 5;
    /// <summary>Flights, approaches and evenings the "last 20" lists hold.</summary>
    public const int Last = 20;
    /// <summary>Approaches drawn on one axis.</summary>
    public const int Approaches = 10;
    public const int GoalWindow = 5;
    public const int StreakFrom = 5;
    /// <summary>Flights in the logbook before the run is told.</summary>
    public const int RunFlights = 3;
    public const double PushbackMinutes = 45;
    public const double DescentMinutes = 2;
    /// <summary>Within this of the planned or typed destination a flight ended there.</summary>
    public const double ArrivedNm = 10;
    /// <summary>A plan whose off blocks is farther than this from the flight's own is of another day.</summary>
    public const double SamePlanHours = 12;
    public const int CaughtDays = 30;
    public const int MuteDays = 30;
}
