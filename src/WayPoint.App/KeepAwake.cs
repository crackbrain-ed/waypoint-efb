using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using WayPoint.Core.Session;

namespace WayPoint.App;

public interface IKeepAwake : IDisposable
{
    void Hold(bool on);
}

/// <summary>
/// Asks Windows not to fall asleep by itself; the screen may turn off. Windows binds the hold to the thread that asked and
/// drops it with that thread, so every call is made on one thread that lives as long as this object.
/// </summary>
public sealed class WindowsKeepAwake : IKeepAwake
{
    internal const uint Continuous = 0x80000000;
    internal const uint SystemRequired = 0x00000001;

    private readonly BlockingCollection<Action> _calls = [];
    private readonly Thread _thread;

    public WindowsKeepAwake()
    {
        _thread = new Thread(() =>
        {
            foreach (var call in _calls.GetConsumingEnumerable()) call();
            _ = SetThreadExecutionState(Continuous);
        })
        { IsBackground = true, Name = "Keep awake" };
        _thread.Start();
    }

    public void Hold(bool on) => _calls.Add(() => _ = SetThreadExecutionState(on ? Continuous | SystemRequired : Continuous));

    /// <summary>What Windows holds for the thread now: without the continuous flag a call answers that and changes nothing lasting.</summary>
    internal uint Probe()
    {
        var answer = new TaskCompletionSource<uint>();
        _calls.Add(() => answer.SetResult(SetThreadExecutionState(SystemRequired)));
        return answer.Task.GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _calls.CompleteAdding();
        _thread.Join();
        _calls.Dispose();
    }

    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
}

/// <summary>On the fake source nothing is held.</summary>
public sealed class FakeKeepAwake : IKeepAwake
{
    public List<bool> Calls { get; } = [];
    public void Hold(bool on) => Calls.Add(on);
    public void Dispose() { }
}

/// <summary>Watches the snapshots and holds the PC awake while the flight calls for it.</summary>
public sealed class KeepAwakeService(SnapshotHub hub, Func<bool> on, IKeepAwake awake, Action<string> log) : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;
    private bool _held;

    public void Start()
    {
        var channel = hub.Subscribe();
        _loop = Task.Run(async () =>
        {
            try
            {
                await foreach (var snapshot in channel.Reader.ReadAllAsync(_stop.Token)) Look(snapshot);
            }
            catch (OperationCanceledException) { }
            finally { hub.Unsubscribe(channel); }
        });
    }

    public void Look(Snapshot snapshot)
    {
        var wanted = KeepAwakeRule.Wanted(snapshot, on(), snapshot.Now);
        if (wanted == _held) return;
        awake.Hold(_held = wanted);
        log(wanted ? "Keeping the PC awake." : "No longer keeping the PC awake.");
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
        awake.Dispose();
    }
}
