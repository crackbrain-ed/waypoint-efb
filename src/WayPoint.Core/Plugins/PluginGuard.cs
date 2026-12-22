using System.Diagnostics;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>How long a call into a plugin may take, and how many failures in a row switch its contract off. Placeholder values.</summary>
public sealed record PluginLimits
{
    public TimeSpan SimLoop { get; init; } = TimeSpan.FromMilliseconds(50);
    public TimeSpan Elsewhere { get; init; } = TimeSpan.FromSeconds(10);
    public int FailuresInARow { get; init; } = 3;
}

/// <summary>What the guard counted of one contract of one plugin since wayPoint started.</summary>
/// <param name="Calls">Calls that reached the plugin.</param>
/// <param name="Failures">Calls that threw, answered nothing or were given up, and those not made while an earlier one still ran.</param>
/// <param name="Longest">The longest anyone waited for one.</param>
public sealed record GuardCount(long Calls, long Failures, TimeSpan Longest, bool Off);

/// <summary>
/// Stands before one contract of one plugin. Whatever the plugin does, the caller gets an answer in time: its own, or "can't
/// tell". No answer is kept, so an old one never stands in for a failed call. After some failures in a row the contract is off
/// until wayPoint restarts, and the plugin is not called again.
/// </summary>
internal sealed class PluginGuard(PluginEntry plugin, string contract, PluginLimits limits, TimeProvider clock, Action<string> log)
{
    /// <summary>A call nobody waits for any more, which may still run.</summary>
    private sealed class Left
    {
        public volatile bool Over;
        /// <summary>The time it had: until then its running on is no failure, as when the core changed its mind.</summary>
        public (long Began, TimeSpan Limit) Had;
    }

    private sealed class Reply<T> where T : notnull
    {
        public Answer<T>? Said;
        public string? Threw;
    }

    private readonly object _gate = new();
    private long _calls, _failures;
    private int _inARow;
    private TimeSpan _longest;
    private bool _off;
    private Left? _left;
    private string? _logged;

    public GuardCount Count
    {
        get { lock (_gate) return new(_calls, _failures, _longest, _off); }
    }

    /// <summary>A short call on the sim loop: the caller waits for it, never longer than the limit.</summary>
    public Answer<T> Ask<T>(Func<Answer<T>> call) where T : notnull
    {
        if (Closed<T>() is { } closed) return closed;
        var (reply, left, began) = (new Reply<T>(), new Left(), Stopwatch.GetTimestamp());
        var end = CallLane.Run(() =>
        {
            try { reply.Said = call(); }
            catch (Exception e) { reply.Threw = e.GetType().Name; }
            left.Over = true;
        }, limits.SimLoop);
        var took = Stopwatch.GetElapsedTime(began);
        return end switch
        {
            CallEnd.Ended => Judge(reply, took),
            CallEnd.StillRuns => GivenUp<T>(left, took),
            // Not the plugin's doing, so it is not counted against it.
            _ => Answer.CantTell<T>("This PC was too busy to ask."),
        };
    }

    /// <summary>A call that reads the PC or the network, or an action. It is never made a second time by itself.</summary>
    /// <param name="within">What the contract allows, where that is less than the usual.</param>
    public async Task<Answer<T>> AskAsync<T>(Func<CancellationToken, Task<Answer<T>>> call, TimeSpan? within, CancellationToken ct) where T : notnull
    {
        ct.ThrowIfCancellationRequested();
        if (Closed<T>() is { } closed) return closed;
        var limit = within is { } less && less < limits.Elsewhere ? less : limits.Elsewhere;
        var began = clock.GetTimestamp();
        var left = new Left { Had = (began, limit) };
        // Not linked to ct: what the plugin does on a cancel must not run on the thread that cancels.
        var stop = new CancellationTokenSource();
        var token = stop.Token;
        var asked = Task.Run(async () =>
        {
            var reply = new Reply<T>();
            try { reply.Said = await call(token).ConfigureAwait(false); }
            catch (Exception e) { reply.Threw = e.GetType().Name; }
            left.Over = true;
            return reply;
        }, CancellationToken.None);
        try
        {
            var reply = await asked.WaitAsync(limit, clock, ct).ConfigureAwait(false);
            stop.Dispose();
            return Judge(reply, clock.GetElapsedTime(began));
        }
        // It catches what the plugin throws, so this is the limit alone.
        catch (TimeoutException)
        {
            Stop(stop);
            return GivenUp<T>(left, clock.GetElapsedTime(began));
        }
        catch (OperationCanceledException)
        {
            Stop(stop);
            lock (_gate) (_calls, _left) = (_calls + 1, left);
            throw;
        }
    }

    /// <summary>Tells the plugin, and waits for nothing: its own callbacks may hang or throw.</summary>
    private static void Stop(CancellationTokenSource stop) =>
        stop.CancelAsync().ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private Answer<T>? Closed<T>() where T : notnull
    {
        if (plugin.Failed is not null) return Answer.CantTell<T>($"{plugin.Name} is not working.");
        lock (_gate)
        {
            if (_off) return Answer.CantTell<T>(plugin.StoppedWords);
            if (_left is not { Over: false } left) return null;
            if (left.Had is { Limit: var limit, Began: var began } && clock.GetElapsedTime(began) < limit) return Answer.CantTell<T>($"{plugin.Name} is busy.");
        }
        // One thread at most hangs in a contract: the plugin is not asked again before it has come back.
        return Fail<T>("still busy", $"{plugin.Name} did not answer in time.");
    }

    private Answer<T> Judge<T>(Reply<T> reply, TimeSpan took) where T : notnull
    {
        lock (_gate)
        {
            _calls++;
            if (took > _longest) _longest = took;
            if (reply.Said is not null) _inARow = 0;
        }
        return reply.Said ?? Fail<T>(reply.Threw ?? "no answer", $"{plugin.Name} could not answer.");
    }

    private Answer<T> GivenUp<T>(Left left, TimeSpan took) where T : notnull
    {
        lock (_gate)
        {
            _calls++;
            if (took > _longest) _longest = took;
            _left = left;
        }
        return Fail<T>("no answer in time", $"{plugin.Name} did not answer in time.");
    }

    /// <param name="kind">For the log: an exception's type, never its text, which may hold a path or a key.</param>
    private Answer<T> Fail<T>(string kind, string reason) where T : notnull
    {
        string? line = null;
        lock (_gate)
        {
            _failures++;
            var now = ++_inARow >= limits.FailuresInARow && !_off;
            _off |= now;
            // One line for a kind of failure, not one a second; and one when it is over with it.
            if (now) line = $"Plugin {plugin.Id}: {contract} is off until wayPoint restarts, after {_inARow} failures in a row ({kind}).";
            else if (!_off && _logged != kind) line = $"Plugin {plugin.Id}: {contract} failed ({kind}).";
            _logged = kind;
        }
        if (line is not null) log(line);
        return Answer.CantTell<T>(reason);
    }
}
