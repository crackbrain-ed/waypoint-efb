namespace WayPoint.Core.Updates;

/// <summary>A version the list has held, and the day it was first seen, in UTC.</summary>
public sealed record SeenVersion(string Version, DateOnly Day);

/// <param name="Version">The newest one.</param>
/// <param name="Seen">The versions seen lately, newest last.</param>
public sealed record ListedApp(string Version, IReadOnlyList<SeenVersion> Seen);

/// <summary>The list of the apps' newest versions, by the app's id.</summary>
/// <param name="Made">The day it was made, in UTC.</param>
public sealed record AppVersionList(DateOnly Made, IReadOnlyDictionary<string, ListedApp> Apps);

public static class AppVersions
{
    /// <summary>A newer version is told this many days after a version higher than the pilot's was first seen.</summary>
    public const int WaitDays = 3;
    /// <summary>A list older than this says nothing.</summary>
    public const int OldAfterDays = 14;
}
