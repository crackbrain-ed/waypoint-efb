using WayPoint.Core.Recording;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class RecorderTests
{
    private sealed class FakeStore : IFlightStore
    {
        public StoredFlight? Load(string id) => null;
        public IReadOnlyList<RecentFlight> LoadRecent(int count) => [];
        public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => [];
        public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => [];
        public bool Fail;
        public int Calls;
        public List<(int Samples, long[] Seqs)> Saves = [];
        public StoredFlight? LoadUnfinished() => null;
        public IReadOnlyList<TrackRow> LoadTrack(string id) => [];
        public void SavePlan(string flightId, PlanRecord plan) { }
        public PlanRecord? LoadPlan(string flightId) => null;
        public NetworkRows LoadNetwork(string flightId) => NetworkRows.None;
        public IReadOnlyList<EventRow> LoadEvents(string id) => [];
        public IReadOnlyList<WayPoint.Core.Insights.Metric> LoadMetrics(string flightId) => [];
        public void SaveMetrics(string flightId, IReadOnlyList<WayPoint.Core.Insights.Metric> metrics) { }
        public IReadOnlyList<EarlierFlight> LoadEarlier(string flightId) => [];
        public IReadOnlyList<EarlierFlight> LoadCompleted(string source) => [];
        public TrackEnds LoadEnds(string id) => new(null, null);
        public IReadOnlyList<CoachingRow> LoadCoaching() => [];
        public void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) { }
        public DateTimeOffset? LoadSince(string topic) => null;
        public IReadOnlyList<ImportedSession> LoadImported(string origin) => [];
        public int SaveImported(string origin, string source, IReadOnlyList<WayPoint.Core.Network.HistorySession> sessions, DateTimeOffset at) => 0;
        public int RemoveImported(string origin) => 0;
        public void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt) { }
        public WayPoint.Core.Recording.RealRow? LoadReal(string flightId, string kind) => null;
        public int PurgeReal(DateTimeOffset now) => 0;
        public bool RebuildOnce() => true;
        public void SaveTwin(string flightId, WayPoint.Core.Recording.TwinRecord twin) { }
        public WayPoint.Core.Recording.TwinRecord? LoadTwin(string flightId) => null;
        public WayPoint.Core.Recording.ApproachRecord? LoadApproach(string flightId) => null;
        public void SaveApproach(string flightId, WayPoint.Core.Recording.ApproachRecord approach) { }
        public WayPoint.Core.Recording.BriefingRecord? LoadBriefing(string flightId) => null;
        public void SaveBriefing(string flightId, WayPoint.Core.Recording.BriefingRecord briefing) { }
        public IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since) => [];
        public void SaveCall(string provider, string call, int credits, DateTimeOffset at) { }
        public int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => 0;
        public int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => 0;
        public DateTimeOffset? HeldUntil(string provider) => null;
        public void Hold(string provider, DateTimeOffset until) { }
        public void Unhold(string provider) { }
        public void Save(FlightBatch batch)
        {
            Calls++;
            if (Fail) throw new StoreException("store-unavailable", "no");
            Saves.Add((batch.Samples.Count, batch.Samples.Select(s => s.Seq).ToArray()));
        }
        public void RequestResume(string id, DateTimeOffset at) { }
        public void Resume(ResumeBatch batch) { }
        public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) { }
        public int Discarded;
        public void Cancel(string id, CancelledFlight cancelled) => Discard(id);
        public IReadOnlyList<CancelledFlight> LoadCancelled() => [];
        public void Discard(string id)
        {
            if (Fail) throw new StoreException("store-unavailable", "no");
            Discarded++;
        }
        public void Dispose() { }
    }

    private static (FlightRecorder, FakeStore) Begin()
    {
        var store = new FakeStore();
        var recorder = new FlightRecorder(store);
        recorder.Begin(new StoredFlight { Id = "a", Source = "real", StartedAt = At(0) }, At(0));
        return (recorder, store);
    }

    private static void Feed(FlightRecorder recorder, int from, int to)
    {
        for (var t = from; t < to; t++)
        {
            recorder.AddSample(At(t), false, 0, Ground());
            recorder.SaveIfDue(At(t));
        }
    }

    [Fact]
    public void A_discard_the_file_refuses_changes_nothing()
    {
        var (recorder, store) = Begin();
        Feed(recorder, 0, 3);
        store.Fail = true;
        Assert.False(recorder.TryDiscard());
        Assert.False(recorder.Failed);
        Assert.Equal(3, recorder.Unsaved.Count);
        store.Fail = false;
        Assert.True(recorder.TryDiscard());
        Assert.Equal(1, store.Discarded);
        Assert.Empty(recorder.Unsaved);
    }

    [Fact]
    public void A_discard_drops_only_the_current_flight_even_one_never_saved()
    {
        var (recorder, store) = Begin();
        store.Fail = true;
        Feed(recorder, 0, 6);
        recorder.Begin(new StoredFlight { Id = "b", Source = "real", StartedAt = At(10) }, At(10));
        store.Fail = false;
        Assert.True(recorder.TryDiscard());
        Assert.Equal(1, store.Discarded);
        Assert.True(recorder.Flush(At(20)));
        Assert.Equal(6, Assert.Single(store.Saves).Samples);
    }

    [Fact]
    public void Saves_five_samples_every_five_seconds()
    {
        var (recorder, store) = Begin();
        Feed(recorder, 0, 20);
        Assert.Equal([5, 5, 5, 5], store.Saves.Select(s => s.Samples));
        Assert.Equal(Enumerable.Range(0, 20).Select(i => (long)i), store.Saves.SelectMany(s => s.Seqs));
    }

    [Fact]
    public void Failed_save_is_retried_and_loses_nothing()
    {
        var (recorder, store) = Begin();
        store.Fail = true;
        Feed(recorder, 0, 12);
        Assert.True(recorder.Failed);
        Assert.Equal("a", recorder.NotSaved?.Id);
        store.Fail = false;
        recorder.SaveIfDue(At(14));
        Assert.False(recorder.Failed);
        Assert.Null(recorder.NotSaved);
        Assert.Equal(12, Assert.Single(store.Saves).Samples);
    }

    [Fact]
    public void A_failed_save_is_tried_every_five_seconds()
    {
        var (recorder, store) = Begin();
        store.Fail = true;
        Feed(recorder, 0, 30);
        Assert.InRange(store.Calls, 1, 7);
    }

    [Fact]
    public void Paused_samples_are_marked_in_the_file()
    {
        using var rig = new Rig();
        rig.Connect().Parked().Taxi(3).Pause(1).Taxi(4).Pause(0).Taxi(2);
        rig.Session.Shutdown(At(rig.T));
        Assert.Equal((4L, 11L), (rig.Count("track_samples WHERE paused = 1"), rig.Count("track_samples WHERE paused = 0")));
    }

    [Fact]
    public void A_failed_discard_is_retried()
    {
        var (recorder, store) = Begin();
        Feed(recorder, 0, 6);
        store.Fail = true;
        recorder.Discard();
        Assert.Equal(0, store.Discarded);
        store.Fail = false;
        recorder.SaveIfDue(At(10));
        Assert.Equal(1, store.Discarded);
    }

    [Fact]
    public void The_buffer_is_capped()
    {
        var (recorder, store) = Begin();
        store.Fail = true;
        Feed(recorder, 0, FlightRecorder.MaxBufferedSamples + 100);
        store.Fail = false;
        recorder.Flush(At(5000));
        var save = Assert.Single(store.Saves);
        Assert.Equal(FlightRecorder.MaxBufferedSamples, save.Samples);
        Assert.Equal(100, save.Seqs[0]);
    }

    [Fact]
    public void A_stage_change_or_activity_saves_at_once()
    {
        using var rig = new Rig();
        rig.Connect().Parked(2);
        Assert.Equal(0, rig.Count("flights"));
        rig.Parked(2);
        Assert.Equal(1, rig.Count("stage_changes"));
        rig.Run(1, _ => Ground(0, true));
        Assert.Equal(1, rig.Count("flights WHERE active = 1"));
        Assert.Equal(5, rig.Count("track_samples"));
    }

    [Fact]
    public void The_session_saves_every_five_seconds_of_samples_without_a_tick()
    {
        using var rig = new Rig();
        rig.Connect();
        for (; rig.T < 12; rig.T++) rig.Session.Handle(new Core.Sim.SimSampled(At(rig.T), Ground()));
        Assert.True(rig.Count("track_samples") >= 9);
    }

    [Fact]
    public void The_example_flight_stores_one_sample_a_second()
    {
        using var rig = new Rig();
        var samples = 0;
        foreach (var signal in Example().Signals())
        {
            rig.Session.Handle(signal);
            rig.Session.Tick(signal.At);
            if (signal is Core.Sim.SimSampled) samples++;
        }
        var row = rig.Query("SELECT count(*), min(seq), max(seq), count(DISTINCT at), max(at) - min(at) FROM track_samples")[0];
        var stored = (long)row[0]!;
        Assert.InRange(samples - stored, 0, 70);
        Assert.Equal([0L, stored - 1, stored, (stored - 1) * 1000], row[1..]);
        Assert.Equal("completed", rig.Query("SELECT status FROM flights")[0][0]);
    }
}
