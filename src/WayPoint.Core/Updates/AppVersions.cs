namespace WayPoint.Core.Updates;

/// <summary>A version the list has held, and the day it was first seen, in UTC.</summary>
public sealed record SeenVersion(string Version, DateOnly Day);

/// <param name="Version">The newest one.</param>
/// <param name="Seen">The versions seen lately, newest last.</param>
public sealed record ListedApp(string Version, IReadOnlyList<SeenVersion> Seen);

/// <summary>The list of the apps' newest versions, by the app's id.</summary>
/// <param name="Made">The day it was made, in UTC.</param>
public sealed record AppVersionList(DateOnly Made, IReadOnlyDictionary<string, ListedApp> Apps)
{
    /// <summary>Too old to say anything.</summary>
    /// <param name="today">In UTC.</param>
    public bool TooOld(DateOnly today) => today.DayNumber - Made.DayNumber > AppVersions.OldAfterDays;
}

/// <summary>
/// Holds the last list that was read, and asks for it 60 s after the start and then every 6 h, never during a flight. A look that
/// fails is silent and leaves the list as it was. The list is kept in the data folder and read again at the next start, by the loop
/// itself: no window waits for it.
/// </summary>
public sealed class AppVersions : IAsyncDisposable
{
    public static readonly TimeSpan First = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan Every = TimeSpan.FromHours(6);
    /// <summary>How often it is seen whether a look is due: one that a flight or the switch put off comes this much later.</summary>
    public static readonly TimeSpan Again = TimeSpan.FromMinutes(1);
    /// <summary>A newer version is told this many days, by the date in UTC, after a version higher than the pilot's was first seen.</summary>
    public const int WaitDays = 1;
    /// <summary>A list older than this says nothing.</summary>
    public const int OldAfterDays = 14;

    private readonly IAppVersionsSource? _source;
    private readonly string _file;
    private readonly Func<bool> _flightOpen, _on;
    private readonly TimeProvider _time;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;
    private volatile AppVersionList? _list;
    /// <summary>When the last look was; null when one is due.</summary>
    private long? _looked;

    /// <param name="source">Null: nothing is read, as on the fake sim.</param>
    /// <param name="file">Where the list is kept.</param>
    /// <param name="on">The pilot's switch. Off: nothing is asked. On again: the next look is at most a minute away.</param>
    public AppVersions(IAppVersionsSource? source, string file, Func<bool> flightOpen, Func<bool> on, TimeProvider time, Action<string> log)
    {
        (_source, _file, _flightOpen, _on, _time, _log) = (source, file, flightOpen, on, time, log);
    }

    /// <summary>The last list that was read, however old; null when there is none, and in the first moment after the start. Who compares looks at its age.</summary>
    public AppVersionList? List => _list;

    /// <summary>Another list is there: the kept one, or one that was read. Raised on the thread of the looks.</summary>
    public event Action? Changed;

    public void Start()
    {
        if (_source is null) return;
        _loop = Task.Run(async () =>
        {
            try
            {
                if (Kept() is { } kept) Take(kept);
                for (var wait = First; ; wait = Again)
                {
                    await Task.Delay(wait, _time, _stop.Token);
                    await LookAsync(_stop.Token);
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    /// <summary>One look, when it is due and nothing speaks against it. The loop alone calls it, one after the other.</summary>
    public async Task LookAsync(CancellationToken ct)
    {
        if (_source is null) return;
        if (!_on())
        {
            _looked = null;
            return;
        }
        if (_flightOpen() || _looked is { } last && _time.GetElapsedTime(last) < Every) return;
        // It counts whatever comes of it: one that fails waits for the next like any other.
        _looked = _time.GetTimestamp();
        try
        {
            if (await _source.ReadAsync(ct) is not { } json || Checked(json, "the list") is not { } list) return;
            Take(list);
            await File.WriteAllBytesAsync(_file + ".tmp", json, ct);
            File.Move(_file + ".tmp", _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log($"App versions: the list was not kept ({e.GetType().Name})."); }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested) { _log($"App versions: the look failed ({e.GetType().Name})."); }
    }

    private void Take(AppVersionList list)
    {
        _list = list;
        Changed?.Invoke();
    }

    /// <summary>What is on disk is checked like what comes from outside. A file that can't be used is no list, and the start goes on.</summary>
    private AppVersionList? Kept()
    {
        try
        {
            if (!Path.Exists(_file)) return null;
            using var stream = File.OpenRead(_file);
            var bytes = new byte[AppVersionsFile.MaxBytes + 1];
            return Checked(bytes.AsMemory(0, stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false)), "the kept list");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log($"App versions: the kept list could not be read ({e.GetType().Name}).");
            return null;
        }
    }

    /// <param name="which">Which list the log speaks of.</param>
    private AppVersionList? Checked(ReadOnlyMemory<byte> json, string which)
    {
        if (AppVersionsFile.Parse(json) is not { } list)
        {
            _log($"App versions: {which} was not understood.");
            return null;
        }
        // Both days are of UTC. One day ahead is a clock that is a little behind.
        if (list.Made.DayNumber - DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime).DayNumber <= 1) return list;
        _log($"App versions: {which} was made on a later day than today and is not used.");
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }
}
