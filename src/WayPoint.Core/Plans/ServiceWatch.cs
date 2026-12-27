using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>
/// When each service at the stand and the pushback began and ended, from what the ground handling says at each sample, and the
/// phases of the loading program beside it. It only listens. A moment is kept where the turn was seen; any other stays empty.
/// </summary>
public sealed class ServiceWatch
{
    /// <summary>A turn counts as seen when the look before it is no older than this.</summary>
    private static readonly TimeSpan Near = TimeSpan.FromSeconds(10);
    /// <summary>The same for the loading program, which is asked every 5 seconds: its moments are that much less exact.</summary>
    private static readonly TimeSpan NearPhase = TimeSpan.FromSeconds(30);
    /// <summary>After a restart the sim and its services are the same ones when no more time than this has passed: it takes longer to close and load a sim.</summary>
    public static readonly TimeSpan SameRun = TimeSpan.FromMinutes(5);
    /// <summary>A phase is a word from outside.</summary>
    public const int PhaseLength = 40, MaxPhases = 12;

    /// <summary>What each service was at when it was last known. An empty answer changes nothing here: it is no state.</summary>
    private readonly Dictionary<StandService, (HandlingState State, DateTimeOffset At)> _known = [];
    private DateTimeOffset? _answered;
    private (string Name, DateTimeOffset At)? _phase;

    /// <summary>The sim closed or its flight was replaced: what the handling said before says nothing about what comes. The loading program goes on.</summary>
    public void Forget()
    {
        _known.Clear();
        _answered = null;
    }

    /// <summary>What has ended by the time of a restart stays as it is.</summary>
    public static IReadOnlyList<ServiceRow> Ended(IReadOnlyList<ServiceRow> rows) => Each(rows, r => r.To is null ? r : r with { Final = true });

    /// <summary>
    /// For an aircraft that has not moved, at the first sample after a restart: what was kept before it stays only when the sim was read
    /// a moment ago. After longer the sim may have been closed and opened again, and its services are others.
    /// </summary>
    public static IReadOnlyList<ServiceRow> SameVisit(IReadOnlyList<ServiceRow> rows, DateTimeOffset? asOf, DateTimeOffset at) =>
        Within(asOf, at, SameRun) ? rows : [.. rows.Where(r => r.From > asOf)];

    /// <summary>
    /// A sim that is gone takes its services with it: what has ended stays as it is, and when one ends after that is not the end
    /// of what began before. The loading program's phases go on.
    /// </summary>
    public static IReadOnlyList<ServiceRow> Cut(IReadOnlyList<ServiceRow> rows) => Each(rows, r =>
        r.Source != ServiceSource.Handling ? r : r.To is null ? r with { From = null } : r with { Final = true });

    /// <param name="asOf">When the sim was last read before wayPoint stopped; null when it was not.</param>
    /// <param name="again">The aircraft has not moved since a restart: a service that is over and is seen to start again gets that run's times.</param>
    /// <returns>The same list when nothing changed.</returns>
    public IReadOnlyList<ServiceRow> Look(IReadOnlyList<ServiceRow> rows, HandlingStatus? said, DateTimeOffset at, DateTimeOffset? asOf = null, bool again = false)
    {
        if (said is null) return rows;
        var followed = Within(_answered, at, Near);
        _answered = at;
        foreach (var (service, state) in new[]
        {
            (StandService.Boarding, said.Boarding), (StandService.Fuel, said.Refuel),
            (StandService.Catering, said.Catering), (StandService.Pushback, said.Pushback),
        })
        {
            if (state is not { } now) continue;
            var before = _known.TryGetValue(service, out var known) ? known : ((HandlingState State, DateTimeOffset At)?)null;
            _known[service] = (now, at);
            if (before?.State == now) continue;
            var row = rows.FirstOrDefault(r => r.Source == ServiceSource.Handling && r.Service == service);
            // Begun before this could look. Still running a moment later, it goes on; else when it ended was not seen, and what comes is another run.
            if (before is null && row is { To: null })
            {
                rows = Put(rows, row, now != HandlingState.Running ? row with { From = null, Final = true }
                    : Within(asOf, at, SameRun) ? row : row with { From = null });
                continue;
            }
            // The first start stays. One that was running when it was first looked at has none, and never gets a later one.
            if (now == HandlingState.Running)
            {
                DateTimeOffset? start = Within(before?.At, at, Near) ? at : null;
                if (row is null) rows = [.. rows, new(ServiceSource.Handling, service, start, null)];
                else if (row.Final && again && start is not null) rows = Put(rows, row, new(ServiceSource.Handling, service, start, null));
            }
            // Only "done" is an end. Back at the start, or no state, is none: "done" lasts seconds and can be missed. The empty
            // answers a program gives between running and done do not hide the turn, as long as it went on answering.
            else if (now == HandlingState.Done && before is not null)
            {
                DateTimeOffset? end = followed ? at : null;
                if (row is null) rows = [.. rows, new(ServiceSource.Handling, service, null, end)];
                else if (end is not null && !row.Final) rows = Put(rows, row, row with { To = end });
            }
        }
        return rows;
    }

    /// <summary>One row for each phase the program came into: its first start and its last end. The phase it was in when first asked has none.</summary>
    /// <param name="asOf">As for the services.</param>
    /// <returns>The same list when nothing changed.</returns>
    public IReadOnlyList<ServiceRow> Look(IReadOnlyList<ServiceRow> rows, LoadingStatus? said, DateTimeOffset at, DateTimeOffset? asOf = null)
    {
        if (said?.Phase is not { Length: > 0 } phase) return rows;
        if (phase.Length > PhaseLength) phase = phase[..PhaseLength];
        var before = _phase;
        _phase = (phase, at);
        // One that was open before a restart goes on only when it is still said a moment later.
        if (before is null)
            return Each(rows, r => r is { Source: ServiceSource.Loading, To: null } && (r.Phase != phase || !Within(asOf, at, SameRun)) ? r with { Final = true } : r);
        if (before.Value.Name == phase || !Within(before.Value.At, at, NearPhase)) return rows;
        ServiceRow? Of(string name) => rows.FirstOrDefault(r => r.Source == ServiceSource.Loading && r.Phase == name);
        if (Of(before.Value.Name) is { Final: false } left) rows = Put(rows, left, left with { To = at });
        if (Of(phase) is null && rows.Count(r => r.Source == ServiceSource.Loading) < MaxPhases)
            rows = [.. rows, new(ServiceSource.Loading, null, at, null, phase)];
        return rows;
    }

    private static IReadOnlyList<ServiceRow> Put(IReadOnlyList<ServiceRow> rows, ServiceRow old, ServiceRow row) => Each(rows, r => ReferenceEquals(r, old) ? row : r);

    /// <returns>The same list when nothing changed.</returns>
    private static IReadOnlyList<ServiceRow> Each(IReadOnlyList<ServiceRow> rows, Func<ServiceRow, ServiceRow> change)
    {
        List<ServiceRow> all = [.. rows.Select(change)];
        return all.SequenceEqual(rows) ? rows : all;
    }

    private static bool Within(DateTimeOffset? before, DateTimeOffset at, TimeSpan limit) => before is { } b && at >= b && at - b <= limit;
}
