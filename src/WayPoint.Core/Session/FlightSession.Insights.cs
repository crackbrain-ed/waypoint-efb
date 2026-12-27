using WayPoint.Core.Insights;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>
/// The logbook behind the Insights pages: completed flights of this source only, read a few at a time so that the
/// sim's samples are not held back, and kept in memory. A done flight's rows never change.
/// </summary>
public sealed partial class FlightSession
{
    private readonly Dictionary<string, LogbookFlight> _book = [];
    /// <summary>Counts each change: a flight whose plan was read late takes its own place.</summary>
    private int _bookVersion;
    private readonly HashSet<string> _unreadableFlights = [];

    /// <summary>The held flight until Done: its rows can still change, so it is never kept.</summary>
    private string? OpenToChange => _flight is { Status: FlightStatus.Completed } f && f.Id != _doneId ? f.Id : null;

    /// <summary>Reads up to <paramref name="max"/> flights the book does not have yet. More: there are others, or a plan is still being read.</summary>
    public (CommandResult Result, bool More) FillBook(int max)
    {
        try
        {
            var ids = _recorder.Store.LoadCompleted(_source).Select(f => f.Id).ToList();
            var held = ids.ToHashSet();
            foreach (var gone in _book.Keys.Where(k => !held.Contains(k)).ToList())
            {
                _book.Remove(gone);
                _bookVersion++;
            }
            // One in the book without its plan is read again once the planner may be asked.
            var missing = ids.Where(id => !_unreadableFlights.Contains(id) && id != OpenToChange
                && (!_book.TryGetValue(id, out var had) || (had.PlanUnread && !_keptPlans.RestingFor(ReaderOf(had.On))))).ToList();
            bool? waits = false;
            foreach (var id in missing.Take(max))
                if (ReadForBook(id, ref waits) is { } flight)
                {
                    _book[id] = flight;
                    _bookVersion++;
                }
            return (CommandResult.Ok, waits is true || missing.Count > max);
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, false);
        }
    }

    /// <summary>Null, and remembered, for a flight whose own rows can't be read.</summary>
    private LogbookFlight? ReadForBook(string id)
    {
        bool? waits = null;
        return ReadForBook(id, ref waits);
    }

    /// <param name="waits">Set, and nothing is read, when the flight's plan is being read. Null: it is read without its plan then.</param>
    private LogbookFlight? ReadForBook(string id, ref bool? waits)
    {
        try
        {
            var store = _recorder.Store;
            if (store.Load(id) is not { } flight) return null;
            var record = store.LoadPlan(id);
            var plan = PlanOf(flight, record);
            if (plan.Unread && waits is not null && !_keptPlans.RestingFor(ReaderOf(Scenarios.Of(flight.Start))))
            {
                waits = true;
                return null;
            }
            return LogbookFlight.From(flight, plan.Plan, store.LoadEnds(id), MetricsOf(flight, kept: plan), store.LoadEvents(id), store.LoadNetwork(id), Scenarios.Of(flight.Start),
                record?.PickedAt, store.LoadSince(FlightStore.Since1016)) with { PlanUnread = plan.Unread };
        }
        catch (StoreException e) when (e.Code == "store-unreadable")
        {
            _log?.Invoke($"A flight can't be read for the logbook: {e.Message}");
            _unreadableFlights.Add(id);
            return null;
        }
    }

    public (CommandResult Result, InsightsView? View) Insights(DateTimeOffset now, TimeZoneInfo zone)
    {
        try
        {
            var draft = ScoreDraft.Current;
            var (rows, completed) = Book(zone, draft);
            var coaching = FocusGoals.View(rows, completed, _recorder.Store.LoadCoaching(), now, zone, draft, CentrelineTold);
            return (CommandResult.Ok, LogbookQueries.View(rows, completed, completed - rows.Count, coaching, now, zone, draft,
                _recorder.Store.LoadImported(_source)));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>Whether a landing's centreline counts. Nothing says yet that a runway's scenery does not fit the list, so each does.</summary>
    private static bool CentrelineTold(BookRow row) => true;

    private readonly Dictionary<string, ApproachRecord?> _approaches = [];

    /// <summary>
    /// Reads up to <paramref name="max"/> approaches the last ten still need, newest first. A flight from before
    /// version 10 gets its points from its samples, in a step of its own; one that can't be read is left out.
    /// </summary>
    public (CommandResult Result, bool More) FillApproaches(int max)
    {
        try
        {
            var (store, drawn, read) = (_recorder.Store, 0, 0);
            foreach (var id in store.LoadCompleted(_source).Reverse().Select(f => f.Id))
            {
                if (id == OpenToChange || !_approaches.TryGetValue(id, out var held))
                {
                    if (read++ == max) return (CommandResult.Ok, true);
                    held = _approaches[id] = ReadApproach(store, id);
                }
                if (held is { Points.Count: > 0 } && !_unreadableFlights.Contains(id) && ++drawn == InsightsRules.Approaches) break;
            }
            return (CommandResult.Ok, false);
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, false);
        }
    }

    /// <summary>The approaches read so far: <see cref="FillApproaches"/> goes before it.</summary>
    public (CommandResult Result, ApproachesView? View) Approaches(TimeZoneInfo zone)
    {
        try
        {
            List<FlownApproach> drawn = [];
            var leftOut = 0;
            foreach (var row in Book(zone, ScoreDraft.Current).Rows.Reverse())
            {
                if (!_approaches.TryGetValue(row.Flight.Id, out var read)) continue;
                if (read is not { Points.Count: > 0 } a) { leftOut++; continue; }
                drawn.Add(new(row.Flight.Id, row.Date, row.Flight.Departure, row.To, row.Aircraft, a.TouchdownSpeedKt, row.Stable1000, row.Stable500,
                    a.FlapsReason, a.GearReason, a.Points));
                if (drawn.Count == InsightsRules.Approaches) break;
            }
            return (CommandResult.Ok, new(drawn, leftOut));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>The kept points, else worked out from the samples and kept. Null for a flight whose rows can't be read.</summary>
    private ApproachRecord? ReadApproach(IFlightStore store, string id)
    {
        try
        {
            var open = id == OpenToChange;
            if (!open && store.LoadApproach(id) is { Method: FinalApproach.Method, Points: not null } kept) return kept;
            if (store.Load(id) is not { } flight) return null;
            var approach = ApproachRecordOf(flight, store.LoadTrack(id));
            if (!open && !_recorder.Failed)
            {
                try { store.SaveApproach(id, approach); }
                catch (StoreException e) { _log?.Invoke($"A flight's approach could not be saved: {e.Message}"); }
            }
            return approach;
        }
        // 11 = a damaged page: this flight's, so the older ones are still read.
        catch (StoreException e) when (e.Code == "store-unreadable" || e.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 11 })
        {
            _log?.Invoke($"A flight's approach can't be read: {e.Message}");
            return null;
        }
    }

    private static ApproachRecord ApproachRecordOf(StoredFlight flight, IReadOnlyList<TrackRow> rows)
    {
        var view = FlightFigures.From(rows, flight.Stages).View(flight);
        return FinalApproach.Record(rows, view.Touchdown?.At, view.LandedAt is null ? Reasons.NoTouchdown : Reasons.TouchdownUnseen);
    }

    /// <summary>Every flight of this source that can be read, and how many completed ones there are.</summary>
    private (IReadOnlyList<BookRow> Rows, int Completed) Book(TimeZoneInfo zone, ScoreDraft draft)
    {
        IReadOnlyList<EarlierFlight> completed;
        // A file that isn't open can also say "unreadable": no list means no logbook.
        try { completed = _recorder.Store.LoadCompleted(_source); }
        catch (StoreException e) { throw new StoreException("store-unavailable", e.Message, e); }
        Dictionary<string, LogbookFlight> read = [];
        foreach (var f in completed)
        {
            if (_unreadableFlights.Contains(f.Id)) continue;
            if (_book.TryGetValue(f.Id, out var held) && f.Id != OpenToChange) read[f.Id] = held;
            else if (ReadForBook(f.Id) is { } flight) read[f.Id] = flight;
        }
        ReadLogbook();
        return (BookRow.Of(completed, read, _airports, zone, draft), completed.Count);
    }

    /// <summary>Replaces the goals. An empty list goes back to wayPoint's pick. A refusal changes nothing.</summary>
    /// <param name="version">The goals as the page showed them.</param>
    public (CommandResult Result, CoachingView? View) SaveGoals(
        IReadOnlyList<GoalChoice> goals, string? version, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (!FocusGoals.IsValid(goals)) return (CommandResult.BadGoal, null);
        return Coaching(now, zone, (store, open) =>
        {
            if (!open) return CommandResult.GoalsNotYet;
            var held = store.LoadCoaching();
            if (FocusGoals.Version(held) != version) return CommandResult.CoachingChanged;
            store.SaveCoaching("goal", FocusGoals.Rows(goals, held, now));
            return CommandResult.Ok;
        });
    }

    /// <summary>No note of this topic for 30 days, or for good. Muting again replaces the end.</summary>
    public (CommandResult Result, CoachingView? View) Mute(string? topic, bool forGood, DateTimeOffset now, TimeZoneInfo zone) =>
        Muting(topic, new CoachingRow("mute", topic ?? "", now, forGood ? null : now.AddDays(InsightsRules.MuteDays), null, null), now, zone);

    public (CommandResult Result, CoachingView? View) Unmute(string? topic, DateTimeOffset now, TimeZoneInfo zone) =>
        Muting(topic, null, now, zone);

    private (CommandResult, CoachingView?) Muting(string? topic, CoachingRow? mute, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (topic is null || !FocusGoals.Topics.Contains(topic)) return (CommandResult.BadTopic, null);
        return Coaching(now, zone, (store, _) =>
        {
            var mutes = store.LoadCoaching().Where(r => r.Kind == "mute" && r.Topic != topic).ToList();
            if (mute is not null) mutes.Add(mute);
            store.SaveCoaching("mute", mutes);
            return CommandResult.Ok;
        });
    }

    private (CommandResult, CoachingView?) Coaching(DateTimeOffset now, TimeZoneInfo zone, Func<IFlightStore, bool, CommandResult> change)
    {
        try
        {
            var store = _recorder.Store;
            var draft = ScoreDraft.Current;
            var (rows, completed) = Book(zone, draft);
            var result = change(store, FocusGoals.IsOpen(rows, completed));
            return result == CommandResult.Ok
                ? (result, FocusGoals.View(rows, completed, store.LoadCoaching(), now, zone, draft, CentrelineTold))
                : (result, null);
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }
}
