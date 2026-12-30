using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>What the backup of the flight file asks of the session: when a flight is in it, and when nothing is recorded.</summary>
public sealed partial class FlightSession
{
    /// <summary>What the completed flight is called; empty when that can't be told. Null: nothing new to copy.</summary>
    private string? _completed;

    private void FlightCompleted(StoredFlight? flight) => _completed =
        flight is null ? "" : Plan?.Picked?.Callsign?.ToUpperInvariant() ?? RouteOf(flight);

    private static string RouteOf(StoredFlight flight) =>
        flight.Start is { From: { Length: > 0 } from, To: { Length: > 0 } to } ? $"{from} to {to}" : "";

    /// <summary>
    /// What the newest completed flight in the logbook is called, and when it ended. Null without one, when it can't be read, and
    /// when it ended later than now: the PC's clock was set back, and no copy made now would count as newer than that flight.
    /// </summary>
    public (string Name, DateTimeOffset EndedAt)? NewestCompleted(DateTimeOffset now)
    {
        try
        {
            return _recorder.Store.LoadNewest(_source, 1, completedOnly: true) is [{ EndedAt: { } ended } flight] && ended <= now
                ? (RouteOf(flight), ended) : null;
        }
        catch (StoreException) { return null; }
    }

    /// <summary>The flight completed since the last call, once it is saved. One that ended incomplete is not told.</summary>
    public string? TakeCompleted()
    {
        if (_completed is not { } name || !StoreOpen || _recorder.Failed) return null;
        _completed = null;
        return name;
    }

    private bool StoreOpen => _recorder.Store is not ReopeningStore { IsOpen: false };

    /// <summary>No flight is under way or waits for an answer, and everything is saved.</summary>
    public bool NothingRecorded => StoreOpen && !_recorder.Failed && !_pickingUp && (_flight is null || Finished);

    /// <summary>The flight file is there and can't be read.</summary>
    public bool StoreDamaged => _recorder.Store is ReopeningStore { Problem: "store-unreadable" };

    /// <summary>A new flight file was started while a damaged one stood beside: its name.</summary>
    public string? StoreStartedBeside => (_recorder.Store as ReopeningStore)?.StartedBeside;

    private DateTimeOffset? _backupAt;
    private bool _backupRead;

    /// <summary>False: whether a backup took the flight file's place can't be read now.</summary>
    private bool BackupRead()
    {
        if (_backupRead) return true;
        if (!StoreOpen) return false;
        try { (_backupAt, _backupRead) = (_recorder.Store.LoadSince(FlightStore.FromBackup), true); }
        catch (StoreException) { }
        return _backupRead;
    }

    /// <summary>The PC's clock was ahead at the restore and is right now: it counts as a restore of now, so nothing waits longer than after one.</summary>
    private void SettleBackup(DateTimeOffset now)
    {
        if (BackupRead() && _backupAt > now) _backupAt = now;
    }

    /// <summary>It is from before a backup took the flight file's place, so what was pressed for it may be missing there. Null: can't be read.</summary>
    private bool? BeforeBackup(DateTimeOffset made) => BackupRead() ? made <= _backupAt : null;

    /// <summary>From when on the network's data shows what was filed before a backup took the flight file's place.</summary>
    private DateTimeOffset? BackupShown => BackupRead() ? _backupAt + ProofWait : null;

    /// <summary>A backup stands in the place of the damaged file: it is opened, and takes what was recorded meanwhile.</summary>
    public void StoreReplaced(DateTimeOffset now)
    {
        if (_recorder.Store is not ReopeningStore store) return;
        store.Replaced();
        if (store.TryOpen(now)) Adopt(now);
    }
}
