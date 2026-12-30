using System.Diagnostics;

namespace WayPoint.App;

public enum HandAnswer { Taken, Busy, Silent }

/// <summary>The mark of the one wayPoint on this PC that starts, presses and sends. Nobody else may hold it at the same time.</summary>
public interface IHandMark : IDisposable
{
    /// <returns>True: it is held here now.</returns>
    bool Take();
    bool Free { get; }
    void Give();
    /// <summary>Another wayPoint asks the holder for it, with true for its own flight back. It is given within the call, or the answer is false.</summary>
    Func<bool, Task<bool>>? Asked { get; set; }
    Task<HandAnswer> AskAsync(CancellationToken ct);
    /// <summary>Asks for the own flight back. Nothing is waited for.</summary>
    void AskBack();
}

/// <summary>A named object of Windows, there as long as its holder has it open: it goes with the holder's process, however that ends.</summary>
public sealed class HandMark : IHandMark
{
    /// <summary>The same for every wayPoint of this Windows session. It names no folder and no user.</summary>
    public const string Name = "wayPoint-has-the-hand";
    private static readonly TimeSpan AnswersWithin = TimeSpan.FromSeconds(5), LooksEvery = TimeSpan.FromMilliseconds(50);

    private readonly object _gate = new();
    private readonly string _name;
    private EventWaitHandle? _asked, _askedBack, _refused;
    private readonly List<RegisteredWaitHandle> _hears = [];
    private EventWaitHandle? _mark;
    private bool _over;

    public HandMark(string name)
    {
        _name = $@"Local\{name}";
        Reach();
    }

    /// <summary>One that could not be opened belonged to a wayPoint with more rights, and may be gone with it.</summary>
    private void Reach()
    {
        lock (_gate)
        {
            if (_over) return;
            _asked ??= Open("-asked", out _);
            _askedBack ??= Open("-asked-back", out _);
            _refused ??= Open("-refused", out _);
        }
    }

    public Func<bool, Task<bool>>? Asked { get; set; }

    // One made by a wayPoint with administrator rights can't be opened: it is there all the same.
    private EventWaitHandle? Open(string end, out bool made)
    {
        made = false;
        try { return new(false, EventResetMode.AutoReset, _name + end, out made); }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException) { return null; }
    }

    public bool Take()
    {
        lock (_gate)
        {
            if (_mark is not null || _over) return !_over;
            var mark = Open("", out var made);
            if (!made)
            {
                mark?.Dispose();
                return false;
            }
            _mark = mark;
            Reach();
            // What was asked of the holder before is not asked of this one.
            foreach (var (asks, back) in new[] { (_asked, false), (_askedBack, true) })
            {
                if (asks is null) continue;
                asks.Reset();
                _hears.Add(ThreadPool.RegisterWaitForSingleObject(asks, (_, _) => _ = Heard(back), null, Timeout.Infinite, executeOnlyOnce: false));
            }
            return true;
        }
    }

    public bool Free
    {
        get
        {
            try
            {
                if (!EventWaitHandle.TryOpenExisting(_name, out var held)) return true;
                held.Dispose();
                return false;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { return false; }
        }
    }

    public void Give()
    {
        lock (_gate)
        {
            foreach (var hears in _hears) hears.Unregister(null);
            _hears.Clear();
            _mark?.Dispose();
            _mark = null;
        }
    }

    private async Task Heard(bool back)
    {
        if (Asked is { } asked && !await asked(back) && !back) _refused?.Set();
    }

    public async Task<HandAnswer> AskAsync(CancellationToken ct)
    {
        Reach();
        _refused?.Reset();
        _asked?.Set();
        for (var began = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(began) < AnswersWithin; await Task.Delay(LooksEvery, ct))
        {
            if (Take()) return HandAnswer.Taken;
            if (_refused?.WaitOne(0) == true) return HandAnswer.Busy;
        }
        _asked?.Reset();
        return HandAnswer.Silent;
    }

    public void AskBack()
    {
        Reach();
        _askedBack?.Set();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Give();
            _over = true;
        }
        foreach (var named in new[] { _asked, _askedBack, _refused }) named?.Dispose();
    }
}
