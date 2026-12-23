using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>Which part of the registry: the pilot's own, or the PC's.</summary>
public enum RegistryRoot { User, Machine }

/// <summary>A key of the registry, always below "SOFTWARE". The core asks whether it is there and nothing else.</summary>
public sealed record RegistryPlace(RegistryRoot Root, string Key);

/// <summary>How a program's entry in Windows' lists of installed programs is known.</summary>
public enum RecordBy
{
    /// <summary>The key of its entry, in the pilot's own list.</summary>
    UserKey,
    /// <summary>The whole name it shows, in the PC's lists.</summary>
    Name,
    /// <summary>What the name it shows begins with, in the PC's lists.</summary>
    NameStart,
}

public sealed record InstallRecord(RecordBy By, string Text);

/// <summary>Where a folder begins. A plugin names one of these and never a path.</summary>
public enum FolderRoot
{
    /// <summary>The pilot's AppData\Roaming.</summary>
    RoamingData,
    /// <summary>The pilot's AppData\Local.</summary>
    LocalData,
    /// <summary>The folder in the program's own <see cref="ProgramAccess.Record"/>.</summary>
    Install,
}

/// <param name="Parts">The folders below the root, one by one. None is the install folder itself.</param>
public sealed record RootedFolder(FolderRoot Root, ImmutableList<string> Parts);

/// <summary>Where a program stands in the suggested start order.</summary>
/// <param name="AfterSim">It is started once the sim is ready, else before it.</param>
/// <param name="Rank">Its place among the declared programs of that side, the lowest first.</param>
public sealed record StartPlace(bool AfterSim, int Rank);

/// <summary>
/// The plugin's own program and where it is on this PC. It is data: the core checks it, does the reading and never writes.
/// It is found by its <see cref="Key"/>, else by its <see cref="Folder"/>, else by its <see cref="Record"/>.
/// </summary>
/// <param name="Process">Its process name, without ".exe". Its program file has the same name.</param>
public sealed record ProgramAccess(string Process)
{
    public RegistryPlace? Key { get; init; }
    public RootedFolder? Folder { get; init; }
    public InstallRecord? Record { get; init; }

    /// <summary>What sentences call it, where that is not the plugin's name.</summary>
    public string? Called { get; init; }

    /// <summary>wayPoint may start it, and this is its suggested place; null when wayPoint never starts it. The core starts its file, with nothing added.</summary>
    public StartPlace? Start { get; init; }

    /// <summary>wayPoint may ask it to close once the sim has gone, the lowest first; null when it never does.</summary>
    public int? Close { get; init; }

    /// <summary>What is said beside it once it is found; null for nothing.</summary>
    public string? Via { get; init; }

    /// <summary>The icon in its record may be the program file; it is tried first.</summary>
    public bool IconIsFile { get; init; }

    /// <summary>The folders its program file may be in, in the order they are tried.</summary>
    public ImmutableList<RootedFolder> Files { get; init; } = [];

    /// <summary>
    /// For <see cref="Capability.FilesRead"/>: the folder the program writes in, such as its logs. The first that is there
    /// counts, else the last.
    /// </summary>
    public ImmutableList<RootedFolder> Reads { get; init; } = [];

    /// <summary>
    /// The folder of <see cref="Reads"/> is read as it stands: also when the program has no record here, and when the pilot has
    /// moved it and left a link in its place. A link below it is still not followed.
    /// </summary>
    public bool ReadsAsItStands { get; init; }

    /// <summary>
    /// It writes a log in the folder of <see cref="Reads"/>, a file a day, named with this, the day in eight digits and ".log".
    /// It is text in UTF-8. The core reads its end; a link in the way is followed, as the pilot may have moved the folder.
    /// </summary>
    public string? DailyLog { get; init; }

    /// <summary>Its files hold one byte a character; else they are UTF-8.</summary>
    public bool ReadsLatin1 { get; init; }
}
