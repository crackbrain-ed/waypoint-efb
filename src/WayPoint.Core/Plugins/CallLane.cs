using System.Collections.Concurrent;

namespace WayPoint.Core.Plugins;

internal enum CallEnd
{
    Ended,
    /// <summary>It runs on, on the thread it has; nobody waits for it any more.</summary>
    StillRuns,
    /// <summary>The PC had no time for it: it never began, and never will.</summary>
    NeverBegan,
}

/// <summary>
/// A thread kept ready for the short calls, so that one that never returns holds this thread and not the caller's. One is
/// enough while calls come back; one that does not come back is given up with its call.
/// </summary>
internal sealed class CallLane
{
    private const int Waiting = 0, Running = 1, Withdrawn = 2;
    private static readonly ConcurrentBag<CallLane> Free = [];

    private readonly ManualResetEventSlim _go = new(), _done = new();
    private static readonly Action Nothing = () => { };
    private Action _work = Nothing;
    private int _state;
    private volatile bool _givenUp;

    private CallLane() => new Thread(Loop) { IsBackground = true, Name = "wayPoint plugin calls" }.Start();

    /// <param name="work">Must not throw.</param>
    public static CallEnd Run(Action work, TimeSpan limit)
    {
        var lane = Free.TryTake(out var free) ? free : new CallLane();
        lane._work = work;
        Volatile.Write(ref lane._state, Waiting);
        lane._go.Set();
        if (lane._done.Wait(limit))
        {
            lane._done.Reset();
            Free.Add(lane);
            return CallEnd.Ended;
        }
        var began = Interlocked.CompareExchange(ref lane._state, Withdrawn, Waiting) != Waiting;
        // Its thread ends once the call does.
        lane._givenUp = true;
        lane._go.Set();
        return began ? CallEnd.StillRuns : CallEnd.NeverBegan;
    }

    private void Loop()
    {
        while (true)
        {
            _go.Wait();
            _go.Reset();
            if (Interlocked.CompareExchange(ref _state, Running, Waiting) == Waiting) _work();
            if (_givenUp) return;
            // The call is not held on to while the lane waits.
            _work = Nothing;
            _done.Set();
        }
    }
}
