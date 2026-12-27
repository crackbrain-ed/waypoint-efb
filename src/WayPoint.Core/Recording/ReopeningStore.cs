using WayPoint.Core.Insights;
using WayPoint.Core.Network;

namespace WayPoint.Core.Recording;

/// <summary>
/// Stands in front of the flight file. While it can't be opened nothing is saved and every write fails.
/// A file that is only unavailable (locked, say) is tried again; a newer or unreadable one is not.
/// </summary>
public sealed class ReopeningStore(Func<IFlightStore> open, Action<string>? log = null) : IFlightStore
{
    public static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(10);

    private IFlightStore? _inner;
    private DateTimeOffset? _lastTry;
    private StoredFlight? _read;
    private bool _unclaimed;

    public bool IsOpen => _inner is not null;

    /// <summary>Why the file is not open (a <see cref="StoreException"/> code), or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>See <see cref="FlightStore.StartedBeside"/>.</summary>
    public string? StartedBeside => (_inner as FlightStore)?.StartedBeside;

    /// <summary>Opens the file if it is time to. True only when this call opened it.</summary>
    public bool TryOpen(DateTimeOffset now)
    {
        if (_inner is not null || Problem is "store-newer" or "store-unreadable") return false;
        if (_lastTry is { } last && now >= last && now - last < RetryEvery) return false;
        _lastTry = now;
        IFlightStore? store = null;
        try
        {
            store = open();
            // A file that opens but can't be read is not usable yet. What was read is handed over as it is,
            // so the session cannot lose the unfinished flight to a second read that fails.
            (_read, _unclaimed) = (store.LoadUnfinished(), true);
        }
        catch (StoreException e)
        {
            store?.Dispose();
            if (Problem != e.Code) log?.Invoke($"The flight file can't be used ({e.Code}): {e.Message}");
            Problem = e.Code;
            return false;
        }
        if (Problem is not null) log?.Invoke("The flight file is open again.");
        (_inner, Problem) = (store, null);
        return true;
    }

    /// <summary>Another file stands in its place now: it is tried again at once, also after one that could not be read.</summary>
    public void Replaced()
    {
        if (_inner is null) (Problem, _lastTry) = ("store-unavailable", null);
    }

    private IFlightStore Inner => _inner ?? throw new StoreException(Problem ?? "store-unavailable", "The flight file is not open.");

    public StoredFlight? LoadUnfinished()
    {
        if (!_unclaimed) return _inner?.LoadUnfinished();
        var read = _read;
        (_read, _unclaimed) = (null, false);
        return read;
    }
    public IReadOnlyList<TrackRow> LoadTrack(string id) => Inner.LoadTrack(id);
    public IReadOnlyList<TrackRow> LoadTrack(string id, long after, int count) => Inner.LoadTrack(id, after, count);
    public StoredFlight? Load(string id) => Inner.Load(id);
    public IReadOnlyList<RecentFlight> LoadRecent(int count) => Inner.LoadRecent(count);
    public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => Inner.LoadNewest(source, count, completedOnly);
    public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => Inner.LoadAirports(source, flightIds);
    public void Save(FlightBatch batch) => Inner.Save(batch);
    public void RequestResume(string id, DateTimeOffset at) => Inner.RequestResume(id, at);
    public void Resume(ResumeBatch batch) => Inner.Resume(batch);
    public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => Inner.EndAsIncomplete(id, kept);
    public void Discard(string id) => Inner.Discard(id);
    public void Cancel(string id, CancelledFlight cancelled) => Inner.Cancel(id, cancelled);
    public IReadOnlyList<CancelledFlight> LoadCancelled() => Inner.LoadCancelled();
    public void SavePlan(string flightId, PlanRecord plan) => Inner.SavePlan(flightId, plan);
    public PlanRecord? LoadPlan(string flightId) => Inner.LoadPlan(flightId);
    public NetworkRows LoadNetwork(string flightId) => Inner.LoadNetwork(flightId);
    public IReadOnlyList<EventRow> LoadEvents(string id) => Inner.LoadEvents(id);
    public IReadOnlyList<Metric> LoadMetrics(string flightId) => Inner.LoadMetrics(flightId);
    public void SaveMetrics(string flightId, IReadOnlyList<Metric> metrics) => Inner.SaveMetrics(flightId, metrics);
    public IReadOnlyList<EarlierFlight> LoadEarlier(string flightId) => Inner.LoadEarlier(flightId);
    public IReadOnlyList<EarlierFlight> LoadCompleted(string source) => Inner.LoadCompleted(source);
    public IReadOnlyList<DateTimeOffset> LoadCutOff(string source) => Inner.LoadCutOff(source);
    public IReadOnlyList<LandingOff> LoadLandings(string source, double runway) => Inner.LoadLandings(source, runway);
    public TrackEnds LoadEnds(string id) => Inner.LoadEnds(id);
    public IReadOnlyList<CoachingRow> LoadCoaching() => Inner.LoadCoaching();
    public void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => Inner.SaveCoaching(kind, rows);
    public DateTimeOffset? LoadSince(string topic) => Inner.LoadSince(topic);
    public IReadOnlyList<ImportedSession> LoadImported(string origin) => Inner.LoadImported(origin);
    public int SaveImported(string origin, string source, IReadOnlyList<HistorySession> sessions, DateTimeOffset at) => Inner.SaveImported(origin, source, sessions, at);
    public int RemoveImported(string origin) => Inner.RemoveImported(origin);
    public void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt) => Inner.SaveReal(flightId, provider, kind, body, attribution, receivedAt);
    public RealRow? LoadReal(string flightId, string kind) => Inner.LoadReal(flightId, kind);
    public int PurgeReal(DateTimeOffset now) => Inner.PurgeReal(now);
    public bool RebuildOnce() => Inner.RebuildOnce();
    public void SaveTwin(string flightId, TwinRecord twin) => Inner.SaveTwin(flightId, twin);
    public TwinRecord? LoadTwin(string flightId) => Inner.LoadTwin(flightId);
    public ApproachRecord? LoadApproach(string flightId) => Inner.LoadApproach(flightId);
    public void SaveApproach(string flightId, ApproachRecord approach) => Inner.SaveApproach(flightId, approach);
    public BriefingRecord? LoadBriefing(string flightId) => Inner.LoadBriefing(flightId);
    public void SaveBriefing(string flightId, BriefingRecord briefing) => Inner.SaveBriefing(flightId, briefing);
    public IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since) => Inner.TwinsAwaitingFull(since);
    public void SaveCall(string provider, string call, int credits, DateTimeOffset at) => Inner.SaveCall(provider, call, credits, at);
    public int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => Inner.CreditsBetween(provider, from, to);
    public int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => Inner.CallsBetween(provider, from, to);
    public DateTimeOffset? HeldUntil(string provider) => Inner.HeldUntil(provider);
    public void Hold(string provider, DateTimeOffset until) => Inner.Hold(provider, until);
    public void Unhold(string provider) => Inner.Unhold(provider);
    public void Dispose() => _inner?.Dispose();
}
