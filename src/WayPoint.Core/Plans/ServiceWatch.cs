using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>
/// When each service at the stand and the pushback began and ended, from what the ground handling says at each sample, and the
/// phases of the loading program beside it. Each run of a service is a row of its own.
/// It only listens. A moment is kept where the turn was seen; any other stays empty.
/// </summary>
public sealed class ServiceWatch
{
    /// <summary>A turn counts as seen when the look before it is no older than this.</summary>
    private static readonly TimeSpan Near = TimeSpan.FromSeconds(10);
    /// <summary>The same for the loading program, which is asked every 5 seconds: its moments are that much less exact.</summary>
    private static readonly TimeSpan NearPhase = TimeSpan.FromSeconds(30);
    /// <summary>A service that ran and of which nothing was read for longer than this may have ended, and run again, since.</summary>
    private static readonly TimeSpan Silent = TimeSpan.FromMinutes(1);
    /// <summary>After a restart the sim and its services are the same ones when no more time than this has passed: it takes longer to close and load a sim.</summary>
    public static readonly TimeSpan SameRun = TimeSpan.FromMinutes(5);
    /// <summary>With more runs than this nothing is told of the service: its states are not to be trusted.</summary>
    public const int MaxRuns = 20;
    /// <summary>A phase is a word from outside.</summary>
    public const int PhaseLength = 40, MaxPhases = 12;

    /// <summary>What each service was at when it was last known. An empty answer changes nothing here: it is no state.</summary>
    private readonly Dictionary<StandService, (HandlingState State, DateTimeOffset At)> _known = [];
    /// <summary>When a service was last seen to leave running, and to leave done.</summary>
    private readonly Dictionary<(StandService, HandlingState), DateTimeOffset> _left = [];
    private DateTimeOffset? _answered;
    private (string Name, DateTimeOffset At)? _phase;

    /// <summary>The sim closed or its flight was replaced: what the handling said before says nothing about what comes. The loading program goes on.</summary>
    public void Forget()
    {
        _known.Clear();
        _left.Clear();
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
    /// <returns>The same list when nothing changed.</returns>
    public IReadOnlyList<ServiceRow> Look(IReadOnlyList<ServiceRow> rows, HandlingStatus? said, DateTimeOffset at, DateTimeOffset? asOf = null)
    {
        rows = Lose(rows, at);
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
            // Called off and back, or done and back, within seconds is a state that jumped: a run of its own needs a new call first.
            var goesOn = before?.State == HandlingState.Running || Jumped(service, HandlingState.Running, at);
            var doneBefore = Jumped(service, HandlingState.Done, at);
            if (before is { State: HandlingState.Running or HandlingState.Done } was) _left[(service, was.State)] = at;

            var last = rows.LastOrDefault(r => Is(r, service));
            if (last?.Run > MaxRuns) continue;
            // Begun before this could look. Still running a moment later, it goes on; else when it ended was not seen, and what comes is another run.
            if (before is null && last is { To: null, Final: false })
            {
                rows = Put(rows, last, now != HandlingState.Running ? last with { From = null, Final = true }
                    : Within(asOf, at, SameRun) ? last : last with { From = null });
                continue;
            }
            // A run that was running when it was first looked at has no start, and never gets a later one.
            if (now == HandlingState.Running)
            {
                // Its end is the next one, if that is seen.
                if (goesOn && last is { Final: false }) rows = Put(rows, last, last with { To = null });
                else rows = Begin(rows, last, service, Within(before?.At, at, Near) ? at : null, null);
            }
            // The pushback goes back to its start without "done". How long ago it ran is known only from the look before.
            else if (service == StandService.Pushback && now == HandlingState.NotCalled && before is { State: HandlingState.Running } ran)
            {
                if (last is { To: null, Final: false }) rows = Put(rows, last, Within(ran.At, at, Near) ? last with { To = at } : last with { Final = true });
            }
            // Of the others only "done" is an end. Back at the start, or no state, is none: "done" lasts seconds and can be missed. The
            // empty answers a program gives between running and done do not hide the turn, as long as it went on answering.
            else if (now == HandlingState.Done && before is not null)
            {
                DateTimeOffset? end = followed ? at : null;
                if (goesOn && last is { To: null, Final: false }) rows = end is null ? rows : Put(rows, last, last with { To = end });
                // One that was not seen to run. A pushback that is back at its start and then says "done" ended already.
                else if (!doneBefore && !goesOn) rows = Begin(rows, last, service, null, end);
            }
        }
        return rows;
    }

    /// <summary>What ran and was not read of for too long is over without a known end. What is read of it next is as at a first look.</summary>
    private IReadOnlyList<ServiceRow> Lose(IReadOnlyList<ServiceRow> rows, DateTimeOffset at)
    {
        foreach (var (service, known) in _known.Where(k => k.Value.State == HandlingState.Running && !Within(k.Value.At, at, Silent)).ToList())
        {
            _known.Remove(service);
            if (rows.LastOrDefault(r => Is(r, service)) is { To: null } open) rows = Put(rows, open, open with { Final = true });
        }
        return rows;
    }

    /// <summary>The next run of a service. The one before it is over, also when its end was not seen.</summary>
    private static IReadOnlyList<ServiceRow> Begin(IReadOnlyList<ServiceRow> rows, ServiceRow? last, StandService service, DateTimeOffset? from, DateTimeOffset? to)
    {
        var row = new ServiceRow(ServiceSource.Handling, service, from, to) { Run = (last?.Run ?? 0) + 1 };
        // Too many to be true: one empty row says that nothing can be told of this service.
        if (row.Run > MaxRuns) return [.. rows.Where(r => !Is(r, service)), row with { From = null, To = null, Final = true }];
        return [.. last is { To: null } ? Put(rows, last, last with { Final = true }) : rows, row];
    }

    private static bool Is(ServiceRow row, StandService service) => row.Source == ServiceSource.Handling && row.Service == service;

    /// <summary>It left this state only seconds ago.</summary>
    private bool Jumped(StandService service, HandlingState state, DateTimeOffset at) =>
        Within(_left.TryGetValue((service, state), out var left) ? left : null, at, Near);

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
