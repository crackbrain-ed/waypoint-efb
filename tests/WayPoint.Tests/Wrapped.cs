using WayPoint.Core.Insights;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

/// <summary>Passes every call on; a test overrides the one it is about.</summary>
internal class Wrapped(IFlightStore inner) : IFlightStore
{
    public virtual StoredFlight? LoadUnfinished() => inner.LoadUnfinished();
    public virtual IReadOnlyList<TrackRow> LoadTrack(string id) => inner.LoadTrack(id);
    public virtual StoredFlight? Load(string id) => inner.Load(id);
    public virtual IReadOnlyList<RecentFlight> LoadRecent(int count) => inner.LoadRecent(count);
    public virtual IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => inner.LoadNewest(source, count, completedOnly);
    public virtual IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => inner.LoadAirports(source, flightIds);
    public virtual void Save(FlightBatch batch) => inner.Save(batch);
    public virtual void RequestResume(string id, DateTimeOffset at) => inner.RequestResume(id, at);
    public virtual void Resume(ResumeBatch batch) => inner.Resume(batch);
    public virtual void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => inner.EndAsIncomplete(id, kept);
    public virtual void Discard(string id) => inner.Discard(id);
    public virtual void Cancel(string id, CancelledFlight cancelled) => inner.Cancel(id, cancelled);
    public virtual IReadOnlyList<CancelledFlight> LoadCancelled() => inner.LoadCancelled();
    public virtual void SavePlan(string flightId, PlanRecord plan) => inner.SavePlan(flightId, plan);
    public virtual PlanRecord? LoadPlan(string flightId) => inner.LoadPlan(flightId);
    public virtual NetworkRows LoadNetwork(string flightId) => inner.LoadNetwork(flightId);
    public virtual IReadOnlyList<EventRow> LoadEvents(string id) => inner.LoadEvents(id);
    public virtual IReadOnlyList<Metric> LoadMetrics(string flightId) => inner.LoadMetrics(flightId);
    public virtual void SaveMetrics(string flightId, IReadOnlyList<Metric> metrics) => inner.SaveMetrics(flightId, metrics);
    public virtual IReadOnlyList<EarlierFlight> LoadEarlier(string flightId) => inner.LoadEarlier(flightId);
    public virtual IReadOnlyList<EarlierFlight> LoadCompleted(string source) => inner.LoadCompleted(source);
    public virtual TrackEnds LoadEnds(string id) => inner.LoadEnds(id);
    public virtual IReadOnlyList<CoachingRow> LoadCoaching() => inner.LoadCoaching();
    public virtual void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => inner.SaveCoaching(kind, rows);
    public virtual DateTimeOffset? LoadSince(string topic) => inner.LoadSince(topic);
    public virtual IReadOnlyList<ImportedSession> LoadImported(string origin) => inner.LoadImported(origin);
    public virtual int SaveImported(string origin, string source, IReadOnlyList<WayPoint.Core.Network.HistorySession> sessions, DateTimeOffset at) => inner.SaveImported(origin, source, sessions, at);
    public virtual int RemoveImported(string origin) => inner.RemoveImported(origin);
    public virtual void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt) => inner.SaveReal(flightId, provider, kind, body, attribution, receivedAt);
    public virtual WayPoint.Core.Recording.RealRow? LoadReal(string flightId, string kind) => inner.LoadReal(flightId, kind);
    public virtual int PurgeReal(DateTimeOffset now) => inner.PurgeReal(now);
    public virtual bool RebuildOnce() => inner.RebuildOnce();
    public virtual void SaveTwin(string flightId, WayPoint.Core.Recording.TwinRecord twin) => inner.SaveTwin(flightId, twin);
    public virtual WayPoint.Core.Recording.TwinRecord? LoadTwin(string flightId) => inner.LoadTwin(flightId);
    public virtual WayPoint.Core.Recording.ApproachRecord? LoadApproach(string flightId) => inner.LoadApproach(flightId);
    public virtual void SaveApproach(string flightId, WayPoint.Core.Recording.ApproachRecord approach) => inner.SaveApproach(flightId, approach);
    public virtual WayPoint.Core.Recording.BriefingRecord? LoadBriefing(string flightId) => inner.LoadBriefing(flightId);
    public virtual void SaveBriefing(string flightId, WayPoint.Core.Recording.BriefingRecord briefing) => inner.SaveBriefing(flightId, briefing);
    public virtual IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since) => inner.TwinsAwaitingFull(since);
    public virtual void SaveCall(string provider, string call, int credits, DateTimeOffset at) => inner.SaveCall(provider, call, credits, at);
    public virtual int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CreditsBetween(provider, from, to);
    public virtual int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CallsBetween(provider, from, to);
    public virtual DateTimeOffset? HeldUntil(string provider) => inner.HeldUntil(provider);
    public virtual void Hold(string provider, DateTimeOffset until) => inner.Hold(provider, until);
    public virtual void Unhold(string provider) => inner.Unhold(provider);
    public virtual void Dispose() => inner.Dispose();
}
