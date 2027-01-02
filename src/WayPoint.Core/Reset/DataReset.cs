using System.IO.Compression;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Reset;

/// <summary>Reset settings: back to the first start, the logbook kept. Erase everything: the logbook and the logs too.</summary>
public enum ResetKind { Settings, Everything }

/// <summary>What a reset takes away and what it keeps, in the words the confirm sheet uses.</summary>
public sealed record ResetOutline(ResetKind Kind, IReadOnlyList<string> Goes, IReadOnlyList<string> Stays, IReadOnlyList<string> Untouched);

/// <summary>What was taken away; a part that could not be removed is named, and the rest still goes.</summary>
public sealed record ResetDone(ResetKind Kind, IReadOnlyList<string> Removed, IReadOnlyList<string> Failed)
{
    /// <summary>The plugins whose declaration can't be read, by name where it is known: their files stayed.</summary>
    public IReadOnlyList<string> Unread { get; init; } = [];

    /// <summary>Files that stayed and may be a key or a setting of one of those.</summary>
    public IReadOnlyList<string> Left { get; init; } = [];
}

/// <summary>
/// wayPoint's reset of its own data folder. Nothing outside it is touched: not the sim, the tools, their files, the client's
/// plugin, nor anything at the airline, the plan source or the network. A reset asked from the page is done at the next start, before any
/// store or window holds a file.
/// </summary>
public interface IDataReset
{
    ResetOutline Outline(ResetKind kind);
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

/// <param name="builtIn">The plugins this wayPoint was built with. Only what they declare counts, so the files of one that is refused go too.</param>
public class FolderReset(string folder, IEnumerable<Func<IPlugin>> builtIn) : IDataReset
{
    public const string Marker = "reset.pending";

    /// <summary>wayPoint's own files and folders of the setup: settings, flows, switches, wallpapers, PIN, phones, the plugins' secrets, window sign-ins.</summary>
    private static readonly string[] Own =
    [
        "settings.json", "settings.unreadable.json", "pin.dat", "devices.dat", "window.json", "wallpapers", SecretSlots.Folder, "window-profile", "app-profile",
        Booking.JumpseatPressFile.FileName, Apps.VersionAnswers.FileName, Apps.AppProjects.FileName,
    ];

    private (IReadOnlyList<PluginManifest> Read, IReadOnlyList<string> Unread)? _declared;
    private IReadOnlyList<PluginManifest> Declared => (_declared ??= PluginRegistry.DeclarationsOf(builtIn)).Read;
    private IReadOnlyList<string> Unread => (_declared ??= PluginRegistry.DeclarationsOf(builtIn)).Unread;

    /// <summary>All of the setup: wayPoint's own, and the files that each plugin declares or has its secret in.</summary>
    public IReadOnlyList<string> SettingsParts =>
        [.. Own.Concat(Declared.SelectMany(m => (m.SetupFiles ?? []).Where(f => ManifestCheck.IsSetupFile(m.Id, f)).Append(SecretSlots.FileBeside(m)).OfType<string>())).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>wayPoint's own files that are called as a plugin's might be, so no plugin may declare one. All but the pilot's answers and projects stay with the logbook. Windows tells no letter case apart.</summary>
    internal static bool IsKept(string file) => file.Equals(Outside.OutsideCalls.FileName, StringComparison.OrdinalIgnoreCase) || file.Equals(Booking.BookingPressFile.FileName, StringComparison.OrdinalIgnoreCase) || file.Equals(Booking.DispatchPressFile.FileName, StringComparison.OrdinalIgnoreCase)
        || file.Equals(Updates.AppVersionsFile.FileName, StringComparison.OrdinalIgnoreCase) || file.Equals(Apps.VersionAnswers.FileName, StringComparison.OrdinalIgnoreCase)
        || file.Equals(Apps.AppProjects.FileName, StringComparison.OrdinalIgnoreCase)
        || file.EndsWith(EventsEnd, StringComparison.OrdinalIgnoreCase);

    /// <summary>What a network's public events are kept in, behind its id.</summary>
    public const string EventsEnd = "-events.json";

    /// <summary>The browser data of wayPoint's windows: never in a copy, which may leave the PC.</summary>
    private static readonly string[] BrowserData = ["window-profile", "app-profile"];

    /// <summary>The backups stay on this PC, and the zip holds the logbook itself.</summary>
    private static readonly string[] NotInACopy = [.. BrowserData, ReplayFolder, Recording.StoreBackup.FolderName];

    /// <summary>The example flights' own folder, beside the real one: another wayPoint's, never erased from here.</summary>
    private const string ReplayFolder = "replay";

    private static string Listed(IEnumerable<string> names) => names.ToList() is var all && all.Count > 1 ? $"{string.Join(", ", all.SkipLast(1))} and {all[^1]}" : string.Concat(all);

    /// <summary>A line about the plugins; none when it is about none of them.</summary>
    private static IEnumerable<string> Line(IEnumerable<string> names, Func<string, string> says) => Listed(names) is { Length: > 0 } all ? [says(all)] : [];

    /// <summary>What the pilot saved for a plugin, by its kind: "Example ID", "Example site".</summary>
    private static string? Saved(PluginManifest m, PluginSetting s) => s.Kind switch
    {
        SettingKind.Secret => $"{m.Name} key",
        SettingKind.Account => $"{m.Name} {(s.Shapes.Any(x => x.Kind == ShapeKind.Address) ? "site" : "ID")}",
        _ => null,
    };

    /// <summary>The site the sign-in's window shows, as the plugin calls it.</summary>
    private static string Window(PluginManifest m, PluginSignIn s) =>
        m.Sites.FirstOrDefault(x => s.Host is { } host ? x.Use == SiteUse.Pages && x.Hosts.Contains(host) : x.Use == SiteUse.PilotsPages)?.Name ?? m.Name;

    public ResetOutline Outline(ResetKind kind)
    {
        // One that is refused is named too, where its name can be shown: what the pilot saved for it goes with the rest.
        var named = Declared.Where(m => ManifestCheck.IsName(m.Name) && m is { Settings: not null, SetupFiles: not null, Sites: not null, Capabilities: not null }).ToList();
        string[] settings =
        [
            "Your settings, the app list, flows and switches",
            "Wallpaper choices and notification switches",
            .. Line(named.Where(m => m.SetupFiles.Any(f => f.EndsWith(Aircraft.ProfileShelf.FileEnd, StringComparison.Ordinal))).Select(m => m.Name), of => $"The {of} profiles you chose for your aircraft"),
            .. Line(named.SelectMany(m => m.Settings.Select(s => Saved(m, s))).OfType<string>(), all => $"The {all}"),
            "The phone PIN and the signed-in phones",
            .. Line(named.Where(m => m.SignIn is not null).Select(m => Window(m, m.SignIn!)), of => $"The sign-ins of wayPoint's own {of} windows"),
        ];
        string[] book = ["The logbook and its backups, recorded flights and debriefs", "The stored plan copies, the remembered aircraft and the logs"];
        string[] untouched =
        [
            "The sim, your apps and their files",
            .. named.Where(m => m.File is not null).Select(m => $"The {m.Name} plugin: remove it from the {m.Name} line in Flows if you want it gone"),
            .. Line(named.Where(m => m.Capabilities.Any(c => c is Capability.Book or Capability.MakePlan or Capability.File)).Select(m => m.Name), at => $"Bookings and flight plans on {at}: nothing is cancelled"),
        ];
        return kind == ResetKind.Settings
            ? new(kind, settings, [.. book, .. Line(LeftOfUnread(), files => $"Files of a plugin that can't be read now. One may be a saved key: {files}")], untouched)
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

    private IEnumerable<string> Ending(params string[] ends) => !Directory.Exists(folder) ? [] :
        Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>().Where(n => ends.Any(end => n.EndsWith(end, StringComparison.Ordinal))).ToList();

    /// <summary>
    /// While a declaration can't be read nobody knows what is its plugin's: a file that is called as a plugin's may be, and that nobody
    /// else declares, stays and is told.
    /// </summary>
    private IReadOnlyList<string> LeftOfUnread() => Unread.Count == 0 ? []
        : [.. Ending(Aircraft.ProfileShelf.FileEnd, Aircraft.SavedAirframesFile.FileEnd, Booking.AirlineAirportFile.FileEnd, Booking.Lists.AirlineListsFile.FileEnd, SecretSlots.FileEnd).Where(ManifestCheck.MayBeAPluginsFile).Except(SettingsParts, StringComparer.OrdinalIgnoreCase)];

    public ResetDone Run(ResetKind kind)
    {
        var removed = new List<string>();
        var failed = new List<string>();
        if (!Directory.Exists(folder)) return new(kind, removed, failed);
        IEnumerable<string> parts = kind == ResetKind.Settings
            // And what a crash left of the flights kept.
            ? [.. SettingsParts, .. SettingsParts.Where(f => f.EndsWith(Booking.Lists.AirlineListsFile.FileEnd, StringComparison.Ordinal)).Select(f => f + ".tmp")]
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
        return kind == ResetKind.Settings ? new(kind, removed, failed) { Unread = Unread, Left = LeftOfUnread() } : new(kind, removed, failed);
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
