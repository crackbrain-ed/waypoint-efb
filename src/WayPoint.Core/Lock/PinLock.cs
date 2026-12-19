using System.Buffers.Text;
using System.Security.Cryptography;

namespace WayPoint.Core.Lock;

/// <param name="WaitSeconds">Rounded up; 0 when no wait is running.</param>
/// <param name="AsksWaiting">0 unless the caller is locked.</param>
/// <param name="MessagesWaiting">0 unless the caller is locked. Their number only, never a sender or a text.</param>
public sealed record LockStatus(bool Locked, bool PinSet, int WaitSeconds, int AsksWaiting, int MessagesWaiting = 0);

public enum PinResult { Ok, BadPin, WrongPin, Waiting, NoPin, BadMinutes, Unavailable }

public sealed record PinAnswer(PinResult Result, string? Token = null, int WaitSeconds = 0);

/// <summary>
/// The one owner of the lock. Tokens live in memory only. Idle time runs on the clock's timestamps, never the wall clock.
/// Checks run one at a time, so parallel guesses can't slip past the fifth try.
/// </summary>
public sealed class PinLock
{
    private const int DefaultMinutes = 15;
    private const int FreeTries = 5;
    private const int MostDevices = 20;
    private static readonly TimeSpan DeviceSession = TimeSpan.FromDays(30);

    private readonly IPinStore _store;
    private readonly TimeProvider _clock;
    private readonly Func<int> _openAsks;
    private readonly Func<int> _messages;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _checks = new(1, 1);
    private readonly Dictionary<string, long> _tokens = [];
    private readonly IDeviceStore? _deviceStore;
    private readonly PinAttempts _attempts;
    private readonly List<DeviceRecord> _devices;
    private PinFile _file;
    private PinRecord? _record;
    private int _wrong;
    private long _waitUntil;

    public PinLock(IPinStore store, TimeProvider clock, Func<int> openAsks, IDeviceStore? devices = null, Func<int>? messages = null)
    {
        _store = store;
        _clock = clock;
        _openAsks = openAsks;
        _messages = messages ?? (() => 0);
        _deviceStore = devices;
        _attempts = new PinAttempts(clock);
        _devices = devices?.Load().ToList() ?? [];
        (_file, _record) = store.Load();
    }

    /// <summary>Raised after the PIN was removed, outside the lock's own gate.</summary>
    public event Action? PinRemoved;

    /// <summary>True only for a PIN file that was read. <see cref="PinSet"/> is true for an unreadable one too.</summary>
    public bool PinHeld { get { lock (_gate) return _file == PinFile.Held; } }

    /// <summary>The number of phone and tablet sessions that are still open.</summary>
    public int Devices
    {
        get
        {
            lock (_gate)
            {
                DropExpired();
                return _file == PinFile.Held ? _devices.Count : 0;
            }
        }
    }

    /// <summary>A device session, never a PC token. Only with a PIN that can be read.</summary>
    public bool AllowsDevice(string? token)
    {
        if (token is null) return false;
        lock (_gate)
        {
            if (_file != PinFile.Held) return false;
            DropExpired();
            var hash = HashToken(token);
            return _devices.Any(d => CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(d.Hash), System.Text.Encoding.ASCII.GetBytes(hash)));
        }
    }

    public LockStatus DeviceStatus(string? token, string from)
    {
        var allowed = AllowsDevice(token);
        lock (_gate)
        {
            Reread();
            return new LockStatus(!allowed, _file != PinFile.None, _attempts.WaitSeconds(from), allowed ? _openAsks() : 0, allowed ? _messages() : 0);
        }
    }

    public void EndDevice(string? token)
    {
        if (token is null) return;
        lock (_gate)
        {
            var hash = HashToken(token);
            if (_devices.RemoveAll(d => d.Hash == hash) > 0) SaveDevices();
        }
    }

    public void EndDevices()
    {
        lock (_gate) EndDevicesLocked();
    }

    /// <summary>A phone or tablet enters the PIN. Its wrong tries are counted per address and never touch the PC's.</summary>
    public async Task<PinAnswer> UnlockDeviceAsync(string? pin, string from)
    {
        if (!PinHash.IsPin(pin)) return new PinAnswer(PinResult.BadPin);
        await _checks.WaitAsync();
        try
        {
            while (true)
            {
                PinHash held;
                lock (_gate)
                {
                    Reread();
                    if (_file == PinFile.None || _record is null) return new PinAnswer(_file == PinFile.Unreadable ? PinResult.Unavailable : PinResult.NoPin);
                    var wait = _attempts.WaitSeconds(from);
                    if (wait > 0) return new PinAnswer(PinResult.Waiting, WaitSeconds: wait);
                    held = _record.Pin;
                }
                var right = await Task.Run(() => held.Matches(pin!));
                lock (_gate)
                {
                    if (_record is null) return new PinAnswer(PinResult.NoPin);
                    if (!ReferenceEquals(_record.Pin, held)) continue;
                    if (!right) return new PinAnswer(PinResult.WrongPin, WaitSeconds: _attempts.Failed(from));
                    _attempts.Succeeded(from);
                    _attempts.ResetAll();
                    var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
                    _devices.Add(new DeviceRecord(HashToken(token), _clock.GetUtcNow() + DeviceSession));
                    while (_devices.Count > MostDevices) _devices.RemoveAt(0);
                    SaveDevices();
                    return new PinAnswer(PinResult.Ok, token);
                }
            }
        }
        finally { _checks.Release(); }
    }

    private static string HashToken(string token) =>
        Base64Url.EncodeToString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    // Callers hold _gate.
    private void DropExpired()
    {
        var now = _clock.GetUtcNow();
        _devices.RemoveAll(d => d.Expires <= now);
    }

    // Callers hold _gate.
    private void EndDevicesLocked()
    {
        if (_devices.Count == 0) return;
        _devices.Clear();
        SaveDevices();
    }

    // Callers hold _gate. A failed save leaves the sessions working for this run only.
    private void SaveDevices() => _deviceStore?.Save(_devices.ToList());

    /// <summary>True also when the file can't be read.</summary>
    public bool PinSet { get { lock (_gate) return _file != PinFile.None; } }

    public int LockAfterMinutes { get { lock (_gate) return _record?.LockAfterMinutes ?? 0; } }

    /// <summary>True without a PIN. Never renews; drops an expired token.</summary>
    public bool Allows(string? token)
    {
        lock (_gate) return _file == PinFile.None || Valid(token);
    }

    /// <summary>True with no PIN, or with at least one screen unlocked. It renews no token; an unreadable file is locked.</summary>
    public bool AnyUnlocked
    {
        get { lock (_gate) return _file == PinFile.None || _tokens.Keys.ToList().Count(Valid) > 0; }
    }

    public LockStatus Status(string? token)
    {
        lock (_gate)
        {
            Reread();
            var locked = _file != PinFile.None && !Valid(token);
            return new LockStatus(locked, _file != PinFile.None, Remaining(), locked ? _openAsks() : 0, locked ? _messages() : 0);
        }
    }

    public async Task<PinAnswer> UnlockAsync(string? pin)
    {
        await _checks.WaitAsync();
        try
        {
            lock (_gate)
            {
                Reread();
                if (_file == PinFile.None) return new PinAnswer(PinResult.Ok);
                if (_file == PinFile.Unreadable) return new PinAnswer(PinResult.Unavailable);
            }
            if (!PinHash.IsPin(pin)) return new PinAnswer(PinResult.BadPin);
            var checkedPin = await VerifyAsync(pin);
            if (checkedPin.Result != PinResult.Ok) return checkedPin;
            lock (_gate) return new PinAnswer(PinResult.Ok, Mint());
        }
        finally { _checks.Release(); }
    }

    /// <summary>The only call that renews a token, besides unlock and set.</summary>
    public bool Input(string? token)
    {
        lock (_gate)
        {
            if (_file == PinFile.None) return true;
            if (!Valid(token)) return false;
            _tokens[token!] = _clock.GetTimestamp();
            return true;
        }
    }

    public void Lock(string? token)
    {
        lock (_gate) if (token is not null) _tokens.Remove(token);
    }

    public bool LockAll()
    {
        lock (_gate)
        {
            EndDevicesLocked();
            if (_file == PinFile.None) return false;
            _tokens.Clear();
            return true;
        }
    }

    public async Task<PinAnswer> SetAsync(string? pin, string? current, string? token)
    {
        if (!PinHash.IsPin(pin)) return new PinAnswer(PinResult.BadPin);
        await _checks.WaitAsync();
        try
        {
            PinRecord? before;
            lock (_gate)
            {
                Reread();
                before = _record;
                if (_file == PinFile.Unreadable) return new PinAnswer(PinResult.Unavailable);
            }
            if (before is not null)
            {
                if (!PinHash.IsPin(current)) return new PinAnswer(PinResult.BadPin);
                var verified = await VerifyAsync(current);
                if (verified.Result != PinResult.Ok) return verified;
            }
            var hash = await Task.Run(() => PinHash.Create(pin!));
            lock (_gate)
            {
                // The PIN was removed or changed while hashing: nothing is saved over what the user was told.
                if (before is not null && (_record is null || !ReferenceEquals(_record.Pin, before.Pin)))
                    return new PinAnswer(PinResult.NoPin);
                var minutes = _record?.LockAfterMinutes ?? DefaultMinutes;
                var record = new PinRecord(hash, minutes);
                if (!_store.Save(record)) return new PinAnswer(PinResult.Unavailable);
                var keep = _file != PinFile.None && Valid(token) ? token : null;
                _tokens.Clear();
                EndDevicesLocked();
                _file = PinFile.Held;
                _record = record;
                _wrong = 0;
                _waitUntil = 0;
                if (before is null) return new PinAnswer(PinResult.Ok, Mint());
                if (keep is not null) _tokens[keep] = _clock.GetTimestamp();
                return new PinAnswer(PinResult.Ok, keep);
            }
        }
        finally { _checks.Release(); }
    }

    public async Task<PinAnswer> RemoveAsync(string? current)
    {
        await _checks.WaitAsync();
        try
        {
            bool dropped;
            lock (_gate)
            {
                Reread();
                if (_file == PinFile.None) return new PinAnswer(PinResult.NoPin);
                if (_file == PinFile.Unreadable) return new PinAnswer(PinResult.Unavailable);
            }
            if (!PinHash.IsPin(current)) return new PinAnswer(PinResult.BadPin);
            var verified = await VerifyAsync(current);
            if (verified.Result != PinResult.Ok) return verified;
            lock (_gate)
            {
                if (_file == PinFile.None) return new PinAnswer(PinResult.Ok);
                dropped = Drop();
            }
            if (!dropped) return new PinAnswer(PinResult.Unavailable);
            PinRemoved?.Invoke();
            return new PinAnswer(PinResult.Ok);
        }
        finally { _checks.Release(); }
    }

    public PinResult SetLockAfter(int minutes, string? token)
    {
        if (!FilePinStore.AllowedMinutes.Contains(minutes)) return PinResult.BadMinutes;
        lock (_gate)
        {
            Reread();
            if (_file == PinFile.None) return PinResult.NoPin;
            if (!Valid(token)) return PinResult.Unavailable;
            if (_record is null) return PinResult.Unavailable;
            var record = _record with { LockAfterMinutes = minutes };
            if (!_store.Save(record)) return PinResult.Unavailable;
            _record = record;
            return PinResult.Ok;
        }
    }

    /// <summary>Tray only, after Windows confirmed. Also clears a file that can't be read.</summary>
    public bool RemoveConfirmed()
    {
        bool dropped;
        lock (_gate) dropped = Drop();
        if (dropped) PinRemoved?.Invoke();
        return dropped;
    }

    // Callers hold _gate.
    private bool Drop()
    {
        if (!_store.Delete()) return false;
        _file = PinFile.None;
        _record = null;
        _tokens.Clear();
        EndDevicesLocked();
        _wrong = 0;
        _waitUntil = 0;
        return true;
    }

    // Callers hold _gate.
    private void Reread()
    {
        if (_file != PinFile.Unreadable) return;
        (_file, _record) = _store.Load();
        if (_file == PinFile.None)
        {
            _tokens.Clear();
            EndDevicesLocked();
        }
    }

    // Callers hold _gate.
    private bool Valid(string? token)
    {
        if (token is null || !_tokens.TryGetValue(token, out var last)) return false;
        var minutes = _record?.LockAfterMinutes ?? 0;
        if (minutes > 0 && _clock.GetElapsedTime(last) >= TimeSpan.FromMinutes(minutes))
        {
            _tokens.Remove(token);
            return false;
        }
        return true;
    }

    // Callers hold _gate.
    private string Mint()
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        _tokens[token] = _clock.GetTimestamp();
        return token;
    }

    // Callers hold _gate.
    private int Remaining()
    {
        var now = _clock.GetTimestamp();
        if (_waitUntil <= now) return 0;
        return (int)Math.Ceiling(_clock.GetElapsedTime(now, _waitUntil).TotalSeconds);
    }

    /// <summary>Waits, hashes and counts. The caller holds the checks semaphore and has seen a PIN is set.</summary>
    private async Task<PinAnswer> VerifyAsync(string? pin)
    {
        while (true)
        {
            PinHash held;
            lock (_gate)
            {
                if (_record is null) return new PinAnswer(PinResult.NoPin);
                var wait = Remaining();
                if (wait > 0) return new PinAnswer(PinResult.Waiting, WaitSeconds: wait);
                held = _record.Pin;
            }
            var right = await Task.Run(() => held.Matches(pin!));
            lock (_gate)
            {
                // The record was removed or changed while hashing: the answer follows the record as it is now.
                if (_record is null) return new PinAnswer(PinResult.NoPin);
                if (!ReferenceEquals(_record.Pin, held)) continue;
                if (right)
                {
                    _wrong = 0;
                    _waitUntil = 0;
                    _attempts.ResetAll();
                    return new PinAnswer(PinResult.Ok);
                }
                _wrong++;
                var wait = _wrong < FreeTries ? 0 : Math.Min(30L * (1L << Math.Min(_wrong - FreeTries, 20)), 3600);
                _waitUntil = wait == 0 ? 0 : _clock.GetTimestamp() + (long)(wait * _clock.TimestampFrequency);
                return new PinAnswer(PinResult.WrongPin, WaitSeconds: (int)wait);
            }
        }
    }
}
