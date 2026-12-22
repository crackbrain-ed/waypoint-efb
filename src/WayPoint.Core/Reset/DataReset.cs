using System.IO.Compression;

namespace WayPoint.Core.Reset;

/// <summary>Reset settings: back to the first start, the logbook kept. Erase everything: the logbook and the logs too.</summary>
public enum ResetKind { Settings, Everything }

/// <summary>What a reset takes away and what it keeps, in the words the confirm sheet uses.</summary>
public sealed record ResetOutline(ResetKind Kind, IReadOnlyList<string> Goes, IReadOnlyList<string> Stays, IReadOnlyList<string> Untouched);

/// <summary>What was taken away; a part that could not be removed is named, and the rest still goes.</summary>
public sealed record ResetDone(ResetKind Kind, IReadOnlyList<string> Removed, IReadOnlyList<string> Failed);

/// <summary>
/// wayPoint's reset of its own data folder. Nothing outside it is touched: not the sim, the tools, their files, the client's
/// plugin, nor anything on vAMSYS, SimBrief or VATSIM. A reset asked from the page is done at the next start, before any
/// store or window holds a file.
/// </summary>
public interface IDataReset
{
    /// <summary>A zip of the data folder, without the windows' browser data and the backups of the logbook, written where the pilot chose.</summary>
    void SaveCopy(string zipPath);
    /// <summary>Marks the reset for the next start.</summary>
    void Ask(ResetKind kind);
    /// <summary>The reset marked for this start, if any.</summary>
    ResetKind? Pending { get; }
    /// <summary>Does the marked reset, and clears the mark.</summary>
    ResetDone? RunPending();
    ResetDone Run(ResetKind kind);
}

public sealed class FolderReset(string folder) : IDataReset
{
    public const string Marker = "reset.pending";

    /// <summary>The files and folders of the setup: settings, flows, switches, wallpapers, accounts, PIN, phones, window sign-ins.</summary>
    public static readonly IReadOnlyList<string> SettingsParts =
    [
        "settings.json", "settings.unreadable.json", "fr24.dat", "pin.dat", "devices.dat", "window.json",
        "wallpapers", Plugins.SecretSlots.Folder, "window-profile", "app-profile", "simbrief-profiles.json", "simbrief-airframes.json", Booking.AirlineAirportFile.FileName,
        Booking.JumpseatPressFile.FileName,
    ];

    /// <summary>The browser data of wayPoint's windows: never in a copy, which may leave the PC.</summary>
    private static readonly string[] BrowserData = ["window-profile", "app-profile"];

    /// <summary>The backups stay on this PC, and the zip holds the logbook itself.</summary>
    private static readonly string[] NotInACopy = [.. BrowserData, ReplayFolder, Recording.StoreBackup.FolderName];

    /// <summary>The example flights' own folder, beside the real one: another wayPoint's, never erased from here.</summary>
    private const string ReplayFolder = "replay";

    public static ResetOutline Outline(ResetKind kind)
    {
        string[] settings =
        [
            "Your settings, the tool and app list, flows and switches",
            "Wallpaper choices and notification switches",
            "The SimBrief profiles you chose for your aircraft",
            "The vAMSYS site, SimBrief ID, VATSIM ID and Flightradar24 key",
            "The phone PIN and the signed-in phones",
            "The sign-ins of wayPoint's own vAMSYS, SimBrief and myVATSIM windows",
        ];
        string[] book = ["The logbook and its backups, recorded flights and debriefs", "The stored plan copies, the remembered aircraft and the logs"];
        string[] untouched =
        [
            "The sim, your tools and their files",
            "The vPilot plugin: remove it from the vPilot line in Flows if you want it gone",
            "Bookings, plans and filings on vAMSYS, SimBrief and VATSIM: nothing is cancelled",
        ];
        return kind == ResetKind.Settings
            ? new(kind, settings, book, untouched)
            : new(kind, [.. settings, .. book, "The aircraft profiles you added"], [], untouched);
    }

    public ResetKind? Pending
    {
        get
        {
            try
            {
                var text = File.ReadAllText(Path.Combine(folder, Marker)).Trim();
                return Enum.TryParse<ResetKind>(text, ignoreCase: true, out var kind) ? kind : ResetKind.Settings;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    public void Ask(ResetKind kind)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, Marker), kind.ToString());
    }

    public ResetDone? RunPending()
    {
        if (Pending is not { } kind) return null;
        var done = Run(kind);
        try { File.Delete(Path.Combine(folder, Marker)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return done;
    }

    /// <summary>What a planner's list and page left here is the setup's, whichever planner it is.</summary>
    private List<string> OfPlanners() => Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>()
        .Where(n => n.EndsWith(Aircraft.ProfileShelf.FileEnd, StringComparison.Ordinal) || n.EndsWith(Aircraft.SavedAirframesFile.FileEnd, StringComparison.Ordinal)).ToList();

    public ResetDone Run(ResetKind kind)
    {
        var removed = new List<string>();
        var failed = new List<string>();
        if (!Directory.Exists(folder)) return new(kind, removed, failed);
        IEnumerable<string> parts = kind == ResetKind.Settings
            ? [.. SettingsParts, .. OfPlanners().Except(SettingsParts, StringComparer.OrdinalIgnoreCase)]
            : Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).OfType<string>()
                .Where(n => !n.Equals(ReplayFolder, StringComparison.OrdinalIgnoreCase) && n != Marker).ToList();
        foreach (var name in parts)
        {
            var path = Path.Combine(folder, name);
            try
            {
                if (IsProfiles(name) && Directory.Exists(path)) RemoveLinks(new(path));
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                else if (File.Exists(path)) File.Delete(path);
                else continue;
                removed.Add(name);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed.Add(name); }
        }
        if (kind == ResetKind.Settings)
        {
            // The remembered aircraft stay with the logbook; the profiles chosen for them are settings.
            try { if (new Aircraft.AircraftMemoryFile(folder, _ => { }).ForgetProfiles()) removed.Add("aircraft.json (profiles)"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed.Add("aircraft.json"); }
        }
        return new(kind, removed, failed);
    }

    /// <summary>
    /// The folder the pilot puts files into by hand is held to what stands in it: no link of it is followed. Any other folder may
    /// have been moved to another disk by a link, and a copy without it would lose flights.
    /// </summary>
    private static bool IsProfiles(string name) => name.Equals(Plugins.OwnProfiles.FolderName, StringComparison.OrdinalIgnoreCase);

    private static bool IsLink(FileSystemInfo at) => at.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>The links in it alone, as links: nothing behind them is touched. One that is a link itself is removed as one by the delete that follows.</summary>
    private static void RemoveLinks(DirectoryInfo at)
    {
        if (IsLink(at)) return;
        foreach (var entry in at.EnumerateFileSystemInfos().ToList())
            if (IsLink(entry)) entry.Delete();
            else if (entry is DirectoryInfo deeper) RemoveLinks(deeper);
    }

    private IEnumerable<string> ToCopy() => Directory.EnumerateFiles(folder).Concat(new DirectoryInfo(folder).EnumerateDirectories().SelectMany(d =>
        !IsProfiles(d.Name) ? Directory.EnumerateFiles(d.FullName, "*", SearchOption.AllDirectories)
        : IsLink(d) ? []
        : Directory.EnumerateFiles(d.FullName, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint })));

    public void SaveCopy(string zipPath)
    {
        var full = Path.GetFullPath(zipPath);
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The copy can't be saved inside the folder it copies.");
        var temp = full + ".part";
        using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
        {
            foreach (var file in ToCopy())
            {
                var relative = Path.GetRelativePath(folder, file);
                var top = relative.Split(Path.DirectorySeparatorChar)[0];
                if (NotInACopy.Contains(top, StringComparer.OrdinalIgnoreCase) || relative == Marker) continue;
                // Read beside wayPoint's own open handles: the flight file and the log are open while it runs.
                using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var entry = zip.CreateEntry(relative.Replace(Path.DirectorySeparatorChar, '/'), CompressionLevel.Optimal).Open();
                source.CopyTo(entry);
            }
        }
        File.Move(temp, full, overwrite: true);
    }

}
