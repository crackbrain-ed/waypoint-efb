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

/// <summary>
/// The copies of the flight file, in <c>backups</c> beside it: the newest ten, and nothing else. The copy made before a
/// format upgrade stands beside the flight file itself and is no business of this class.
/// </summary>
/// <param name="free">The free bytes of the disk a path is on, or null when that can't be told.</param>
/// <param name="open">Opens a file put in place, as the program will. A test makes it fail.</param>
public sealed partial class StoreBackup(string store, TimeProvider clock, Func<string, long?>? free = null, Action<string>? log = null,
    Func<string, IFlightStore>? open = null)
{
    public const int Keep = 10;
    public const string FolderName = "backups";
    private const string Stamp = "yyyyMMdd'T'HHmmss'Z'";
    /// <summary>Left free after a copy: the flight file goes on growing.</summary>
    public const long Spare = 100_000_000;
    /// <summary>What SQLite may leave beside a file. One of the damaged file would be read into the copy put in its place.</summary>
    private static readonly string[] Sides = ["-journal", "-wal", "-shm"];

    private readonly string _store = Path.GetFullPath(store);
    private readonly Func<string, long?> _free = free ?? FreeSpace;
    // The backup itself is the copy from before a step to a newer format, so that step makes no other: it would write
    // over the one kept from the real upgrade.
    private readonly Func<string, IFlightStore> _open = open ?? (path => FlightStore.Open(path, log, copyFirst: false));

    [GeneratedRegex(@"\Awaypoint-([0-9]{8}T[0-9]{6}Z)-v([0-9]{1,4})\.sqlite\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    public string Folder => Path.Combine(Path.GetDirectoryName(_store)!, FolderName);

    private static long? FreeSpace(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>The copies whose names wayPoint wrote, the newest first. Any other file there is left out.</summary>
    public IReadOnlyList<BackupFile> List()
    {
        try
        {
            return new DirectoryInfo(Folder).EnumerateFiles().Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .Select(f => Read(f.Name)).OfType<BackupFile>()
                .OrderByDescending(b => b.At).ThenByDescending(b => b.Version).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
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

    private bool Room(string of) => _free(_store) is not { } bytes || bytes >= new FileInfo(of).Length + Spare;

    /// <summary>One copy of the flight file as it is now. Older ones go only once this one has passed its check.</summary>
    /// <param name="stop">True as soon as a flight is being recorded, or wayPoint closes.</param>
    public BackupResult Make(Func<bool> stop)
    {
        try
        {
            if (stop()) return BackupResult.Stopped;
            if (!Room(_store))
            {
                log?.Invoke("Backup: too little free space, so none was made.");
                return BackupResult.NoRoom;
            }
            Directory.CreateDirectory(Folder);
            DropParts();
            BackupFile made;
            StoreFacts facts;
            using (var source = StoreCopy.OpenReadOnly(_store))
            {
                var at = clock.GetUtcNow();
                while (File.Exists(Path.Combine(Folder, NameOf(at, FlightStore.VersionOf(source))))) at = at.AddSeconds(1);
                made = Read(NameOf(at, FlightStore.VersionOf(source)))!;
                facts = StoreCopy.Make(source, Path.Combine(Folder, made.Name), overwrite: false, StoreCopy.PagesAtOnce, stop, TimeSpan.FromSeconds(10), withoutRaw: true);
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
    public GoodBackup? NewestGood()
    {
        foreach (var file in List().Where(b => b.Version <= FlightStore.NewestVersion))
            try
            {
                var facts = StoreCopy.Check(Path.Combine(Folder, file.Name));
                if (facts.Version == file.Version) return new(file, facts.Flights);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
            {
                log?.Invoke($"Backup: one can't be used ({e.GetType().Name}).");
            }
        return null;
    }

    /// <summary>
    /// Puts a backup in the place of the damaged flight file, which is renamed, with what SQLite left beside it. The backup
    /// itself stays. Nothing is deleted, and when the copy does not open the damaged file is put back.
    /// </summary>
    /// <param name="kept">The name the damaged file has now, when it is not back in its place.</param>
    public RestoreResult Restore(string name, out string? kept)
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
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            log?.Invoke($"Backup: it could not be copied into place ({e.GetType().Name}); nothing was changed.");
            return Why(e) switch
            {
                BackupResult.NoRoom => RestoreResult.NoRoom, BackupResult.NotWhole => RestoreResult.NotWhole, _ => RestoreResult.Failed,
            };
        }

        var had = File.Exists(_store);
        try
        {
            foreach (var side in Sides) MoveIfThere(_store + side, aside + side);
            // One step of Windows' own: the flight file is never missing in between.
            if (had) File.Replace(incoming, _store, aside, ignoreMetadataErrors: true);
            else File.Move(incoming, _store);
            using (var opened = _open(_store)) _ = opened.LoadUnfinished();
            if (StoreCopy.Check(_store).Flights != facts.Flights) throw new BadCopyException("The file put in place does not hold every flight.");
            log?.Invoke($"Backup: {picked.Name} is in place, with {facts.Flights} flights. The damaged file is kept as {Path.GetFileName(aside)}.");
            return RestoreResult.Restored;
        }
        // Whatever it was: the pilot's file goes back.
        catch (Exception e)
        {
            log?.Invoke($"Backup: it could not be put in place ({e.GetType().Name}).");
            if (PutBack(had, aside, incoming)) return RestoreResult.PutBack;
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
        var full = Path.GetFullPath(store);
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
    }

    /// <summary>The newest damaged file beside, while there is no flight file; else null.</summary>
    internal static string? DamagedBeside(string store)
    {
        var full = Path.GetFullPath(store);
        return File.Exists(full) || Ends(full).FirstOrDefault(e => File.Exists(full + Damaged + e)) is not { } end ? null : Path.GetFileName(full) + Damaged + end;
    }
}
