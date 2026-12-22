using System.Collections.Concurrent;
using System.Diagnostics;

namespace WayPoint.Core.Plugins;

internal enum CallEnd
{
    /// <summary>All of them came back.</summary>
    Ended,
    /// <summary>One had its time and runs on, on the thread it has; nobody waits for it any more.</summary>
    StillRuns,
    /// <summary>The PC had no time for the next one: it never began, and never will.</summary>
    NeverBegan,
}

/// <summary>
/// A thread kept ready for the short calls, so that one that never returns holds this thread and not the caller's. One is
/// enough while calls come back; one that does not come back is given up with its call. Several calls are handed over at
/// once, because the handing over costs more than a short call does.
/// </summary>
internal sealed class CallLane
{
    private static readonly ConcurrentBag<CallLane> Free = [];

    private readonly ManualResetEventSlim _go = new(), _done = new();
    private Batch? _batch;

    private CallLane() => new Thread(Loop) { IsBackground = true, Name = "wayPoint plugin calls" }.Start();

    /// <summary>What was handed over, and how far it is. The caller and the thread both look at it, under its lock.</summary>
    private sealed class Batch(IReadOnlyList<Action> calls, int first)
    {
        private int _at = first;
        private bool _began, _stopped;
        private long _since = Stopwatch.GetTimestamp();

        /// <returns>False when the caller had stopped waiting.</returns>
        public bool Run()
        {
            while (true)
            {
                lock (this)
                {
                    if (_stopped) return false;
                    if (_at == calls.Count) return true;
                    (_began, _since) = (true, Stopwatch.GetTimestamp());
                }
                calls[_at]();
                lock (this) (_at, _began, _since) = (_at + 1, false, Stopwatch.GetTimestamp());
            }
        }

        /// <summary>How long the one that is on still has.</summary>
        public TimeSpan Left(TimeSpan limit)
        {
            lock (this) return limit - Stopwatch.GetElapsedTime(_since);
        }

        /// <summary>No call after this one begins. Null when the one that is on still has time.</summary>
        public (int At, CallEnd End)? Stop(TimeSpan limit)
        {
            lock (this)
            {
                if (_at < calls.Count && Stopwatch.GetElapsedTime(_since) < limit) return null;
                _stopped = true;
                return (_at, _at == calls.Count ? CallEnd.Ended : _began ? CallEnd.StillRuns : CallEnd.NeverBegan);
            }
        }
    }

    /// <summary>Makes the calls from <paramref name="first"/> on, one after the other, and waits for each no longer than the limit.</summary>
    /// <param name="calls">Must not throw.</param>
    /// <returns>The first call that did not come back, and why; behind the last one when all did.</returns>
    public static (int At, CallEnd End) Run(IReadOnlyList<Action> calls, int first, TimeSpan limit)
    {
        var lane = Free.TryTake(out var free) ? free : new CallLane();
        var batch = new Batch(calls, first);
        Volatile.Write(ref lane._batch, batch);
        lane._go.Set();
        while (true)
        {
            var left = batch.Left(limit);
            if (lane._done.Wait(left > TimeSpan.Zero ? (int)Math.Ceiling(left.TotalMilliseconds) : 0))
            {
                lane._done.Reset();
                Free.Add(lane);
                return (calls.Count, CallEnd.Ended);
            }
            // The lane is not used again: its thread ends once the call does.
            if (batch.Stop(limit) is { } stopped) return stopped;
        }
    }

    private void Loop()
    {
        while (true)
        {
            _go.Wait();
            _go.Reset();
            if (!Volatile.Read(ref _batch)!.Run()) return;
            // The calls are not held on to while the lane waits.
            _batch = null;
            _done.Set();
        }
    }
}
