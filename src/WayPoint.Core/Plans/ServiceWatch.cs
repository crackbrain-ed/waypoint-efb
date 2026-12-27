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
    /// <summary>A phase is a word from outside.</summary>
    public const int PhaseLength = 40, MaxPhases = 12;

    /// <summary>What each service was at when it was last known. An empty answer changes nothing here: it is no state.</summary>
    private readonly Dictionary<StandService, (HandlingState State, DateTimeOffset At)> _known = [];
    private DateTimeOffset? _answered;
    private (string Name, DateTimeOffset At)? _phase;

    /// <summary>The sim closed or its flight was replaced: what was seen before says nothing about what comes.</summary>
    public void Forget()
    {
        _known.Clear();
        (_answered, _phase) = (null, null);
    }

    /// <summary>A sim that is gone takes the services under way with it: when one ends after that is not the end of what began before.</summary>
    public static IReadOnlyList<ServiceRow> Cut(IReadOnlyList<ServiceRow> rows) =>
        rows.Any(r => r is { From: not null, To: null }) ? [.. rows.Select(r => r.To is null ? r with { From = null } : r)] : rows;

    /// <returns>The same list when nothing changed.</returns>
    public IReadOnlyList<ServiceRow> Look(IReadOnlyList<ServiceRow> rows, HandlingStatus? said, DateTimeOffset at)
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
            // The first start stays. One that was running when it was first looked at has none, and never gets a later one.
            if (now == HandlingState.Running && row is null)
                rows = [.. rows, new(ServiceSource.Handling, service, Within(before?.At, at, Near) ? at : null, null)];
            // Only "done" is an end. Back at the start, or no state, is none: "done" lasts seconds and can be missed. The empty
            // answers a program gives between running and done do not hide the turn, as long as it went on answering.
            else if (now == HandlingState.Done && before is not null)
            {
                DateTimeOffset? end = followed ? at : null;
                if (row is null) rows = [.. rows, new(ServiceSource.Handling, service, null, end)];
                else if (end is not null) rows = [.. rows.Select(r => ReferenceEquals(r, row) ? r with { To = end } : r)];
            }
        }
        return rows;
    }

    /// <summary>One row for each phase the program came into: its first start and its last end. The phase it was in when first asked has none.</summary>
    /// <returns>The same list when nothing changed.</returns>
    public IReadOnlyList<ServiceRow> Look(IReadOnlyList<ServiceRow> rows, LoadingStatus? said, DateTimeOffset at)
    {
        if (said?.Phase is not { Length: > 0 } phase) return rows;
        if (phase.Length > PhaseLength) phase = phase[..PhaseLength];
        var before = _phase;
        _phase = (phase, at);
        if (before is null || before.Value.Name == phase || !Within(before.Value.At, at, NearPhase)) return rows;
        ServiceRow? Of(string name) => rows.FirstOrDefault(r => r.Source == ServiceSource.Loading && r.Phase == name);
        if (Of(before.Value.Name) is { } left) rows = [.. rows.Select(r => ReferenceEquals(r, left) ? r with { To = at } : r)];
        if (Of(phase) is null && rows.Count(r => r.Source == ServiceSource.Loading) < MaxPhases)
            rows = [.. rows, new(ServiceSource.Loading, null, at, null, phase)];
        return rows;
    }

    private static bool Within(DateTimeOffset? before, DateTimeOffset at, TimeSpan limit) => before is { } b && at >= b && at - b <= limit;
}
