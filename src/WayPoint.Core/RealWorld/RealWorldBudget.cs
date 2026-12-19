namespace WayPoint.Core.RealWorld;

public enum Fr24Call { Usage, Light, Full, Track }

/// <summary>What a Flightradar24 call costs in credits (integrations.md 17.3).</summary>
public static class Fr24Costs
{
    /// <summary>Flights asked for in one day's query.</summary>
    public const int Limit = 10;

    /// <summary>The most a call can cost; the check before the call uses it.</summary>
    public static int WorstCase(Fr24Call call) => call switch
    {
        Fr24Call.Usage => 0,
        Fr24Call.Light => Limit * 3,
        Fr24Call.Full => 3,
        _ => 40,
    };

    /// <summary>What an answered call cost. An empty result costs 1.</summary>
    public static int Actual(Fr24Call call, int rows, bool olderThan30Days) => call switch
    {
        Fr24Call.Usage => 0,
        Fr24Call.Light => rows == 0 ? 1 : rows * (olderThan30Days ? 3 : 2),
        Fr24Call.Full => rows == 0 ? 1 : rows * 3,
        _ => 40,
    };
}

public sealed record Refusal(string Why, DateTimeOffset? Until);

/// <summary>The rules for asking: pure, every method takes the time.</summary>
public static class RealWorldBudget
{
    public const int AdsbLolPerDay = 500;

    public static DateTimeOffset Month(DateTimeOffset now)
    {
        var u = now.ToUniversalTime();
        return new DateTimeOffset(u.Year, u.Month, 1, 0, 0, 0, TimeSpan.Zero);
    }

    public static DateTimeOffset Day(DateTimeOffset now) => new(now.UtcDateTime.Date, TimeSpan.Zero);

    public static Refusal? Fr24(int monthUsed, int ceiling, Fr24Call call, DateTimeOffset? heldUntil, DateTimeOffset now)
    {
        if (heldUntil is { } until && now < until) return new("rateLimited", until);
        var worst = Fr24Costs.WorstCase(call);
        return worst > 0 && monthUsed + worst > ceiling ? new("ceiling", null) : null;
    }

    public static Refusal? AdsbLol(int callsToday, DateTimeOffset? heldUntil, DateTimeOffset now)
    {
        if (heldUntil is { } until && now < until) return new("rateLimited", until);
        return callsToday >= AdsbLolPerDay ? new("dailyLimit", Day(now).AddDays(1)) : null;
    }

    public static bool CeilingReached(int monthUsed, int ceiling) =>
        Fr24(monthUsed, ceiling, Fr24Call.Light, null, DateTimeOffset.MinValue) is { Why: "ceiling" };
}
