using WayPoint.Core.Updates;

namespace WayPoint.Core.Apps;

public enum VersionAnswer { CantTell, Same, Newer }

/// <param name="Newest">The list's newest version, only with <see cref="VersionAnswer.Newer"/>.</param>
public sealed record VersionVerdict(VersionAnswer Answer, string? Newest = null)
{
    public static VersionVerdict CantTell { get; } = new(VersionAnswer.CantTell);
    public static VersionVerdict Same { get; } = new(VersionAnswer.Same);
}

/// <summary>Compares an installed version with the list, by the app's declared way. Whatever does not fit is "can't tell", never "newer".</summary>
public static class VersionCompare
{
    /// <param name="installed">The text as it was read, nothing taken off.</param>
    /// <param name="today">The PC's date in UTC.</param>
    /// <param name="leftOut">The version the pilot wants to hear nothing of: only a higher one is told.</param>
    public static VersionVerdict Judge(AppVersionWay? way, string? installed, AppVersionList? list, DateOnly today, string? leftOut = null)
    {
        if (way is null || list is null || list.TooOld(today) || !list.Apps.TryGetValue(way.Id, out var app)
            || way.Installed.Numbers(Bare(way, installed)) is not { } own || way.Listed.Numbers(app.Version) is not { } newest) return VersionVerdict.CantTell;
        var order = Compare(own, newest);
        if (order == 0) return VersionVerdict.Same;
        // Ahead of the list: a beta, or a count that began again.
        if (order > 0) return VersionVerdict.CantTell;

        var skipped = way.Listed.Numbers(leftOut);
        var told = app.Seen.Any(s => Days(s.Day, today) >= AppVersions.WaitDays && way.Listed.Numbers(s.Version) is { } seen
            && Compare(seen, own) > 0
            // One above the newest was taken back.
            && Compare(seen, newest) <= 0
            && (skipped is null || Compare(seen, skipped) > 0));
        return told ? new(VersionAnswer.Newer, app.Version) : VersionVerdict.CantTell;
    }

    /// <summary>Below 0 for a day that is still to come.</summary>
    private static int Days(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber;

    /// <summary>The installed text without the prefix and the mark of the build that the app's way takes off.</summary>
    internal static string? Bare(AppVersionWay way, string? installed)
    {
        if (installed is null) return null;
        if (way.Prefix is { } prefix && installed.StartsWith(prefix, StringComparison.Ordinal)) installed = installed[prefix.Length..];
        return way.CutAtPlus && installed.IndexOf('+') is var plus and >= 0 ? installed[..plus] : installed;
    }

    /// <summary>
    /// The installed text as it is shown beside the listed one. Where the parts that count are not simply its front, only they are shown: a pilot
    /// sees the two numbers that were compared. A text that does not fit is shown as it is.
    /// </summary>
    internal static string? Shown(AppVersionWay way, string? installed) => way.Installed.Counted(Bare(way, installed)) ?? Bare(way, installed);

    /// <summary>The app's own version was not read, or is none that its way knows.</summary>
    internal static bool Unread(AppVersionWay way, string? installed) => way.Installed.Numbers(Bare(way, installed)) is null;

    /// <summary>Whether an answer to one listed version holds for another: for the same and a lower one. A text that is no version holds for none.</summary>
    internal static bool Covers(AppVersionWay way, string? answered, string version) =>
        way.Listed.Numbers(answered) is { } one && way.Listed.Numbers(version) is { } two && Compare(one, two) >= 0;

    /// <summary>Below 0 when the first is the lower one. Both fit the pattern.</summary>
    internal static int Order(VersionPattern pattern, string one, string other) => Compare(pattern.Numbers(one)!, pattern.Numbers(other)!);

    private static int Compare(IReadOnlyList<int> one, IReadOnlyList<int> other)
    {
        for (var i = 0; i < Math.Max(one.Count, other.Count); i++)
            if ((i < one.Count ? one[i] : 0).CompareTo(i < other.Count ? other[i] : 0) is not 0 and var order) return order;
        return 0;
    }
}
