using System.Diagnostics;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>What the worker tells the backups after each work item. No call may take time: it is the thread that records.</summary>
public interface IBackupJobs
{
    /// <param name="flight">What the completed flight is called; empty when that can't be told.</param>
    void Completed(string flight);
    /// <summary>The newest completed flight in the logbook, told once, before the first turn that may copy.</summary>
    void Newest(string flight, DateTimeOffset endedAt);
    /// <param name="mayCopy">No flight is being recorded, and everything is saved.</param>
    /// <param name="damaged">The flight file is there and can't be read.</param>
    /// <param name="beside">A new flight file was started, and this damaged one is still there.</param>
    void Turn(bool mayCopy, bool damaged, string? beside);
}

public enum BackupAnswer { Ok, Changed, NoRoom, NotWhole, Failed, PutBack, Stuck, InPlace }

/// <param name="State">idle, making, or waiting: for the flight under way to end.</param>
/// <param name="Last">When the newest backup was made; null while there is none.</param>
/// <param name="Upgrade">The copy from before a format upgrade is there.</param>
/// <param name="Notice">What stands on the other pages, or stood there until the pilot put it away.</param>
public sealed record BackupView(bool On, string State, DateTimeOffset? Last, int Kept, bool Upgrade, BackupNotice? Notice);

/// <summary>
/// When a backup is made and put in place. The work runs beside the session, one at a time, and never while a flight is
/// recorded: one that begins gives a copy up, which is made after that flight.
/// </summary>
public sealed class BackupService(
    StoreBackup backups, SessionWorker worker, SnapshotHub hub, SetupService setup, Action<string> openFolder, Action<string> log) : IBackupJobs, IAsyncDisposable
{
    private readonly object _gate = new();
    private volatile bool _mayCopy, _ending;
    private bool _damaged, _looked, _besideSaid;
    /// <summary>The flight whose copy is still to be made, or null.</summary>
    private string? _owed;
    /// <summary>The newest flight as this run found it, until it was compared with the newest backup.</summary>
    private (string Flight, DateTimeOffset EndedAt)? _newest;
    private Task _running = Task.CompletedTask;
    private string _doing = "";
    private BackupNotice? _notice;
    /// <summary>The pilot put the notice away: it stays in Settings only.</summary>
    private bool _away;
    private GoodBackup? _offer;

    /// <summary>What runs now has ended.</summary>
    public Task Settled { get { lock (_gate) return _running; } }

    public static void OpenInExplorer(string folder)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
        start.ArgumentList.Add(folder);
        Process.Start(start)?.Dispose();
    }

    public void Completed(string flight) { lock (_gate) if (setup.Settings.BackUp) _owed = flight; }

    public void Newest(string flight, DateTimeOffset endedAt) { lock (_gate) _newest = (flight, endedAt); }

    public void Turn(bool mayCopy, bool damaged, string? beside)
    {
        _mayCopy = mayCopy;
        lock (_gate)
        {
            _damaged = damaged;
            if (beside is not null && !_besideSaid)
            {
                _besideSaid = true;
                Say(new("beside", File: beside));
            }
            if (!damaged) _looked = false;
            if (_ending || _doing != "") return;
            if (damaged && !_looked)
            {
                _looked = true;
                Begin("looking", Look);
            }
            else if (mayCopy && _owed is { } flight)
            {
                // This copy holds the newest flight too.
                (_owed, _newest) = (null, null);
                Begin("making", () => Copy(flight));
            }
            // The switch is not known before the settings are read.
            else if (mayCopy && _newest is { } newest && setup.Loaded)
            {
                _newest = null;
                if (setup.Settings.BackUp) Begin("comparing", () => CopyMissed(newest.Flight, newest.EndedAt));
            }
        }
    }

    /// <summary>Under the gate. One thing at a time.</summary>
    private void Begin(string what, Action work)
    {
        _doing = what;
        _running = Task.Run(() =>
        {
            try { work(); }
            catch (Exception e) { log($"Backup: {what} failed: {e.GetType().Name}"); }
            finally { lock (_gate) _doing = ""; }
        });
    }

    /// <summary>The copy an earlier run gave up as it closed: the newest flight ended after the newest backup was made.</summary>
    private void CopyMissed(string flight, DateTimeOffset endedAt)
    {
        // A backup's time is to the second, so the flight's is too. One dated in the future is newer: nothing is copied.
        if (backups.List() is [var last, ..] && endedAt.ToUnixTimeSeconds() <= last.At.ToUnixTimeSeconds()) return;
        lock (_gate)
        {
            // Switched off meanwhile; or a flight was completed meanwhile, and its copy holds this one.
            if (!setup.Settings.BackUp || _owed is not null) return;
            _doing = "making";
        }
        log("Backup: the newest flight is in none yet, so one is made now.");
        Copy(flight);
    }

    private void Copy(string flight)
    {
        var result = backups.Make(() => _ending || !_mayCopy);
        lock (_gate)
        {
            if (result == BackupResult.Stopped) { _owed ??= flight; return; }
            if (result == BackupResult.Made) { Say(null); return; }
            var why = result switch { BackupResult.NoRoom => "noRoom", BackupResult.NotWhole => "notWhole", _ => "cantWrite" };
            // A full disk is said once: put away, it stays away until a copy was made or something else is wrong.
            Say(new("failed", why, flight), again: why != "noRoom" || _notice?.Why != why);
        }
    }

    /// <summary>Under the gate.</summary>
    private void Say(BackupNotice? notice, bool again = true)
    {
        _notice = notice;
        if (again) _away = false;
        hub.Backup = _away ? null : _notice;
    }

    private void Look()
    {
        var found = backups.NewestGood(out var unsure);
        lock (_gate)
        {
            // Held by another program, say: looked at again, once a minute at most.
            if (unsure is not null) _looked = false;
            _offer = found;
            // Without one, the words about the file itself are all there is to say.
            Say(found is null ? null : new("damaged", At: found.File.At, Flights: found.Flights));
        }
    }

    public BackupView View()
    {
        var kept = backups.List();
        lock (_gate)
            return new(setup.Settings.BackUp, _doing == "making" ? "making" : _owed is not null ? "waiting" : "idle",
                kept.Count == 0 ? null : kept[0].At, kept.Count, backups.UpgradeKept, _notice);
    }

    public async Task<bool> SwitchAsync(bool on)
    {
        if (await setup.BackUpAsync(on) != SetupResult.Ok) return false;
        if (!on)
            lock (_gate)
            {
                _owed = null;
                if (_notice?.State == "failed") Say(null);
            }
        return true;
    }

    /// <summary>"Try again", after a copy that failed. During a flight it is made after it.</summary>
    public async Task<BackupAnswer> AgainAsync()
    {
        lock (_gate)
        {
            if (_notice is not { State: "failed" } failed) return BackupAnswer.Changed;
            _owed ??= failed.Flight ?? "";
        }
        // A work item of its own, so the turn after it begins the copy now.
        await worker.Command((_, _) => true);
        return BackupAnswer.Ok;
    }

    /// <summary>"Leave it" and "Not now": nothing is changed.</summary>
    public void PutAway()
    {
        lock (_gate)
        {
            if (_notice?.State is not ("failed" or "damaged" or "beside")) return;
            _away = true;
            hub.Backup = null;
        }
    }

    /// <summary>"Use it", for the backup the page showed.</summary>
    /// <param name="shown">When that one was made: the page never names a file.</param>
    public async Task<BackupAnswer> UseAsync(DateTimeOffset? shown)
    {
        GoodBackup offer;
        Task<BackupAnswer> work;
        lock (_gate)
        {
            if (_ending || _doing != "" || !_damaged || _offer is not { } held || held.File.At != shown) return BackupAnswer.Changed;
            offer = held;
            _doing = "replacing";
            Say(new("replacing", At: held.File.At, Flights: held.Flights));
            _running = work = Task.Run(() => Replace(offer));
        }
        return await work;
    }

    private async Task<BackupAnswer> Replace(GoodBackup offer)
    {
        var inPlace = false;
        try
        {
            var result = backups.Restore(offer.File.Name, out var kept);
            if (result == RestoreResult.Restored)
            {
                inPlace = true;
                await worker.Command((s, now) => { s.StoreReplaced(now); return true; });
                lock (_gate) { _offer = null; Say(null); }
                return BackupAnswer.Ok;
            }
            if (result == RestoreResult.Stuck)
            {
                lock (_gate) { _offer = null; Say(new("stuck", File: kept)); }
                return BackupAnswer.Stuck;
            }
            // That one is no good: the next one that is, if there is one.
            if (result is RestoreResult.NotWhole or RestoreResult.NotThere) Look();
            else lock (_gate) Say(new("damaged", At: offer.File.At, Flights: offer.Flights));
            return result switch
            {
                RestoreResult.NotThere => BackupAnswer.Changed, RestoreResult.NoRoom => BackupAnswer.NoRoom,
                RestoreResult.NotWhole => BackupAnswer.NotWhole, RestoreResult.PutBack => BackupAnswer.PutBack, _ => BackupAnswer.Failed,
            };
        }
        catch (Exception e)
        {
            // wayPoint is closing, mostly: the next start reads whatever file stands there.
            log($"Backup: ended with {e.GetType().Name}.");
            lock (_gate) Say(_damaged ? new("damaged", At: offer.File.At, Flights: offer.Flights) : null);
            return inPlace ? BackupAnswer.InPlace : BackupAnswer.Failed;
        }
        finally { lock (_gate) _doing = ""; }
    }

    /// <summary>False when Windows could not open it.</summary>
    public bool OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(backups.Folder);
            openFolder(backups.Folder);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            log($"Backup: the folder could not be opened ({e.GetType().Name}).");
            return false;
        }
    }

    /// <summary>A copy is given up, and a backup being put in place is waited for.</summary>
    public async ValueTask DisposeAsync()
    {
        Task running;
        lock (_gate) (_ending, running) = (true, _running);
        try { await running; }
        catch (Exception e) { log($"Backup: ended with {e.GetType().Name}."); }
    }
}
