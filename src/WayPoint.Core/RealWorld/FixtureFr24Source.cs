namespace WayPoint.Core.RealWorld;

/// <summary>
/// Flightradar24 from a folder of invented answers: light/ORIG-DEST.json, full/ID.json, tracks/ID.json, usage.json.
/// A fake run never reaches the network. A key that starts "invalid-" is refused; a missing file is an empty answer.
/// </summary>
public sealed class FixtureFr24Source(string folder, TimeProvider? clock = null) : IFr24Source
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public Task<RealRead<Fr24Usage>> UsageAsync(Fr24Key key, CancellationToken ct) => Task.FromResult(Refused<Fr24Usage>(key)
        ?? (Read("usage.json") is { } t && Fr24Document.Usage(t, _clock.GetUtcNow()) is { } u ? Got(u) : Got(new Fr24Usage(0, _clock.GetUtcNow()))));

    public Task<RealRead<IReadOnlyList<RealFlightSummary>>> LightAsync(Fr24Key key, string origin, string destination,
        DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct)
    {
        if (Refused<IReadOnlyList<RealFlightSummary>>(key) is { } no) return Task.FromResult(no);
        var all = Read($"light/{origin}-{destination}.json") is { } t ? Fr24Document.Summaries(t) : [];
        if (all is null) return Task.FromResult<RealRead<IReadOnlyList<RealFlightSummary>>>(new RealRead<IReadOnlyList<RealFlightSummary>>.NoAnswer(RealReason.BadAnswer));
        IReadOnlyList<RealFlightSummary> inside = all.Where(f => f.TakeOff is { } o && o >= from && o <= to).Take(limit).ToList();
        return Task.FromResult(Got(inside));
    }

    public Task<RealRead<RealFlightSummary?>> FullAsync(Fr24Key key, string fr24Id, CancellationToken ct) => Task.FromResult(Refused<RealFlightSummary?>(key)
        ?? (Read($"full/{Safe(fr24Id)}.json") is { } t ? Fr24Document.Summaries(t) is { } s ? Got(s.FirstOrDefault()) : new RealRead<RealFlightSummary?>.NoAnswer(RealReason.BadAnswer) : Got<RealFlightSummary?>(null)));

    public Task<RealRead<IReadOnlyList<RealTrackPoint>>> TrackAsync(Fr24Key key, string fr24Id, CancellationToken ct) =>
        Task.FromResult(Refused<IReadOnlyList<RealTrackPoint>>(key) ?? (Read($"tracks/{Safe(fr24Id)}.json") is { } t
            ? Fr24Document.Track(t) is { } p ? Got(p) : new RealRead<IReadOnlyList<RealTrackPoint>>.NoAnswer(RealReason.BadAnswer)
            : Got<IReadOnlyList<RealTrackPoint>>([])));

    private RealRead<T>? Refused<T>(Fr24Key key) => key.Value.StartsWith("invalid-", StringComparison.Ordinal) ? new RealRead<T>.NoAnswer(RealReason.BadKey) : null;

    private RealRead<T> Got<T>(T value) => new RealRead<T>.Got(value, _clock.GetUtcNow());

    private static string Safe(string id) => new(id.Where(char.IsLetterOrDigit).ToArray());

    private string? Read(string relative)
    {
        try { return File.ReadAllText(Path.Combine(folder, relative)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
