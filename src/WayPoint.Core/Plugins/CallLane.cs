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

    /// <summary>How often this thread handed calls over: that change of threads is nearly all a short call costs it.</summary>
    [ThreadStatic] internal static long Handed;

    private readonly ManualResetEventSlim _go = new(), _done = new();
    private Batch? _batch;

    private readonly Thread _thread;

    internal CallLane()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "wayPoint plugin calls" };
        _thread.Start();
    }

    /// <summary>Its thread has ended.</summary>
    internal bool Ended => !_thread.IsAlive;

    /// <summary>What was handed over, and how far it is. The caller and the thread both look at it, under its lock.</summary>
    internal sealed class Batch(IReadOnlyList<Action> calls, int first)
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
        Handed++;
        lane.Give(batch);
        while (true)
        {
            var left = batch.Left(limit);
            if (lane.Done(left > TimeSpan.Zero ? (int)Math.Ceiling(left.TotalMilliseconds) : 0))
            {
                Free.Add(lane);
                return (calls.Count, CallEnd.Ended);
            }
            if (batch.Stop(limit) is not { } stopped) continue;
            lane.Retire(batch);
            return stopped;
        }
    }

    internal void Give(Batch batch)
    {
        Volatile.Write(ref _batch, batch);
        _go.Set();
    }

    internal bool Done(int milliseconds)
    {
        if (!_done.Wait(milliseconds)) return false;
        _done.Reset();
        return true;
    }

    /// <summary>
    /// The lane is not used again, and its thread ends once the call does. It may have come back in the very moment it was
    /// given up, and wait for more: so it is woken once more, to find what was stopped.
    /// </summary>
    internal void Retire(Batch stopped) => Give(stopped);

    private void Loop()
    {
        while (true)
        {
            _go.Wait();
            _go.Reset();
            if (!Next()) return;
            _done.Set();
        }
    }

    /// <summary>Taken out before it is run, so the calls are not held on to while the lane waits, and none given since is lost.</summary>
    private bool Next() => Interlocked.Exchange(ref _batch, null)!.Run();
}
