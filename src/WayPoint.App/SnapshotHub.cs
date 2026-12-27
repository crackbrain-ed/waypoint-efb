using System.Text.Json;
using System.Threading.Channels;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>Holds the latest snapshot. A slow page only ever misses older ones.</summary>
public sealed class SnapshotHub
{
    private readonly object _gate = new();
    private readonly List<(Channel<Snapshot> Channel, bool Window, bool Device)> _clients = [];
    private Snapshot? _latest;

    public Snapshot Latest { get { lock (_gate) return _latest ?? throw new InvalidOperationException("No snapshot yet."); } }

    /// <summary>Whether wayPoint's own window is on the screen.</summary>
    public Func<bool> WindowShown { get; set; } = () => true;

    /// <summary>A page is connected that somebody could be looking at: not one of a window that is off the screen.</summary>
    public bool Watched
    {
        get
        {
            lock (_gate)
            {
                if (_clients.Any(c => !c.Window)) return true;
                if (_clients.Count == 0) return false;
            }
            // Asked outside the gate: it is the window's to answer.
            return WindowShown();
        }
    }

    /// <summary>A phone or tablet is connected. It is a screen being watched, and never the PC's window.</summary>
    public bool DeviceWatched
    {
        get { lock (_gate) return _clients.Any(c => c.Device); }
    }

    public static byte[] Bytes(Snapshot snapshot) => JsonSerializer.SerializeToUtf8Bytes(snapshot, Snapshot.Json);

    private WayPoint.Core.Updates.UpdateView? _update;

    /// <summary>What the updater says; set at the start and again when an update is ready. Every snapshot carries it.</summary>
    public WayPoint.Core.Updates.UpdateView? Update
    {
        get { lock (_gate) return _update; }
        set
        {
            lock (_gate)
            {
                _update = value;
                if (_latest is not null) Send(_latest);
            }
        }
    }

    private BackupNotice? _backup;

    /// <summary>What there is to say of the backups. Every snapshot carries it.</summary>
    public BackupNotice? Backup
    {
        get { lock (_gate) return _backup; }
        set
        {
            lock (_gate)
            {
                if (_backup == value) return;
                _backup = value;
                if (_latest is not null) Send(_latest);
            }
        }
    }

    private WayPoint.Core.Apps.AppUpdatesView? _appUpdates;

    /// <summary>The pilot's apps with a newer version. Every snapshot without a flight carries it, and none with one.</summary>
    public WayPoint.Core.Apps.AppUpdatesView? AppUpdates
    {
        get { lock (_gate) return _appUpdates; }
        set
        {
            lock (_gate)
            {
                _appUpdates = value;
                if (_latest is not null) Send(_latest);
            }
        }
    }

    private bool _crashedLastTime;

    /// <summary>The run before this one crashed. Set at the start, and cleared for every screen by the pilot's answer on one.</summary>
    public bool CrashedLastTime
    {
        get { lock (_gate) return _crashedLastTime; }
        set
        {
            lock (_gate)
            {
                _crashedLastTime = value;
                if (_latest is not null) Send(_latest);
            }
        }
    }

    private void Send(Snapshot snapshot)
    {
        if (_update is not null) snapshot = snapshot with { Update = _update };
        snapshot = snapshot with { CrashedLastTime = _crashedLastTime, Backup = _backup, AppUpdates = snapshot.Flight is null ? _appUpdates : null };
        _latest = snapshot;
        foreach (var (channel, _, _) in _clients) channel.Writer.TryWrite(snapshot);
    }

    public void Publish(Snapshot snapshot)
    {
        lock (_gate) Send(snapshot);
    }

    /// <summary>The reader starts with the latest snapshot.</summary>
    /// <param name="window">The page is the one in wayPoint's own window.</param>
    /// <param name="device">The page came in on the phone and tablet listener.</param>
    public Channel<Snapshot> Subscribe(bool window = false, bool device = false)
    {
        var channel = Channel.CreateBounded<Snapshot>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (_gate)
        {
            _clients.Add((channel, window, device));
            if (_latest is not null) channel.Writer.TryWrite(_latest);
        }
        return channel;
    }

    public void Unsubscribe(Channel<Snapshot> channel)
    {
        lock (_gate) _clients.RemoveAll(c => c.Channel == channel);
    }
}
