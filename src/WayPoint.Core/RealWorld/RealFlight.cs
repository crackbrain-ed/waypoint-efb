namespace WayPoint.Core.RealWorld;

/// <summary>The source's own count of the pilot's credits, and when it was read.</summary>
public sealed record CreditUsage(int? CreditsLast30Days, DateTimeOffset ReadAt);

/// <summary>NotInUse: nothing was asked, as the source's plugin is not working.</summary>
public enum RealReason { BadKey, NoCredits, RateLimited, Timeout, Unreachable, BadAnswer, NoKey, Ceiling, DailyLimit, StoreUnavailable, SettingsUnread, NotInUse }

public abstract record RealRead<T>
{
    private RealRead() { }

    public sealed record Got(T Value, DateTimeOffset ReceivedAt) : RealRead<T>;

    /// <param name="Held">With RateLimited: whose limit it is, and from when the source is asked again.</param>
    public sealed record NoAnswer(RealReason Why, TimeSpan? RetryAfter = null, Outside.OutsideHold? Held = null) : RealRead<T>;
}

/// <summary>One line of words about how the flight differed from the real one.</summary>
/// <param name="Topic">airTime, distance, runway, climb or descent.</param>
public sealed record ComparisonLine(string Topic, string Words);

/// <summary>The words only. No time of day, registration, runway field, id or position is in it.</summary>
public sealed record RealComparisonRecord(IReadOnlyList<ComparisonLine> Lines, DateTimeOffset MadeAt);
