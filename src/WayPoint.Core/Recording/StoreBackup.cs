using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace WayPoint.Core.Recording;

/// <param name="At">From the name, to the second.</param>
/// <param name="Version">The file's format, from the name.</param>
public sealed record BackupFile(string Name, DateTimeOffset At, int Version);

/// <param name="Flights">How many flights it was found to hold.</param>
public sealed record GoodBackup(BackupFile File, int Flights);

/// <summary>Stopped: a flight began. NoRoom: the disk. NotWhole: the copy did not pass its check. Failed: anything else.</summary>
public enum BackupResult { Made, Stopped, NoRoom, NotWhole, Failed }

/// <summary>
/// NotThere, NoRoom, NotWhole and Failed changed nothing. PutBack: the backup did not open, and the pilot's file is where it
/// was. Stuck: it could not be put back, and stands beside under the name given.
/// </summary>
public enum RestoreResult { Restored, NotThere, NoRoom, NotWhole, Failed, PutBack, Stuck }

/// <param name="Cleared">Copies that were written once more without a source's answers.</param>
/// <param name="Failed">Copies that are as they were, and are to be tried again.</param>
public sealed record ClearedCopies(int Cleared, int Failed, bool Stopped);

/// <summary>
/// The copies of the flight file, in <c>backups</c> beside it: the newest ten, and nothing else. The copy made before a
/// format upgrade stands beside the flight file itself; all this class does to it is to clear it once of what no copy may keep.
/// </summary>
/// <param name="free">The free bytes of the disk a path is on, or null when that can't be told.</param>
/// <param name="temp">Where SQLite builds a file anew.</param>
/// <param name="open">Opens a file put in place, as the program will. A test makes it fail.</param>
/// <param name="rules">What a source's answer is, which no copy holds; without them the strictest rule counts for every source.</param>
public sealed partial class StoreBackup(string store, TimeProvider clock, Func<string, long?>? free = null, Action<string>? log = null,
    Func<string, IFlightStore>? open = null, string? temp = null, RealAnswerRules? rules = null)
{
    /// <summary>
    /// Held while a backup takes the place of the flight file, and while the file is opened: in the middle of a swap the folder
    /// looks as a crash would leave it, and an open then would undo it. The same thread may take it again, as Restore does
    /// when it opens the file it put in place.
    /// </summary>
    internal static readonly object Swapping = new();

    /// <summary>A test looks on here: the journal is moved aside, the file is not replaced yet.</summary>
    public Action? MidSwap { get; init; }

    /// <summary>And here: the copy stands beside, nothing is moved yet.</summary>
    public Action? MidCopy { get; init; }

    public const int Keep = 10;
    public const string FolderName = "backups";
    private const string Stamp = "yyyyMMdd'T'HHmmss'Z'";
    /// <summary>Left free after a copy: the flight file goes on growing.</summary>
    public const long Spare = 100_000_000;
    /// <summary>What SQLite may leave beside a file. One of the damaged file would be read into the copy put in its place.</summary>
    private static readonly string[] Sides = ["-journal", "-wal", "-shm"];

    private readonly string _store = Path.GetFullPath(store);
    private RealAnswerRules Rules { get; } = rules ?? RealAnswerRules.None;
    private readonly Func<string, long?> _free = free ?? FreeSpace;
    // The backup itself is the copy from before a step to a newer format, so that step makes no other: it would write
    // over the one kept from the real upgrade.
    private readonly Func<string, IFlightStore> _open = open ?? (path => FlightStore.Open(path, log, copyFirst: false, rules));

    [GeneratedRegex(@"\Awaypoint-([0-9]{8}T[0-9]{6}Z)-v([0-9]{1,4})\.sqlite\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    /// <summary>Held while a backup is made or an old copy is written once more: a backup made meanwhile would remove the other's file.</summary>
    private readonly object _writing = new();

    public string Folder => Path.Combine(Path.GetDirectoryName(_store)!, FolderName);

    internal static long? FreeSpace(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>The copies whose names wayPoint wrote, the newest first. Any other file there is left out.</summary>
    public IReadOnlyList<BackupFile> List()
    {
        try { return Listed(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Throws when the folder is there and can't be listed: that is not the same as no backups.</summary>
    private IReadOnlyList<BackupFile> Listed()
    {
        try
        {
            return new DirectoryInfo(Folder).EnumerateFiles().Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .Select(f => Read(f.Name)).OfType<BackupFile>()
                .OrderByDescending(b => b.At).ThenByDescending(b => b.Version).ToList();
        }
        catch (DirectoryNotFoundException) { return []; }
    }

    private static BackupFile? Read(string name) => Name().Match(name) is { Success: true } m
        && DateTimeOffset.TryParseExact(m.Groups[1].Value, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? new(name, at, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : null;

    /// <summary>A copy from before a format upgrade stands beside the flight file.</summary>
    public bool UpgradeKept
    {
        get
        {
            try
            {
                return Directory.EnumerateFiles(Path.GetDirectoryName(_store)!,
                    $"{Path.GetFileNameWithoutExtension(_store)}.version-*{Path.GetExtension(_store)}").Any();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    /// <param name="rebuilt">SQLite builds the copy once more in its temporary folder, which may be on another disk.</param>
    private bool Room(string of, bool rebuilt = false)
    {
        var size = new FileInfo(of).Length;
        bool Has(string path, long bytes) => _free(path) is not { } free || free >= bytes + Spare;
        var at = Path.GetFullPath(temp ?? Path.GetTempPath());
        if (!rebuilt) return Has(_store, size);
        return string.Equals(Path.GetPathRoot(at), Path.GetPathRoot(_store), StringComparison.OrdinalIgnoreCase)
            ? Has(_store, 2 * size) : Has(_store, size) && Has(at, size);
    }

    /// <summary>One copy of the flight file as it is now. Older ones go only once this one has passed its check.</summary>
    /// <param name="stop">True as soon as a flight is being recorded, or wayPoint closes.</param>
    public BackupResult Make(Func<bool> stop)
    {
        lock (_writing) return MakeHeld(stop);
    }

    private BackupResult MakeHeld(Func<bool> stop)
    {
        try
        {
            if (stop()) return BackupResult.Stopped;
            BackupFile made;
            StoreFacts facts;
            using (var source = StoreCopy.OpenReadOnly(_store))
            {
                if (!Room(_store, StoreCopy.NeedsRebuild(source)))
                {
                    log?.Invoke("Backup: too little free space, so none was made.");
                    return BackupResult.NoRoom;
                }
                Directory.CreateDirectory(Folder);
                DropParts();
                var at = clock.GetUtcNow();
                while (File.Exists(Path.Combine(Folder, NameOf(at, FlightStore.VersionOf(source))))) at = at.AddSeconds(1);
                made = Read(NameOf(at, FlightStore.VersionOf(source)))!;
                facts = StoreCopy.Make(source, Path.Combine(Folder, made.Name), overwrite: false, StoreCopy.PagesAtOnce, stop, TimeSpan.FromSeconds(10), withoutRaw: Rules);
            }
            log?.Invoke($"Backup: {made.Name} made, with {facts.Flights} flights.");
            DropOld(made);
            return BackupResult.Made;
        }
        catch (OperationCanceledException) { return BackupResult.Stopped; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            var why = Why(e);
            log?.Invoke($"Backup: none was made ({why}): {e.GetType().Name}.");
            return why;
        }
    }

    /// <summary>
    /// Copies from before the rule that no copy holds a source's answers: the ones from before a format upgrade, and backups.
    /// Each is written once more without them, and takes the old one's place in one step of Windows' own, once it has passed
    /// its check and holds all the old one does. Until then, and if anything goes wrong, the old one is not touched: it may
    /// be the pilot's only way back. A copy done bears the mark, and is only read from then on. A damaged file is left alone.
    /// </summary>
    /// <param name="stop">True as soon as a flight is being recorded, or wayPoint closes.</param>
    public ClearedCopies ClearOld(Func<bool> stop)
    {
        var (cleared, failed) = (0, 0);
        void Failed(Exception e)
        {
            failed++;
            log?.Invoke($"Backup: an old copy could not be looked at or cleared ({e.GetType().Name}); it is as it was.");
        }
        List<(string Path, int Version)> Due(Func<IEnumerable<(string Path, int Version)>> all)
        {
            List<(string, int)> due = [];
            try
            {
                // One of a newer wayPoint may hold what this one doesn't know.
                foreach (var copy in all().Where(c => c.Version <= FlightStore.NewestVersion).ToList())
                    try
                    {
                        using var db = StoreCopy.OpenReadOnly(copy.Path);
                        if (!StoreCopy.IsClean(db, Rules)) due.Add(copy);
                    }
                    catch (Exception e) { Failed(e); }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Failed(e); }
            return due;
        }
        var upgrades = Due(UpgradeCopies);
        var backups = Due(() => Listed().Select(b => (Path.Combine(Folder, b.Name), b.Version)));
        if (backups.Count > 0) log?.Invoke($"Backup: {backups.Count} not yet checked for real-world details.");
        foreach (var (path, version) in upgrades.Concat(backups))
            try
            {
                if (stop()) return new(cleared, failed, true);
                lock (_writing)
                    if (File.Exists(path) && ClearOne(path, version, stop)) cleared++;
            }
            catch (OperationCanceledException) { return new(cleared, failed, true); }
            // Whatever it was, the old one stays.
            catch (Exception e) { Failed(e); }
        return new(cleared, failed, false);
    }

    /// <summary>False when it held nothing that had to go; it bears the mark now too.</summary>
    private bool ClearOne(string path, int version, Func<bool> stop)
    {
        // It may have waited for a backup.
        if (stop()) throw new OperationCanceledException();
        // A copy with a damaged page is left alone: built anew, it might pass its check with less in it.
        if (StoreCopy.Check(path).Version != version) throw new BadCopyException("The copy is of another version than its name.");
        using var old = StoreCopy.OpenReadOnly(path);
        var rebuilt = StoreCopy.NeedsRebuild(old);
        if (!Room(path, rebuilt)) throw new IOException("Too little free space.");
        StoreCopy.Make(old, path, overwrite: true, StoreCopy.PagesAtOnce, stop, withoutRaw: Rules, replaces: true);
        return rebuilt;
    }

    /// <summary>The copies from before a format upgrade, beside the flight file.</summary>
    private IEnumerable<(string Path, int Version)> UpgradeCopies() =>
        from file in new DirectoryInfo(Path.GetDirectoryName(_store)!).EnumerateFiles($"{Path.GetFileNameWithoutExtension(_store)}.version-*{Path.GetExtension(_store)}")
        where !file.Attributes.HasFlag(FileAttributes.ReparsePoint)
        let number = file.Name[(Path.GetFileNameWithoutExtension(_store).Length + ".version-".Length)..^Path.GetExtension(_store).Length]
        where int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out _)
        select (file.FullName, int.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture));

    // 13 = the disk is full, 11 = corrupt, 26 = not a database. 0x70 and 0x27 are Windows' words for a full disk.
    private static BackupResult Why(Exception e) => e switch
    {
        BadCopyException or SqliteException { SqliteErrorCode: 11 or 26 } => BackupResult.NotWhole,
        SqliteException { SqliteErrorCode: 13 } => BackupResult.NoRoom,
        IOException when (e.HResult & 0xffff) is 0x70 or 0x27 => BackupResult.NoRoom,
        _ => BackupResult.Failed,
    };

    private static string NameOf(DateTimeOffset at, int version) =>
        $"waypoint-{at.UtcDateTime.ToString(Stamp, CultureInfo.InvariantCulture)}-v{version}.sqlite";

    // No line that tells of a failure names a file: a report may hold it.
    /// <summary>What a copy cut off by a crash left behind.</summary>
    private void DropParts()
    {
        foreach (var path in Directory.EnumerateFiles(Folder, "*" + StoreCopy.Part + "*").ToList())
        {
            var name = Path.GetFileName(path);
            var end = name.IndexOf(StoreCopy.Part, StringComparison.Ordinal);
            if (Read(name[..end]) is not null && name[end..] is StoreCopy.Part or StoreCopy.Part + "-journal") Delete(name);
        }
    }

    /// <summary>The one just made stays whatever its time says: the PC's clock may have gone back.</summary>
    private void DropOld(BackupFile made)
    {
        foreach (var old in List().Where(b => b.Name != made.Name).Skip(Keep - 1).Reverse()) Delete(old.Name);
    }

    private void Delete(string name)
    {
        try { File.Delete(Path.Combine(Folder, name)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log?.Invoke($"Backup: an old one could not be removed ({e.GetType().Name})."); }
    }

    /// <summary>The newest copy that passes its check and that this wayPoint can read, or null.</summary>
    public GoodBackup? NewestGood() => NewestGood(out _);

    /// <summary>What was found for a flight file, and the names, sizes and times of the backups it was found among.</summary>
    private static readonly ConcurrentDictionary<string, (string Among, GoodBackup? Found, string? Unsure, DateTimeOffset At)> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How long backups that could not be looked at are left alone before they are tried again.</summary>
    public static readonly TimeSpan LookAgain = TimeSpan.FromMinutes(1);

    /// <param name="unsure">None was found, but the folder or a backup in it could not be looked at, held by another program say: what Windows or SQLite said.</param>
    public GoodBackup? NewestGood(out string? unsure)
    {
        unsure = null;
        List<BackupFile> files;
        try { files = Listed().Where(b => b.Version <= FlightStore.NewestVersion).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Backup: the folder can't be read ({e.GetType().Name}).");
            unsure = e.GetType().Name;
            return null;
        }
        if (files.Count == 0) return null;
        var among = string.Join('|', files.Select(f => new FileInfo(Path.Combine(Folder, f.Name))).Select(f => f.Exists ? $"{f.Name} {f.Length} {f.LastWriteTimeUtc.Ticks}" : f.Name));
        var now = clock.GetUtcNow();
        if (Known.TryGetValue(_store, out var known) && known.Among == among && (known.Unsure is null || now >= known.At && now - known.At < LookAgain))
        {
            unsure = known.Unsure;
            return known.Found;
        }
        GoodBackup? found = null;
        foreach (var file in files)
            try
            {
                var facts = StoreCopy.Check(Path.Combine(Folder, file.Name));
                if (facts.Version != file.Version) continue;
                found = new(file, facts.Flights);
                break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
            {
                // 1 = no such table, 11 = corrupt, 26 = not a database: those stay as they are. Anything else may pass.
                if (e is not BadCopyException { InnerException: null or SqliteException { SqliteErrorCode: 1 or 11 or 26 } }) unsure ??= (e.InnerException ?? e).GetType().Name;
                log?.Invoke($"Backup: one can't be used ({e.GetType().Name}).");
            }
        if (found is not null) unsure = null;
        Known[_store] = (among, found, unsure, now);
        return found;
    }

    /// <summary>
    /// Puts a backup in the place of the damaged flight file, which is renamed, with what SQLite left beside it. The backup
    /// itself stays. No file of the pilot's is deleted, and when the copy does not open the damaged file is put back.
    /// </summary>
    /// <param name="kept">The name the damaged file has now, when it is not back in its place.</param>
    public RestoreResult Restore(string name, out string? kept)
    {
        // From before the copy is made: an open meanwhile would take that copy for one nobody used, and remove it.
        lock (Swapping) return RestoreHeld(name, out kept);
    }

    private RestoreResult RestoreHeld(string name, out string? kept)
    {
        kept = null;
        if (List().FirstOrDefault(b => b.Name == name) is not { } picked || picked.Version > FlightStore.NewestVersion) return RestoreResult.NotThere;

        // Everything that can go wrong with the copy goes wrong here, before the flight file is touched.
        var backup = Path.Combine(Folder, picked.Name);
        var (aside, incoming) = Free();
        StoreFacts facts;
        try
        {
            if (!Room(backup)) return RestoreResult.NoRoom;
            using var source = StoreCopy.OpenReadOnly(backup);
            if (FlightStore.VersionOf(source) != picked.Version) return RestoreResult.NotWhole;
            facts = StoreCopy.Make(source, incoming, overwrite: false);
            // Before the swap: a crash right after it must not lose it.
            FlightStore.MarkFromBackup(incoming, clock.GetUtcNow());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            log?.Invoke($"Backup: it could not be copied into place ({e.GetType().Name}); nothing was changed.");
            return Why(e) switch
            {
                BackupResult.NoRoom => RestoreResult.NoRoom, BackupResult.NotWhole => RestoreResult.NotWhole, _ => RestoreResult.Failed,
            };
        }

        MidCopy?.Invoke();
        return Swap(picked, facts, aside, incoming, out kept);
    }

    private RestoreResult Swap(BackupFile picked, StoreFacts facts, string aside, string incoming, out string? kept)
    {
        kept = null;
        var had = File.Exists(_store);
        try
        {
            foreach (var side in Sides) MoveIfThere(_store + side, aside + side);
            MidSwap?.Invoke();
            // One step of Windows' own: the flight file is never missing in between.
            if (had) File.Replace(incoming, _store, aside, ignoreMetadataErrors: true);
            else File.Move(incoming, _store);
            using (var opened = _open(_store)) _ = opened.LoadUnfinished();
            // One of an old format could not take it before it was opened.
            if (picked.Version < FlightStore.NewestVersion) FlightStore.MarkFromBackup(_store, clock.GetUtcNow());
            if (StoreCopy.Check(_store).Flights != facts.Flights) throw new BadCopyException("The file put in place does not hold every flight.");
            log?.Invoke($"Backup: {picked.Name} is in place, with {facts.Flights} flights. The damaged file is kept as {Path.GetFileName(aside)}.");
            return RestoreResult.Restored;
        }
        // Whatever it was: the pilot's file goes back.
        catch (Exception e)
        {
            log?.Invoke($"Backup: it could not be put in place ({e.GetType().Name}).");
            if (PutBack(had, aside, incoming))
            {
                DropCopies(_store, log);
                return RestoreResult.PutBack;
            }
            kept = Path.GetFileName(aside);
            return RestoreResult.Stuck;
        }
    }

    private bool PutBack(bool had, string aside, string incoming)
    {
        try
        {
            // The flight file's own name is the copy's now: the copy steps aside, and is not deleted either.
            if (File.Exists(aside) || !had)
                foreach (var side in Sides.Prepend("")) MoveIfThere(_store + side, incoming + side);
            MoveIfThere(aside, _store);
            foreach (var side in Sides) MoveIfThere(aside + side, _store + side);
            log?.Invoke("Backup: the flight file is back as it was.");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Backup: the flight file could not be put back ({e.GetType().Name}); it stands beside, renamed.");
            return false;
        }
    }

    /// <summary>A virus scanner may hold a file for a moment.</summary>
    private static void MoveIfThere(string from, string to)
    {
        for (var tries = 1; File.Exists(from); tries++)
            try { File.Move(from, to); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && tries < 10) { Thread.Sleep(100); }
    }

    /// <summary>Two names nothing has yet, so nothing is written over.</summary>
    private (string Aside, string Incoming) Free()
    {
        var at = clock.GetUtcNow().UtcDateTime.ToString(Stamp, CultureInfo.InvariantCulture);
        for (var n = 1; ; n++)
        {
            var end = n == 1 ? at : $"{at}-{n}";
            var (aside, incoming) = ($"{_store}{Damaged}{end}", $"{_store}{Incoming}{end}");
            if (Sides.Prepend("").All(s => !File.Exists(aside + s) && !File.Exists(incoming + s))) return (aside, incoming);
        }
    }

    private const string Damaged = ".damaged-", Incoming = ".from-backup-";

    /// <summary>The ends of the names of the damaged files beside, or of what stood beside them, the newest first.</summary>
    private static List<string> Ends(string store) => Directory.EnumerateFiles(Path.GetDirectoryName(store)!, Path.GetFileName(store) + Damaged + "*")
        .Select(f => Path.GetFileName(f)[(Path.GetFileName(store).Length + Damaged.Length)..])
        .Select(e => Sides.FirstOrDefault(s => e.EndsWith(s, StringComparison.Ordinal)) is { } side ? e[..^side.Length] : e)
        .Distinct().OrderDescending(StringComparer.Ordinal).ToList();

    /// <summary>
    /// Before the flight file is opened. A swap that Windows or a crash cut off is undone: its copy still waits beside, under
    /// the same end as what was moved away, which a finished swap and one that was put back never leave. The file and its
    /// journal get their names back, so SQLite never opens the one without the other. Nothing is written over.
    /// </summary>
    public static void UndoCutOff(string store)
    {
        lock (Swapping) Undo(Path.GetFullPath(store));
    }

    private static void Undo(string full)
    {
        foreach (var end in Ends(full).Where(e => File.Exists(full + Incoming + e)))
        {
            var aside = full + Damaged + end;
            if (File.Exists(aside))
            {
                if (File.Exists(full)) continue;
                MoveIfThere(aside, full);
            }
            foreach (var side in Sides)
                if (!File.Exists(full + side)) MoveIfThere(aside + side, full + side);
        }
        DropCopies(full, null);
    }

    /// <summary>
    /// The copies that were to take the flight file's place and did not. One goes only when nothing under its end is still
    /// aside, the pilot's file stands under its name or a damaged one's, and a backup that passes its check is there: else
    /// it may be the only good copy.
    /// </summary>
    private static void DropCopies(string full, Action<string>? log)
    {
        try
        {
            var ends = Directory.EnumerateFiles(Path.GetDirectoryName(full)!, Path.GetFileName(full) + Incoming + "*")
                .Select(f => Path.GetFileName(f)[(Path.GetFileName(full).Length + Incoming.Length)..]).Where(e => !Sides.Any(e.EndsWith))
                .Where(e => Sides.Prepend("").All(s => !File.Exists(full + Damaged + e + s))).ToList();
            if (ends.Count == 0 || !File.Exists(full) && DamagedBeside(full) is null || new StoreBackup(full, TimeProvider.System).NewestGood() is null) return;
            foreach (var path in ends.SelectMany(e => Sides.Prepend("").Select(s => full + Incoming + e + s))) File.Delete(path);
        }
        // They are tried again at the next start.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log?.Invoke($"Backup: a copy that was not used could not be removed ({e.GetType().Name})."); }
    }

    /// <summary>The newest damaged file beside, while there is no flight file; else null.</summary>
    internal static string? DamagedBeside(string store)
    {
        var full = Path.GetFullPath(store);
        lock (Swapping) return File.Exists(full) || Ends(full).FirstOrDefault(e => File.Exists(full + Damaged + e)) is not { } end ? null : Path.GetFileName(full) + Damaged + end;
    }
}
