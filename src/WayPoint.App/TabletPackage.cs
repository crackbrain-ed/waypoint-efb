using System.ComponentModel;
using System.Text.Json;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>Where wayPoint's packages for the sim's tablet and toolbar stand.</summary>
public enum TabletState
{
    /// <summary>Not in the Community folder.</summary>
    Off,
    /// <summary>MSFS runs, or nothing says whether it does: nothing is written or removed until it is closed.</summary>
    Waits,
    /// <summary>In place: MSFS shows it after its next start.</summary>
    Added,
    /// <summary>No Community folder is known: the pilot chooses it.</summary>
    NotFound,
    /// <summary>A folder of that name that is not wayPoint's: it is left alone.</summary>
    Foreign,
    /// <summary>Windows did not let wayPoint write or remove; the next try starts anew.</summary>
    Failed,
    /// <summary>Removed, but for files in that folder that are not wayPoint's.</summary>
    SomeLeft,
    /// <summary>This build holds no whole package.</summary>
    LeftOut,
}

/// <param name="Reason">Windows' own words, without a path; only with <see cref="TabletState.Failed"/>.</param>
/// <param name="Folder">The package folder's name; only with <see cref="TabletState.Foreign"/> and <see cref="TabletState.SomeLeft"/>.</param>
public sealed record TabletStatus(TabletState State, string? Reason = null, string? Folder = null);

/// <summary>One package: its folder in Community, its files, and the names it had in earlier shapes. Names are written with "/".</summary>
public sealed record PackageFiles(string Folder, IReadOnlyList<string> Files, IReadOnlyList<string> Earlier)
{
    public const string Manifest = "manifest.json";

    /// <summary>All names of all shapes, the manifest last: a folder without it is no longer known as wayPoint's.</summary>
    internal IReadOnlyList<string> Every { get; } = [.. Files.Concat(Earlier).Where(f => f != Manifest).Distinct(StringComparer.OrdinalIgnoreCase), Manifest];

    /// <summary>The list compiled into the program, from <c>tablet/package-files.json</c>.</summary>
    public static IReadOnlyList<PackageFiles> Shipped { get; } = Read();

    private sealed record Document(IReadOnlyList<PackageFiles> Packages);

    private static IReadOnlyList<PackageFiles> Read()
    {
        using var stream = typeof(PackageFiles).Assembly.GetManifestResourceStream("package-files.json")!;
        return JsonSerializer.Deserialize<Document>(stream, JsonSerializerOptions.Web)!.Packages;
    }
}

/// <summary>The calls a test stands in for, to let one fail.</summary>
/// <param name="Move">Gives a file or a folder another place on the same drive, in one step.</param>
/// <param name="After">Told after each single step that changed something, deletes and new folders too.</param>
internal sealed record PackageCalls(Action<string, string> Copy, Action<string, string> Move, Action? After = null);

/// <summary>
/// Puts wayPoint's own packages into the sim's Community folder, replaces an older one and takes them out again. It writes
/// and removes only the names of the compiled list, only in folders whose manifest names wayPoint, and only while MSFS is
/// known to be closed. A link is never followed.
/// </summary>
public sealed class TabletPackage : ITabletPackage
{
    /// <summary>Beside the program: the built packages, each in a folder of its own name.</summary>
    public const string SourceFolder = "tablet-package";
    /// <summary>Beside Community, so on the same drive: new packages are made ready in it, and an older one waits there until the new one stands.</summary>
    internal const string WorkFolder = "waypoint-efb-tablet-work";
    /// <summary>Endings of wayPoint's own while it works without that folder. A manifest on its way in has the third until it is whole.</summary>
    private const string Fresh = ".waypoint-new", Aside = ".waypoint-old", Part = ".waypoint-part";

    private readonly string _source;
    private readonly Func<string?> _chosen, _config;
    private readonly Func<bool?> _running;
    private readonly Action<string>? _log;
    private readonly IReadOnlyList<PackageFiles> _packages;
    private readonly PackageCalls _calls;
    private readonly Lock _gate = new();
    private TabletState _said = TabletState.Off;

    /// <param name="source">The folder of the built packages; it need not be there.</param>
    /// <param name="chosen">The Community folder the pilot chose, or null: then the sim's own config names it.</param>
    /// <param name="config">The sim's <c>UserCfg.opt</c>, or null when no sim was found.</param>
    /// <param name="running">Whether MSFS runs; null is "can't tell".</param>
    public TabletPackage(SimSourceKind sim, string source, Func<string?> chosen, Func<string?> config, Func<bool?> running, Action<string>? log = null)
        : this(sim, source, chosen, config, running, log, PackageFiles.Shipped, null) { }

    internal TabletPackage(SimSourceKind sim, string source, Func<string?> chosen, Func<string?> config, Func<bool?> running, Action<string>? log,
        IReadOnlyList<PackageFiles> packages, PackageCalls? calls)
    {
        if (sim != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may write into the sim's Community folder.");
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(running);
        (_source, _chosen, _config, _running, _log, _packages) = (source, chosen, config, running, log, packages);
        _calls = calls ?? new((from, to) => File.Copy(from, to), Directory.Move);
    }

    /// <summary>Whether the pilot's choice is a Community folder: a real one, there, and of that name.</summary>
    public static bool IsCommunity(string path) => Chosen(path) is not null;

    /// <summary>How it stands, only looked at: for the card before any press. Added says no more than that something of wayPoint's is
    /// there: also when only one of the packages is, an older version, or a try that was broken off. Once the pilot has added it,
    /// the answer of <see cref="Apply"/> is the one to show.</summary>
    public TabletStatus Look()
    {
        lock (_gate)
            return Guarded(false, () =>
            {
                if (Community() is not { } community) return new(TabletState.NotFound);
                if (Foreign(community, _packages) is { } foreign) return foreign;
                if (_packages.Any(p => Stands(community, p) == Place.Own)) return new(TabletState.Added);
                return new(Built() is null ? TabletState.LeftOut : TabletState.Off);
            });
    }

    /// <summary>Puts the packages in, or a newer one in the older one's place (true), or takes them out (false). Safe to call again
    /// at any time: with nothing to do nothing is written.</summary>
    public TabletStatus Apply(bool on)
    {
        lock (_gate)
        {
            var status = Guarded(true, () => Community() is { } community ? on ? Put(community) : Take(community) : new(TabletState.NotFound));
            if (status.State != _said && status.State != TabletState.Failed) _log?.Invoke($"wayPoint's package for the sim's tablet: {status.State}.");
            _said = status.State;
            return status;
        }
    }

    private TabletStatus Guarded(bool said, Func<TabletStatus> work)
    {
        try { return work(); }
        catch (Exception e) when (FromWindows(e))
        {
            if (said && _said != TabletState.Failed) _log?.Invoke($"wayPoint's package for the sim's tablet could not be read, written or removed: {e.GetType().Name}");
            return new(TabletState.Failed, Reason(e));
        }
    }

    private static bool FromWindows(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    /// <summary>The exception's own text names the path, and with it the Windows user: the error's number gives the words alone.</summary>
    private static string Reason(Exception e) =>
        (e.HResult >> 16 & 0x1FFF) == 7 ? new Win32Exception(e.HResult & 0xFFFF).Message : "a file could not be written whole";

    // ---- Where

    private string? Community()
    {
        if (_chosen() is { } chosen) return Chosen(chosen);
        try
        {
            if (_config() is not { } config || !File.Exists(config) || SimUserConfig.PackagesPath(config) is not { } root) return null;
            var folder = Path.Combine(root, "Community");
            // The sim's own Community folder may be a link to another drive: all is done at its end, never through the link.
            if (Kind(folder) is { } kind && kind.HasFlag(FileAttributes.ReparsePoint)) folder = Directory.ResolveLinkTarget(folder, true)?.FullName;
            return folder is not null && RealFolder(folder) ? folder : null;
        }
        catch (Exception e) when (FromWindows(e)) { return null; }
    }

    private static string? Chosen(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) return null;
            var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return string.Equals(Path.GetFileName(folder), "Community", StringComparison.OrdinalIgnoreCase) && RealFolder(folder) ? folder : null;
        }
        catch (Exception e) when (FromWindows(e) || e is ArgumentException or NotSupportedException) { return null; }
    }

    /// <summary>What is at the path itself, a link not followed; null for nothing.</summary>
    private static FileAttributes? Kind(string path)
    {
        try { return File.GetAttributes(path); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    private static bool RealFolder(string path) => Kind(path) is { } kind && IsRealFolder(kind);
    private static bool IsRealFolder(FileAttributes kind) => kind.HasFlag(FileAttributes.Directory) && !kind.HasFlag(FileAttributes.ReparsePoint);

    private static string In(string folder, string name) => Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar));

    // ---- Whose

    /// <summary>Vacant: a real folder of the name without a manifest and without any name of the list. Nothing in it could be overwritten.</summary>
    private enum Place { None, Vacant, Own, Foreign }

    private static Place Stands(string community, PackageFiles package) => Whose(Path.Combine(community, package.Folder), package);

    private static Place Whose(string folder, PackageFiles package)
    {
        if (Kind(folder) is null) return Place.None;
        if (!Plain(folder, package)) return Place.Foreign;
        // Without the folder beside Community a try that was broken off may have left the manifest under another of its names.
        var manifests = File.Exists(Path.Combine(folder, PackageFiles.Manifest)) ? new[] { "" } : [Aside, Fresh];
        if (manifests.Any(ending => Manifest(folder, ending) is { Creator: "wayPoint" })) return Place.Own;
        if (Any(folder, package, ["", Fresh, Aside])) return Place.Foreign;
        // This ending is nobody else's: the very first file was being written.
        return File.Exists(Path.Combine(folder, PackageFiles.Manifest + Part)) ? Place.Own : Place.Vacant;
    }

    private static bool Any(string folder, PackageFiles package, IReadOnlyList<string> endings) =>
        package.Every.Any(name => endings.Any(ending => File.Exists(In(folder, name) + ending)));

    /// <summary>Nothing but wayPoint's own folders, all empty: what a Remove that was broken off at its end leaves.</summary>
    private static bool Bare(string folder, PackageFiles package) => Whose(folder, package) == Place.Vacant
        && Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).All(e =>
            package.Every.SelectMany(Parents).Contains(Path.GetRelativePath(folder, e).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase));

    /// <summary>The folder is a real one, and so is each folder and file under the names of the list, as far as it is there:
    /// no name of ours leads anywhere else.</summary>
    private static bool Plain(string folder, PackageFiles package)
    {
        if (!RealFolder(folder)) return false;
        foreach (var name in package.Every)
        {
            var (at, parts) = (folder, name.Split('/'));
            for (var i = 0; i < parts.Length; i++)
            {
                at = Path.Combine(at, parts[i]);
                if (Kind(at) is not { } kind) break;
                if (kind.HasFlag(FileAttributes.ReparsePoint) || kind.HasFlag(FileAttributes.Directory) != i < parts.Length - 1) return false;
            }
        }
        return true;
    }

    private static TabletStatus? Foreign(string community, IEnumerable<PackageFiles> packages) =>
        packages.FirstOrDefault(p => Stands(community, p) == Place.Foreign) is { } package ? new(TabletState.Foreign, Folder: package.Folder) : null;

    private static (string? Creator, string? Version)? Manifest(string folder, string ending = "")
    {
        var file = new FileInfo(Path.Combine(folder, PackageFiles.Manifest + ending));
        if (!file.Exists || file.Length > 1_000_000) return null;
        try
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            if (json.RootElement.ValueKind != JsonValueKind.Object) return null;
            string? Text(string name) => json.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            return (Text("creator"), Text("package_version"));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>The packages this build holds; null when it holds none, or one of them not whole.</summary>
    private IReadOnlyList<PackageFiles>? Built()
    {
        var built = _packages.Where(p => Directory.Exists(Path.Combine(_source, p.Folder))).ToList();
        return built.Count > 0 && built.All(p => p.Files.All(f => File.Exists(In(Path.Combine(_source, p.Folder), f)))
            && Manifest(Path.Combine(_source, p.Folder)) is { Creator: "wayPoint", Version: not null }) ? built : null;
    }

    /// <summary>The same version, with every file there in its size.</summary>
    private bool Whole(string community, PackageFiles package)
    {
        var (source, target) = (Path.Combine(_source, package.Folder), Path.Combine(community, package.Folder));
        return RealFolder(target) && Manifest(target)?.Version == Manifest(source)?.Version
            && package.Files.All(f => new FileInfo(In(target, f)) is { Exists: true } there && there.Length == new FileInfo(In(source, f)).Length);
    }

    // ---- In

    private TabletStatus Put(string community)
    {
        if (Built() is not { } built) return new(TabletState.LeftOut);
        if (Foreign(community, built) is { } foreign) return foreign;
        var work = Path.GetDirectoryName(community) is { } beside ? Path.Combine(beside, WorkFolder) : null;
        List<PackageFiles> Due() => built.Where(p => !Whole(community, p)).ToList();
        var due = Due();
        var loose = built.Any(p => Any(Path.Combine(community, p.Folder), p, [Fresh, Aside, Part]));
        if (due.Count == 0 && !loose && !Left(work)) return new(TabletState.Added);
        if (_running() != false) return new(due.Count == 0 ? TabletState.Added : TabletState.Waits);
        try
        {
            Mend(community, work);
            due = Due();
            if (due.Count > 0 && !(Ready(work, due) ? Swap(community, work!, due) : due.All(p => Direct(community, p)))) return new(TabletState.Waits);
        }
        finally { Tidy(work); }
        return new(TabletState.Added);
    }

    /// <summary>The manifest first: from then on the folder is known as wayPoint's.</summary>
    private void CopyWhole(PackageFiles package, string folder, string ending = "")
    {
        foreach (var name in package.Files.OrderBy(f => f != PackageFiles.Manifest))
        {
            var (from, to) = (In(Path.Combine(_source, package.Folder), name), In(folder, name) + ending);
            // A manifest cut short names nobody, so this one gets its known name only when it is whole.
            var part = ending.Length > 0 && name == PackageFiles.Manifest ? In(folder, name) + Part : to;
            Make(Path.GetDirectoryName(to)!);
            _calls.Copy(from, part);
            _calls.After?.Invoke();
            if (new FileInfo(part).Length != new FileInfo(from).Length) throw new IOException("A file was not copied whole.");
            // A file that may not be changed could not be removed later.
            File.SetAttributes(part, FileAttributes.Normal);
            if (part != to) Move(part, to);
        }
    }

    private void Move(string from, string to) { _calls.Move(from, to); _calls.After?.Invoke(); }

    private void Make(string folder)
    {
        if (Directory.Exists(folder)) return;
        Directory.CreateDirectory(folder);
        _calls.After?.Invoke();
    }

    private void Delete(string file)
    {
        if (!File.Exists(file)) return;
        if (File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(file, FileAttributes.Normal);
        File.Delete(file);
        _calls.After?.Invoke();
    }

    private void DeleteEmpty(string folder)
    {
        if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any()) return;
        Directory.Delete(folder);
        _calls.After?.Invoke();
    }

    /// <summary>All made ready beside Community, then each in its place in one step. False when MSFS was started meanwhile.</summary>
    private bool Swap(string community, string work, IReadOnlyList<PackageFiles> due)
    {
        foreach (var package in due) CopyWhole(package, Path.Combine(work, "new", package.Folder));
        foreach (var package in due)
        {
            if (_running() != false) return false;
            var (target, old) = (Path.Combine(community, package.Folder), Path.Combine(work, "old", package.Folder));
            // Someone else's folder that came while the files were made ready: the next look says so.
            if (Stands(community, package) == Place.Foreign) throw new IOException("The folder is no longer wayPoint's.");
            var replaces = Kind(target) is not null;
            if (replaces) Move(target, old);
            try { Move(Path.Combine(work, "new", package.Folder), target); }
            catch
            {
                if (replaces) Move(old, target);
                throw;
            }
            if (replaces) Settle(old, target, package);
        }
        return true;
    }

    /// <summary>Without a folder beside Community: the files go in under other names first, then the old ones are set aside, then the new
    /// ones take their names, the manifest last each time. What breaks it off, <see cref="Repair"/> puts right. False when MSFS was
    /// started meanwhile.</summary>
    private bool Direct(string community, PackageFiles package)
    {
        var target = Path.Combine(community, package.Folder);
        var there = Kind(target) is not null;
        // Nothing of an earlier try may be mixed up with this one.
        Clear(target, package, [Part, Fresh, Aside]);
        void Back()
        {
            Repair(target, package);
            if (!there) Clear(target, package, []);
        }
        try
        {
            CopyWhole(package, target, Fresh);
            if (_running() != false) { Back(); return false; }
            foreach (var name in package.Every.Where(n => File.Exists(In(target, n)))) Move(In(target, name), In(target, name) + Aside);
            foreach (var name in package.Every.Where(package.Files.Contains)) Move(In(target, name) + Fresh, In(target, name));
        }
        catch { Back(); throw; }
        try { Clear(target, package, [Aside]); }
        catch (Exception e) when (FromWindows(e)) { NotCleared(e); }
        return true;
    }

    /// <summary>
    /// Puts right what a broken-off <see cref="Direct"/> left; it may itself be broken off at any step and called again.
    /// The manifest tells how far it came. Under its own name and set aside: the new package stands, the old one goes. Only set
    /// aside: what has its own name is new and goes, and the old files get their names back, the manifest first. Only under its
    /// own name: the old files set aside so far get their names back. Neither: it was new here, and all of it goes.
    /// </summary>
    private void Repair(string folder, PackageFiles package)
    {
        if (Whose(folder, package) != Place.Own || !Any(folder, package, [Fresh, Aside, Part])) return;
        var manifest = Path.Combine(folder, PackageFiles.Manifest);
        var (stands, aside) = (File.Exists(manifest), File.Exists(manifest + Aside));
        if (stands && aside)
        {
            try { Clear(folder, package, [Part, Fresh, Aside]); }
            catch (Exception e) when (FromWindows(e)) { NotCleared(e); }
            return;
        }
        if (!stands) Clear(folder, package, [""]);
        if (!stands && !aside) { Clear(folder, package, [Fresh, Part]); return; }
        foreach (var name in package.Every.Reverse().Where(n => File.Exists(In(folder, n) + Aside))) Move(In(folder, name) + Aside, In(folder, name));
        Clear(folder, package, [Part, Fresh]);
    }

    // ---- Out

    private TabletStatus Take(string community)
    {
        var foreign = Foreign(community, _packages) ?? new(TabletState.Off);
        var work = Path.GetDirectoryName(community) is { } beside ? Path.Combine(beside, WorkFolder) : null;
        List<PackageFiles> Own() => _packages.Where(p => Stands(community, p) == Place.Own).ToList();
        List<PackageFiles> Empty() => _packages.Where(p => Bare(Path.Combine(community, p.Folder), p)).ToList();
        var waits = Own().Count > 0 ? new(TabletState.Waits) : foreign;
        if (Own().Count == 0 && Empty().Count == 0 && !Left(work)) return foreign;
        if (_running() != false) return waits;
        string? left = null;
        try
        {
            Mend(community, work);
            foreach (var package in Own())
            {
                if (_running() != false) return new(TabletState.Waits);
                var target = Path.Combine(community, package.Folder);
                Clear(target, package, [Fresh, Aside, ""]);
                if (Kind(target) is not null) left ??= package.Folder;
            }
            foreach (var package in Empty()) Clear(Path.Combine(community, package.Folder), package, []);
        }
        finally { Tidy(work); }
        return left is null ? foreign : new(TabletState.SomeLeft, Folder: left);
    }

    /// <summary>Removes the files of the list, each with these endings, then the list's folders that are empty. Nothing else is
    /// looked at, and no list is read from the folder.</summary>
    private void Clear(string folder, PackageFiles package, IReadOnlyList<string> endings)
    {
        if (!Plain(folder, package)) return;
        foreach (var ending in endings)
            foreach (var name in package.Every)
                Delete(In(folder, name) + ending);
        var folders = package.Every.SelectMany(n => Parents(n)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(n => n.Count(c => c == '/')).Select(n => In(folder, n)).Append(folder);
        foreach (var each in folders) DeleteEmpty(each);
    }

    private static IEnumerable<string> Parents(string name)
    {
        for (var at = name.LastIndexOf('/'); at > 0; at = name.LastIndexOf('/', at - 1)) yield return name[..at];
    }

    // ---- The folder beside Community

    private static bool Left(string? work) => work is not null && RealFolder(work);

    /// <summary>Whether the folder beside Community can be used: made or there, no link, and nothing in the packages' way.</summary>
    private bool Ready(string? work, IReadOnlyList<PackageFiles> due)
    {
        if (work is null) return false;
        try
        {
            foreach (var folder in new[] { work, Path.Combine(work, "new"), Path.Combine(work, "old") })
            {
                if (Kind(folder) is null) Make(folder);
                if (!RealFolder(folder)) return false;
            }
            return due.All(p => Kind(Path.Combine(work, "new", p.Folder)) is null && Kind(Path.Combine(work, "old", p.Folder)) is null);
        }
        catch (Exception e) when (FromWindows(e)) { return false; }
    }

    /// <summary>After a try that was broken off: what has no place back in Community gets it, the pilot's own files in it too; the rest is
    /// cleared.</summary>
    private void Mend(string community, string? work)
    {
        Tidy(work);
        foreach (var package in _packages)
        {
            var target = Path.Combine(community, package.Folder);
            if (Left(work) && RealFolder(Path.Combine(work!, "old")))
            {
                var old = Path.Combine(work!, "old", package.Folder);
                if (Kind(target) is null && Whose(old, package) is Place.Own or Place.Vacant) Move(old, target);
                else Settle(old, target, package);
            }
            Repair(target, package);
        }
        Tidy(work);
    }

    /// <summary>The older package, set aside, once the new one stands: its files go, and what is not wayPoint's goes back to where it was.
    /// The manifest goes first, so that a half-cleared one is never taken for a whole one.</summary>
    private void Settle(string old, string target, PackageFiles package)
    {
        if (!Plain(old, package)) return;
        try
        {
            Delete(Path.Combine(old, PackageFiles.Manifest));
            Clear(old, package, [Fresh, Aside, ""]);
            if (RealFolder(old) && RealFolder(target)) Carry(old, target);
        }
        // The new one stands; the next look tries again.
        catch (Exception e) when (FromWindows(e)) { NotCleared(e); }
    }

    private void Carry(string from, string to)
    {
        foreach (var entry in Directory.GetFileSystemEntries(from))
        {
            var there = Path.Combine(to, Path.GetFileName(entry));
            if (Kind(there) is null) Move(entry, there);
            else if (RealFolder(entry) && RealFolder(there)) Carry(entry, there);
        }
        DeleteEmpty(from);
    }

    /// <summary>What was made ready goes, then the folder beside Community, when it is empty.</summary>
    private void Tidy(string? work)
    {
        if (!Left(work)) return;
        try
        {
            var made = Path.Combine(work!, "new");
            if (RealFolder(made))
                foreach (var package in _packages) Clear(Path.Combine(made, package.Folder), package, [""]);
            foreach (var folder in new[] { made, Path.Combine(work!, "old"), work! })
                if (RealFolder(folder)) DeleteEmpty(folder);
        }
        catch (Exception e) when (FromWindows(e)) { NotCleared(e); }
    }

    private void NotCleared(Exception e) => _log?.Invoke($"Files of wayPoint's older package for the sim's tablet were not cleared yet: {e.GetType().Name}");
}
