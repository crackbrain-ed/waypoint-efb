namespace WayPoint.Core.Apps;

/// <summary>The file a version stands in, as it was found.</summary>
/// <param name="Path">It can hold the Windows user name, so it is never put in a view, a snapshot or a log.</param>
/// <param name="Changed">When it was last written, in UTC.</param>
public sealed record AppVersionFile(string Path, long Size, DateTime Changed)
{
    /// <summary>No path, so that no line of text ever carries it.</summary>
    public override string ToString() => nameof(AppVersionFile);
}

/// <summary>Read-only: the version that stands in a file of an app. Nothing is started to learn it.</summary>
public interface IAppVersions
{
    /// <summary>The file to read, without reading it; null when it is not there or is none that may be read.</summary>
    /// <param name="way">Null for an app of no table: the program's own file version, for showing only.</param>
    /// <param name="program">The full path of the app's program.</param>
    AppVersionFile? Find(AppVersionWay? way, string program);

    /// <summary>The text that stands there, or null when there is none. Throws an <see cref="IOException"/> when it can't be read now.</summary>
    string? Read(AppVersionWay? way, AppVersionFile file);
}

/// <summary>An app on this PC and where its program is.</summary>
/// <param name="Known">Null for one the pilot added that wayPoint does not know.</param>
public sealed record AppPlace(string Id, string Program, KnownApp? Known)
{
    public override string ToString() => Id;
}

/// <summary>The apps on this PC, as the last scan and the settings have them.</summary>
public interface IInstalledApps
{
    bool Scanned { get; }
    /// <summary>Joins a scan under way.</summary>
    Task ScanAsync();
    IReadOnlyList<AppPlace> Places();
    /// <summary>Whether the file of a program is there. One look at the drive.</summary>
    bool IsThere(string program);
    /// <summary>The uninstall list, as the last scan read it.</summary>
    IReadOnlyList<AppRecord> Records { get; }
    /// <summary>There was a scan, or the pilot added an app, took one away or approved another file of one.</summary>
    event Action? Looked;
}
