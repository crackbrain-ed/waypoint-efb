using WayPoint.Core.Insights;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>
/// The logbook behind the Insights pages: completed flights of this source only.
/// </summary>
public sealed partial class FlightSession
{
    public (CommandResult Result, InsightsView? View) Insights(DateTimeOffset now, TimeZoneInfo zone)
    {
        try
        {
            var draft = ScoreDraft.Current;
            var (rows, completed, unread) = Book(zone, draft);
            var coaching = FocusGoals.View(rows, completed, _recorder.Store.LoadCoaching(), now, zone, draft, CentrelineTold);
            return (CommandResult.Ok, LogbookQueries.View(rows, completed, completed - rows.Count - unread, coaching, now, zone, draft,
                _recorder.Store.LoadImported(_source), unread));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>Whether a landing's centreline counts: each one does.</summary>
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
            var (rows, completed, _) = Book(zone, draft);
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
