using System.Diagnostics;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>How long a call into a plugin may take, and how many failures in a row switch its contract off. Placeholder values.</summary>
public sealed record PluginLimits
{
    public TimeSpan SimLoop { get; init; } = TimeSpan.FromMilliseconds(50);
    public TimeSpan Elsewhere { get; init; } = TimeSpan.FromSeconds(10);
    public int FailuresInARow { get; init; } = 3;
    /// <summary>Calls into one contract at the same time. One more is not made.</summary>
    public int AtOnce { get; init; } = 4;
}

/// <summary>What the guard counted of one contract of one plugin since wayPoint started.</summary>
/// <param name="Calls">Calls that reached the plugin.</param>
/// <param name="Failures">Calls that threw, answered nothing or were given up, and one more for each further limit a call stayed out while the plugin was asked again.</param>
/// <param name="Longest">The longest one took, or was waited for.</param>
public sealed record GuardCount(long Calls, long Failures, TimeSpan Longest, bool Off);

/// <summary>
/// Stands before one contract of one plugin. Whatever the plugin does, the caller gets an answer in time: its own, or "can't
/// tell". No answer is kept, so an old one never stands in for a failed call. After some failures in a row the contract is off
/// until wayPoint restarts, and the plugin is not called again.
/// </summary>
internal sealed class PluginGuard(PluginEntry plugin, string contract, PluginLimits limits, TimeProvider clock, Action<string> log)
{
    /// <summary>A call that has not come back.</summary>
    private sealed class Running
    {
        /// <summary>When the plugin was entered; null while the call waits for a thread, which a busy PC may not have.</summary>
        public long? Began;
        /// <summary>Nobody waits for it and it never began: it is not made any more.</summary>
        public bool Dropped;
        /// <summary>Nobody waits for it: it had its time.</summary>
        public bool GivenUp;
        /// <summary>
        /// From when its next limit runs: its latest failure, or its beginning when the core changed its mind and it still has the
        /// time it was given. Once that is over it is a failure, one for each limit however many callers find it still out. Null on the
        /// sim loop: a sample is many of those limits after the one before, so each that finds it out counts.
        /// </summary>
        public (long From, TimeSpan Limit)? Next;
    }

    private sealed class Reply<T> where T : notnull
    {
        public Answer<T>? Said;
        public string? Threw;
        public TimeSpan Took;
    }

    private readonly PluginLimits _limits = limits;
    private readonly object _gate = new();
    private long _calls, _failures;
    private int _inARow;
    private TimeSpan _longest;
    private bool _off;
    private readonly List<Running> _running = [];
    private string? _logged;

    private static Answer<T> TooBusy<T>() where T : notnull => Answer.CantTell<T>("This PC was too busy to ask.");

    public GuardCount Count
    {
        get { lock (_gate) return new(_calls, _failures, _longest, _off); }
    }

    /// <summary>
    /// Short calls on the sim loop, each into its own guard: the caller waits for them, for each never longer than the limit.
    /// They go to the spare thread together. One that hangs is given up alone; those behind it are still made.
    /// </summary>
    /// <returns>An answer for each, in their order.</returns>
    public static Answer<T>[] AskEach<T>(IReadOnlyList<(PluginGuard Guard, Func<Answer<T>> Call)> asked) where T : notnull
    {
        var answers = new Answer<T>[asked.Count];
        List<(int Of, PluginGuard Guard, Running Running, Reply<T> Reply)> turns = [];
        List<Action> calls = [];
        for (var i = 0; i < asked.Count; i++)
        {
            var (guard, call) = asked[i];
            if (guard.Closed<T>(out var running) is { } closed)
            {
                answers[i] = closed;
                continue;
            }
            var reply = new Reply<T>();
            turns.Add((i, guard, running, reply));
            calls.Add(() =>
            {
                var began = Stopwatch.GetTimestamp();
                try { reply.Said = call(); }
                catch (Exception e) { reply.Threw = e.GetType().Name; }
                reply.Took = Stopwatch.GetElapsedTime(began);
                guard.Back(running);
            });
        }
        for (var next = 0; next < turns.Count;)
        {
            var limit = turns[next].Guard._limits.SimLoop;
            var (at, end) = CallLane.Run(calls, next, limit);
            for (; next < at; next++) answers[turns[next].Of] = turns[next].Guard.Judge(turns[next].Reply, turns[next].Reply.Took);
            if (end == CallEnd.StillRuns)
            {
                answers[turns[next].Of] = turns[next].Guard.GivenUp<T>(turns[next].Running, limit);
                next++;
            }
            // Not the plugins' doing, so it is not counted against them.
            else if (end == CallEnd.NeverBegan)
                for (; next < turns.Count; next++)
                {
                    turns[next].Guard.Back(turns[next].Running);
                    answers[turns[next].Of] = TooBusy<T>();
                }
        }
        return answers;
    }

    /// <summary>
    /// A call that reads the PC or the network, or an action. It is never made a second time by itself. Its limit counts from when it
    /// began; one that found no thread in that time is taken back, and is no failure of the plugin.
    /// </summary>
    /// <param name="within">What the contract allows, where that is less than the usual.</param>
    /// <param name="outsideCalls">How many answers from outside the contract lets it wait for, one after another. Each has its own limit, which comes on top.</param>
    /// <param name="kept">Made also while the plugin is switched off: it only reads what wayPoint already holds.</param>
    public async Task<Answer<T>> AskAsync<T>(Func<CancellationToken, Task<Answer<T>>> call, TimeSpan? within, CancellationToken ct, int outsideCalls = 0, bool kept = false) where T : notnull
    {
        ct.ThrowIfCancellationRequested();
        if (Closed<T>(out var running, kept) is { } closed) return closed;
        var limit = (within is { } less && less < _limits.Elsewhere ? less : _limits.Elsewhere) + outsideCalls * PluginOutside.Limit;
        // Not linked to ct: what the plugin does on a cancel must not run on the thread that cancels.
        var stop = new CancellationTokenSource();
        var token = stop.Token;
        var asked = Task.Run(async () =>
        {
            var reply = new Reply<T>();
            if (!Begin(running)) return reply;
            try { reply.Said = await call(token).ConfigureAwait(false); }
            catch (Exception e) { reply.Threw = e.GetType().Name; }
            Back(running);
            return reply;
        }, CancellationToken.None);
        try
        {
            for (var left = limit; ;)
            {
                try
                {
                    var reply = await asked.WaitAsync(left, clock, ct).ConfigureAwait(false);
                    stop.Dispose();
                    return Judge(reply, clock.GetElapsedTime(running.Began!.Value));
                }
                // It catches what the plugin throws, so this is the limit alone.
                catch (TimeoutException)
                {
                    if (Drop(running))
                    {
                        Stop(stop);
                        return TooBusy<T>();
                    }
                    var took = clock.GetElapsedTime(running.Began!.Value);
                    // Whole milliseconds: a wait counts nothing smaller.
                    left = TimeSpan.FromMilliseconds(Math.Ceiling((limit - took).TotalMilliseconds));
                    if (left > TimeSpan.Zero) continue;
                    Stop(stop);
                    return GivenUp<T>(running, took, (clock.GetTimestamp(), limit));
                }
            }
        }
        catch (OperationCanceledException)
        {
            Stop(stop);
            if (!Drop(running))
                lock (_gate) (_calls, running.Next) = (_calls + 1, (running.Began!.Value, limit));
            throw;
        }
    }

    /// <returns>False when nobody waits for the call any more.</returns>
    private bool Begin(Running running)
    {
        var now = clock.GetTimestamp();
        lock (_gate)
        {
            if (running.Dropped) return false;
            running.Began = now;
            return true;
        }
    }

    /// <summary>Takes back a call that has no thread yet. False when it began.</summary>
    private bool Drop(Running running)
    {
        lock (_gate)
        {
            if (running.Began is not null) return false;
            return running.Dropped = _running.Remove(running);
        }
    }

    /// <summary>Tells the plugin, and waits for nothing: what a host service does on a cancel may take its time or throw.</summary>
    private static void Stop(CancellationTokenSource stop) =>
        stop.CancelAsync().ContinueWith(t =>
        {
            _ = t.Exception;
            stop.Dispose();
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    /// <summary>
    /// Why the plugin is not called now; null when it is, and then <paramref name="running"/> is the call to come. A contract
    /// holds as many threads at most as calls are allowed at once, and once one was given up none is added until it is back.
    /// </summary>
    private Answer<T>? Closed<T>(out Running running, bool kept = false) where T : notnull
    {
        running = new();
        if (plugin.Failed is not null) return Answer.CantTell<T>($"{plugin.Name} is not working.");
        // Every call into a plugin comes by here, so none is made that a switch of the pilot's keeps back.
        if (!kept && plugin.Off is { } off) return Answer.CantTell<T>(off);
        lock (_gate)
        {
            if (_off) return Answer.CantTell<T>(plugin.StoppedWords);
            var over = _running.Where(r => r.Next is { } next ? clock.GetElapsedTime(next.From) >= next.Limit : r.GivenUp).ToList();
            foreach (var late in over) (late.GivenUp, late.Next) = (true, late.Next is { } next ? (clock.GetTimestamp(), next.Limit) : null);
            if (over.Count == 0)
            {
                if (_running.Any(r => r.GivenUp)) return LateAnswer<T>();
                // The core asked too much at once: that is not the plugin's failure.
                if (_running.Count >= _limits.AtOnce) return Answer.CantTell<T>($"{plugin.Name} is busy.");
                _running.Add(running);
                return null;
            }
        }
        Failed("still busy");
        return LateAnswer<T>();
    }

    private Answer<T> LateAnswer<T>() where T : notnull => Answer.Missed<T>($"{plugin.Name} didn't answer.", new(NoAnswerReason.Timeout));

    private void Back(Running running)
    {
        lock (_gate) _running.Remove(running);
    }

    private Answer<T> Judge<T>(Reply<T> reply, TimeSpan took) where T : notnull
    {
        lock (_gate)
        {
            _calls++;
            if (took > _longest) _longest = took;
            if (reply.Said is not null) _inARow = 0;
        }
        if (reply.Said is { } said) return said;
        Failed(reply.Threw ?? "no answer");
        return Answer.CantTell<T>($"{plugin.Name} could not answer.");
    }

    private Answer<T> GivenUp<T>(Running running, TimeSpan took, (long From, TimeSpan Limit)? next = null) where T : notnull
    {
        lock (_gate)
        {
            _calls++;
            if (took > _longest) _longest = took;
            (running.GivenUp, running.Next) = (true, next);
        }
        Failed("no answer in time");
        return LateAnswer<T>();
    }

    /// <param name="kind">For the log: an exception's type, never its text, which may hold a path or a key.</param>
    private void Failed(string kind)
    {
        string? line = null;
        lock (_gate)
        {
            _failures++;
            var now = ++_inARow >= _limits.FailuresInARow && !_off;
            _off |= now;
            // One line for a kind of failure, not one a second; and one when it is over with it.
            if (now) line = $"Plugin {plugin.Id}: {contract} is off until wayPoint restarts, after {_inARow} failures in a row ({kind}).";
            else if (!_off && _logged != kind) line = $"Plugin {plugin.Id}: {contract} failed ({kind}).";
            _logged = kind;
        }
        if (line is not null) log(line);
    }
}
