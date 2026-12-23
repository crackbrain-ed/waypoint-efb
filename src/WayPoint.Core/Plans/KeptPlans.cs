using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace WayPoint.Core.Plans;

/// <summary>What there is of the plan kept with a flight.</summary>
public enum KeptState
{
    /// <summary>No plan is kept with the flight.</summary>
    None,
    Read,
    /// <summary>One is kept, and it is no plan: it never will be read.</summary>
    Broken,
    /// <summary>One is kept, and its planner can't read it now. That is not "no plan": nothing worked out without it is saved.</summary>
    NotNow,
}

public readonly record struct KeptPlan(KeptState State, PlanSummary? Plan = null)
{
    public static KeptPlan None => new(KeptState.None);
    public static KeptPlan Broken => new(KeptState.Broken);
    public static KeptPlan NotNow => new(KeptState.NotNow);
    public static KeptPlan Of(PlanSummary plan) => new(KeptState.Read, plan);

    public bool Unread => State == KeptState.NotNow;
}

/// <summary>
/// The plans kept with flights, read once and held by flight and document. "Not now" is never held: it is asked for again at a
/// later look. One is read at a time, and after a failure none of that planner for a while. Used from any thread. Each is read by the planner of its
/// flight, and by no other.
/// </summary>
public sealed class KeptPlans(PluginPlans planners, TimeProvider clock)
{
    /// <summary>The latest ones looked at. Placeholder values, this and the next.</summary>
    internal const int Most = 16;
    internal static readonly TimeSpan Rest = TimeSpan.FromSeconds(5);

    private readonly record struct Key(string Flight, string Document);

    private readonly object _gate = new();
    /// <summary>The one looked at last at the end.</summary>
    private readonly List<(Key Key, KeptPlan Plan)> _held = [];
    private readonly HashSet<Key> _asked = [];
    private Task _reading = Task.CompletedTask;
    /// <summary>When each planner failed last: one that failed holds no other's plans back.</summary>
    private readonly Dictionary<PluginPlans, long> _failedAt = [];
    private Action? _answered;

    /// <summary>From now on no look waits for the planner. A look at a plan that is still to be read gives "not now", and this is called once the reading is over.</summary>
    public void Behind(Action answered) { lock (_gate) _answered = answered; }

    /// <summary>This planner failed just now, so it is not asked, or it reads nothing more until wayPoint restarts.</summary>
    public bool RestingFor(string? planner) => Off(planners.By(planner));

    private bool Failing(PluginPlans its) => _failedAt.TryGetValue(its, out var at) && clock.GetElapsedTime(at) < Rest;

    /// <summary>The reading under way; null when there is none.</summary>
    public Task? Reading
    {
        get { lock (_gate) return _reading.IsCompleted ? null : _reading; }
    }

    private Task? _missed;

    /// <summary>
    /// The reading that a look since the last call was too early for; null when each had its answer. Taken on the thread that
    /// looks, so a reading that is over by now is not missed.
    /// </summary>
    public Task? TakeMissed()
    {
        lock (_gate)
        {
            var missed = _missed;
            _missed = null;
            return missed;
        }
    }

    /// <summary>The plan of this flight, as it was read before or live.</summary>
    public void Keep(string flight, string document, PlanSummary plan)
    {
        lock (_gate) Hold(KeyOf(flight, document), KeptPlan.Of(plan));
    }

    /// <param name="by">The flight's planner.</param>
    public KeptPlan Look(string flight, string document, string? by)
    {
        var its = planners.By(by);
        var key = KeyOf(flight, document);
        Task reading;
        lock (_gate)
        {
            if (Held(key) is { } held) return held;
            if (its.KeptOff || Failing(its)) return KeptPlan.NotNow;
            if (_asked.Add(key)) _reading = ReadAsync(_reading, key, document, its);
            if (_answered is not null)
            {
                _missed = _reading;
                return KeptPlan.NotNow;
            }
            reading = _reading;
        }
        reading.GetAwaiter().GetResult();
        lock (_gate) return Held(key) ?? KeptPlan.NotNow;
    }

    private async Task ReadAsync(Task before, Key key, string document, PluginPlans its)
    {
        await Task.Yield();
        // Whatever became of the one before, this one has its turn.
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        KeptPlan read;
        try { read = Off(its) ? KeptPlan.NotNow : await its.KeptAsync(document).ConfigureAwait(false); }
        // What the plugin gave can throw while it is held to the limits.
        catch (Exception) { read = KeptPlan.NotNow; }
        Action? answered = null;
        lock (_gate)
        {
            _asked.Remove(key);
            if (!read.Unread)
            {
                _failedAt.Remove(its);
                Hold(key, read);
            }
            else if (!Failing(its) && !its.KeptOff) _failedAt[its] = clock.GetTimestamp();
            if (_asked.Count == 0) answered = _answered;
        }
        answered?.Invoke();
    }

    private bool Off(PluginPlans its) { lock (_gate) return its.KeptOff || Failing(its); }

    private KeptPlan? Held(Key key)
    {
        var at = _held.FindIndex(h => h.Key == key);
        return at < 0 ? null : Hold(key, _held[at].Plan);
    }

    private KeptPlan Hold(Key key, KeptPlan plan)
    {
        _held.RemoveAll(h => h.Key == key);
        _held.Add((key, plan));
        if (_held.Count > Most) _held.RemoveAt(0);
        return plan;
    }

    /// <summary>The document itself is long, so it is held by its hash.</summary>
    private static Key KeyOf(string flight, string document) => new(flight, Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(document.AsSpan()))));
}
