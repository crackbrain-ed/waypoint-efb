using System.Globalization;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>One entry of the member's history as the network sends it; what could not be read is null.</summary>
/// <param name="Controlled">It was a controller's, not a flight.</param>
public sealed record HistoryEntry(string? Id, string? Callsign, DateTimeOffset? Start, DateTimeOffset? End, bool Controlled = false);

/// <param name="Rows">Entries as received, also unreadable ones: the next offset.</param>
/// <param name="Total">The network's own count, or null.</param>
/// <param name="Size">Characters of the answer.</param>
public sealed record HistoryPage(IReadOnlyList<HistoryEntry> Entries, int Rows, int? Total, int Size);

public sealed record HistoryFiling(string? ConnectionId, string? Callsign, string? Departure, string? Arrival, DateTimeOffset? FiledAt);
public sealed record HistoryFilings(IReadOnlyList<HistoryFiling> Filings, int Size);
public sealed record MemberStats(double? PilotHours, int Size);

/// <summary>What a network publishes about the member's past, read and nothing else. It throws only when cancelled.</summary>
public interface INetworkHistorySource
{
    Task<NetworkRead<HistoryFilings>> ReadHistoryFilingsAsync(MemberId id, CancellationToken ct);
    Task<NetworkRead<MemberStats>> ReadStatsAsync(MemberId id, CancellationToken ct);
    Task<NetworkRead<HistoryPage>> ReadHistoryAsync(MemberId id, int offset, int limit, CancellationToken ct);
}

/// <summary>A finished pilot session. The airports are the filed ones.</summary>
public sealed record HistorySession(string Key, string? Callsign, DateTimeOffset Start, DateTimeOffset End, string? From, string? To);

/// <summary>Why a read is not the whole history.</summary>
public enum HistoryStop { Refused, NoAnswer, Unreadable, Unreachable, Pages, Size, Time, NotGiven }

public sealed record HistoryRead(
    IReadOnlyList<HistorySession> Sessions, int Controllers, int Unfinished, int Unreadable, int Rows, int? Total,
    double? PilotHours, bool FilingsTold, HistoryStop? Stop)
{
    /// <summary>With Refused: whose limit it is, and from when the network is asked again.</summary>
    public Outside.OutsideHold? Held { get; init; }
}

public sealed record HistoryLimits
{
    public int PageSize { get; init; } = 100;
    /// <summary>Between any two requests: a network that states no rate is read slowly.</summary>
    public TimeSpan Pause { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>Pages that bring something new: those already stored don't count, so a later read gets further.</summary>
    public int NewPages { get; init; } = 50;
    public int AnswerSize { get; init; } = 2 * 1024 * 1024;
    public int WholeSize { get; init; } = 16 * 1024 * 1024;
    public TimeSpan Whole { get; init; } = TimeSpan.FromMinutes(10);
}

/// <summary>One read of the whole history: the filings, the total, then the pages. A refusal ends it at once.</summary>
public sealed class HistoryReader(INetworkHistorySource source, TimeProvider clock, HistoryLimits limits)
{
    /// <summary>A filing without a connection counts from this long before the session.</summary>
    private static readonly TimeSpan FiledBefore = TimeSpan.FromHours(2);

    /// <param name="stored">The keys of the sessions already brought in.</param>
    /// <param name="progress">Told the rows received so far, and the network's total.</param>
    public async Task<HistoryRead> ReadAsync(MemberId id, IReadOnlySet<string> stored, Action<int, int?> progress, CancellationToken ct)
    {
        using var whole = new CancellationTokenSource(limits.Whole, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, whole.Token);
        var token = either.Token;

        List<HistoryEntry> found = [];
        IReadOnlyList<HistoryFiling> filings = [];
        double? hours = null;
        var (told, controllers, unfinished, unreadable, rows) = (false, 0, 0, 0, 0);
        int? total = null;
        HistoryStop? stop = null;
        Outside.OutsideHold? held = null;
        try
        {
            stop = await Pages();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && whole.IsCancellationRequested)
        {
            stop = HistoryStop.Time;
        }
        ct.ThrowIfCancellationRequested();
        return new(Routed(found, filings), controllers, unfinished, unreadable, rows, total, hours, told, stop) { Held = held };

        HistoryStop Refused(Outside.OutsideHold? by)
        {
            held = by;
            return HistoryStop.Refused;
        }

        async Task<HistoryStop?> Pages()
        {
            long size = 0;
            var filed = await source.ReadHistoryFilingsAsync(id, token);
            if (filed is NetworkRead<HistoryFilings>.NoAnswer { Why: NoAnswerReason.Refused } first) return Refused(first.Held);
            if (filed is NetworkRead<HistoryFilings>.Got got) (filings, told, size) = (got.Value.Filings, true, got.Value.Size);

            await Pause();
            var stats = await source.ReadStatsAsync(id, token);
            if (stats is NetworkRead<MemberStats>.NoAnswer { Why: NoAnswerReason.Refused } second) return Refused(second.Held);
            if (stats is NetworkRead<MemberStats>.Got member) (hours, size) = (member.Value.PilotHours, size + member.Value.Size);

            HashSet<HistoryEntry> seen = [];
            HashSet<string> keys = [];
            var brought = 0;
            while (true)
            {
                await Pause();
                var answer = await source.ReadHistoryAsync(id, rows, limits.PageSize, token);
                if (answer is NetworkRead<HistoryPage>.NoAnswer no)
                    return no.Why switch
                    {
                        NoAnswerReason.Refused => Refused(no.Held),
                        NoAnswerReason.Timeout or NoAnswerReason.Failed => HistoryStop.NoAnswer,
                        NoAnswerReason.NotGiven => HistoryStop.NotGiven,
                        NoAnswerReason.BadAnswer => HistoryStop.Unreadable,
                        _ => HistoryStop.Unreachable,
                    };
                var page = ((NetworkRead<HistoryPage>.Got)answer).Value;
                total = page.Total ?? total;
                if (page.Rows == 0) return total is { } count && rows < count ? HistoryStop.Unreadable : null;
                // A server that ignores the offset sends the same again.
                if (page.Entries.Count > 0 && page.Entries.All(seen.Contains)) return HistoryStop.Unreadable;
                seen.UnionWith(page.Entries);
                rows += page.Rows;
                unreadable += page.Rows - page.Entries.Count;
                var fresh = false;
                foreach (var entry in page.Entries)
                {
                    var key = entry.Id ?? (entry.Start is { } at ? string.Create(CultureInfo.InvariantCulture, $"{at:O}|{entry.Callsign}") : null);
                    if (key is not null && !keys.Add(key)) continue;
                    if (entry.Controlled) controllers++;
                    else if (entry.Start is not { } start) unreadable++;
                    else if (entry.End is not { } end) unfinished++;
                    else if (end <= start) unreadable++;
                    else
                    {
                        found.Add(entry with { Id = key });
                        fresh |= !stored.Contains(key!);
                    }
                }
                progress(rows, total);
                if (total is { } all && rows >= all) return null;
                if (fresh && ++brought >= limits.NewPages) return HistoryStop.Pages;
                size += page.Size;
                if (size >= limits.WholeSize) return HistoryStop.Size;
            }
        }

        Task Pause() => Task.Delay(limits.Pause, clock, token);
    }

    /// <summary>The entries, their key as id, as sessions with the route their filing names.</summary>
    private static List<HistorySession> Routed(List<HistoryEntry> found, IReadOnlyList<HistoryFiling> filings)
    {
        var loose = filings.Where(f => f.ConnectionId is null or "" or "0" && f.FiledAt is not null).ToList();
        bool Fits(HistoryFiling f, HistoryEntry e) =>
            SameCallsign(f.Callsign, e.Callsign) && f.FiledAt >= e.Start!.Value - FiledBefore && f.FiledAt <= e.End;
        var fitting = loose.ToDictionary(f => (object)f, f => found.Count(e => Fits(f, e)), ReferenceEqualityComparer.Instance);
        var byConnection = filings.Where(f => f.ConnectionId is not (null or "" or "0") && f.FiledAt is not null)
            .ToLookup(f => f.ConnectionId!);

        return found.Select(e =>
        {
            var own = byConnection[e.Id!].Where(f => f.FiledAt <= e.End).MaxBy(f => f.FiledAt);
            (string? From, string? To) route = (null, null);
            if (own is not null) route = Route(own);
            else
            {
                var near = loose.Where(f => Fits(f, e)).ToList();
                if (near.All(f => fitting[f] == 1) && near.Select(Route).Distinct().ToList() is [var one]) route = one;
            }
            return new HistorySession(e.Id!, e.Callsign?.Trim(), e.Start!.Value, e.End!.Value, route.From, route.To);
        }).ToList();
    }

    private static bool SameCallsign(string? a, string? b) =>
        a is not null && b is not null && a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static (string? From, string? To) Route(HistoryFiling f) => (Code(f.Departure), Code(f.Arrival));

    private static string? Code(string? text) =>
        text?.Trim().ToUpperInvariant() is { } code && KnownAirports.IsCode(code) && code != "ZZZZ" ? code : null;
}
