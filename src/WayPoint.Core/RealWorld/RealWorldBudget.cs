namespace WayPoint.Core.RealWorld;

/// <summary>The calls to the source that is asked with the pilot's key.</summary>
public enum KeyedCall { Usage, Light, Full, Track }

/// <summary>What a call with the pilot's key costs in credits (integrations.md 17.3).</summary>
public static class CreditCosts
{
    /// <summary>Flights asked for in one day's query.</summary>
    public const int Limit = 10;

    /// <summary>The most a call can cost; the check before the call uses it.</summary>
    public static int WorstCase(KeyedCall call) => call switch
    {
        KeyedCall.Usage => 0,
        KeyedCall.Light => Limit * 3,
        KeyedCall.Full => 3,
        _ => 40,
    };

    /// <summary>What an answered call cost. An empty result costs 1.</summary>
    public static int Actual(KeyedCall call, int rows, bool olderThan30Days) => call switch
    {
        KeyedCall.Usage => 0,
        KeyedCall.Light => rows == 0 ? 1 : rows * (olderThan30Days ? 3 : 2),
        KeyedCall.Full => rows == 0 ? 1 : rows * 3,
        _ => 40,
    };
}

public sealed record Refusal(string Why, DateTimeOffset? Until);

/// <summary>The rules for asking: pure, every method takes the time.</summary>
public static class RealWorldBudget
{
    /// <summary>Calls to the free source. Its plugin declares the same for its site.</summary>
    public const int FreePerDay = 500;

    public static DateTimeOffset Month(DateTimeOffset now)
    {
        var u = now.ToUniversalTime();
        return new DateTimeOffset(u.Year, u.Month, 1, 0, 0, 0, TimeSpan.Zero);
    }

    public static DateTimeOffset Day(DateTimeOffset now) => new(now.UtcDateTime.Date, TimeSpan.Zero);

    public static Refusal? Keyed(int monthUsed, int ceiling, KeyedCall call, DateTimeOffset? heldUntil, DateTimeOffset now)
    {
        if (heldUntil is { } until && now < until) return new("rateLimited", until);
        var worst = CreditCosts.WorstCase(call);
        return worst > 0 && monthUsed + worst > ceiling ? new("ceiling", null) : null;
    }

    public static Refusal? Free(int callsToday, DateTimeOffset? heldUntil, DateTimeOffset now)
    {
        if (heldUntil is { } until && now < until) return new("rateLimited", until);
        return callsToday >= FreePerDay ? new("dailyLimit", Day(now).AddDays(1)) : null;
    }

    public static bool CeilingReached(int monthUsed, int ceiling) =>
        Keyed(monthUsed, ceiling, KeyedCall.Light, null, DateTimeOffset.MinValue) is { Why: "ceiling" };
}
