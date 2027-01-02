using WayPoint.Core.Aircraft;
using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>A flight whose track is still to be read for a page, a part at a time.</summary>
public abstract record TrackWork(string FlightId)
{
    internal List<TrackRow> Rows { get; } = [];
    /// <summary>Its track is damaged: the page is told without it.</summary>
    internal bool Unreadable { get; set; }
}

/// <summary>What a page draws of such a flight. <see cref="WorkOut"/> runs beside the session, once the track is read.</summary>
public sealed record FlightPageWork<TView>(string FlightId, Func<IReadOnlyList<TrackRow>?, TView> With) : TrackWork(FlightId)
{
    public TView WorkOut() => With(Unreadable ? null : Rows);
}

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
            var (rows, completed, unread) = WholeBook(zone, draft);
            var (held, counted) = (_recorder.Store.LoadCoaching(), BookRow.Counted(rows));
            var coaching = FocusGoals.View(counted, completed - rows.Count + counted.Count, held, now, zone, draft, BookRow.CentrelineTold);
            return (CommandResult.Ok, LogbookQueries.View(rows, completed, completed - rows.Count - unread, coaching, now, zone, draft,
                _recorder.Store.LoadImported(_source), unread, new(Places, NextFlight(rows), _recorder.Store.LoadCutOff(_source),
                    SimTells(StateAt(now)) ? _standing : null, Answers.Seen(held))));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    private (int Airports, Airports.AirportDirectory? Directory, PlacesFlown Held)? _places;
    /// <summary>It remembers what it looked up, so it is kept until the airports it goes by change.</summary>
    private PlacesFlown Places
    {
        get
        {
            if (_places is not { } p || p.Airports != _airportsRead || !ReferenceEquals(p.Directory, Directory))
                _places = p = (_airportsRead, Directory, new(Directory ?? Airports.AirportDirectory.Empty, _airports));
            return p.Held;
        }
    }

    /// <summary>
    /// The flight that is held and not over yet, or else the plan already made at the planner. Such a plan can be the one that was flown last:
    /// only one made after that flight ended is still to be flown.
    /// </summary>
    private NextFlight? NextFlight(IReadOnlyList<BookRow> rows)
    {
        if (_flight is { Status: FlightStatus.Open or FlightStatus.Interrupted } flight)
        {
            var plan = Plan?.Picked;
            string? Code(string? planned, string? typed) => KnownAirports.IsCode(planned) ? planned : KnownAirports.IsCode(typed) ? typed : null;
            if (Code(plan?.Destination.Icao, flight.Start?.To) is not { } to) return null;
            var type = AircraftOf.Type(flight, plan) ?? rows.LastOrDefault(r => r.Flight.Title is not null && r.Flight.Title == flight.AircraftTitle)?.Aircraft ?? flight.AircraftTitle;
            return new(Code(plan?.Origin.Icao, flight.Start?.From), to, type,
                plan is { Times: { EstOn: { } on, EstIn: { } stand } } && stand > on ? (stand - on).TotalMinutes : null, flight.Start?.At ?? flight.StartedAt);
        }
        return UnflownPlan(rows) is { } made ? new(KnownAirports.IsCode(made.From) ? made.From : null, made.To, made.AircraftIcao) : null;
    }

    private PlanOffer? UnflownPlan(IReadOnlyList<BookRow> rows)
    {
        var last = rows.Count == 0 ? null : rows[^1].Flight;
        return _latestPlan is { } made && KnownAirports.IsCode(made.To) && !(made.MadeAt <= (last?.OnBlocks ?? last?.Landed ?? last?.At)) ? made : null;
    }

    private readonly Dictionary<string, ApproachRecord?> _approaches = [];
    private const int KeptATurn = 50;

    /// <summary>
    /// Reads the approaches the last ones still need, newest first. A flight from before
    /// version 10 gets its points from its samples, in a step of its own; one that can't be read is left out.
    /// </summary>
    /// <param name="on">The flights they are of, as <see cref="FlightsOn"/> has them. Null: every flight.</param>
    /// <param name="max">Of them so many worked out; of those that are kept, which take a moment each, up to <see cref="KeptATurn"/>.</param>
    /// <param name="count">How many are drawn.</param>
    public (CommandResult Result, bool More) FillApproaches(int max, IReadOnlyList<string>? on = null, int count = InsightsRules.Approaches)
    {
        try
        {
            var (store, drawn, kept, workedOut) = (_recorder.Store, 0, 0, 0);
            foreach (var id in on ?? store.LoadCompleted(_source).Reverse().Where(f => !f.Stopped).Select(f => f.Id))
            {
                if (id == OpenToChange || !_approaches.TryGetValue(id, out var held))
                {
                    if (kept == KeptATurn || workedOut == max) return (CommandResult.Ok, true);
                    held = _approaches[id] = ReadApproach(store, id, out var asKept);
                    if (asKept) kept++; else workedOut++;
                }
                if (held is { Points.Count: > 0 } && !_unreadableFlights.Contains(id) && ++drawn == count) break;
            }
            return (CommandResult.Ok, false);
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, false);
        }
    }

    /// <summary>The ids of the flights on a type, the newest first. While flights are still to be read a type may be theirs, so none is refused.</summary>
    public (CommandResult Result, IReadOnlyList<string>? Ids) FlightsOn(string type, TimeZoneInfo zone)
    {
        try
        {
            var (rows, _, unread) = Book(zone, ScoreDraft.Current);
            var on = rows.Where(r => r.Aircraft == type).Select(r => r.Flight.Id).Reverse().ToList();
            return on.Count == 0 && unread == 0 ? (CommandResult.UnknownType, null) : (CommandResult.Ok, on);
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>The approaches read so far: <see cref="FillApproaches"/> goes before it.</summary>
    /// <param name="type">Those of this type alone. Null: of every flight.</param>
    /// <param name="range">The flights of the band, as <see cref="Core.Insights.Split.Bands"/> has them. Null: no band.</param>
    public (CommandResult Result, ApproachesView? View) Approaches(TimeZoneInfo zone, string? type = null, int count = InsightsRules.Approaches, string? range = null)
    {
        try
        {
            List<FlownApproach> drawn = [];
            var leftOut = 0;
            var (rows, _, unread) = Book(zone, ScoreDraft.Current);
            foreach (var row in rows.Reverse().Where(r => type is null || r.Aircraft == type))
            {
                if (!_approaches.TryGetValue(row.Flight.Id, out var read)) continue;
                if (read is not { Points.Count: > 0 } a) { leftOut++; continue; }
                drawn.Add(new(row.Flight.Id, row.Date, row.Flight.Departure, row.To, row.Aircraft, a.TouchdownSpeedKt, row.Stable1000, row.Stable500,
                    a.FlapsReason, a.GearReason, a.Points));
                if (drawn.Count == count) break;
            }
            var ranged = range is null ? null : Core.Insights.Split.In(rows.Where(r => type is null || r.Aircraft == type).ToList(), range);
            return (CommandResult.Ok, new(drawn, leftOut)
            {
                Unread = unread,
                Band = ranged is null ? null : ApproachBand.Of(range!, ranged.Select(r => (_approaches.TryGetValue(r.Flight.Id, out var read), read))),
            });
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>The kept points, else worked out from the samples and kept. Null for a flight whose rows can't be read.</summary>
    private ApproachRecord? ReadApproach(IFlightStore store, string id, out bool asKept)
    {
        asKept = false;
        try
        {
            var open = id == OpenToChange;
            if (!open && store.LoadApproach(id) is { Method: FinalApproach.Method, Points: not null } kept)
            {
                asKept = true;
                return kept;
            }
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
                ? (result, FocusGoals.View(rows, completed, store.LoadCoaching(), now, zone, draft, BookRow.CentrelineTold))
                : (result, null);
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>The flights behind a number. A set that names a type or a registration of none of them is refused, and as long as some are still to be read none is.</summary>
    public (CommandResult Result, FlightSetView? View) FlightsOf(FlightSet set, TimeZoneInfo zone)
    {
        try
        {
            var draft = ScoreDraft.Current;
            var (rows, _, unread) = Book(zone, draft);
            if (unread == 0 && set.NamesAnUnknown(rows)) return (CommandResult.UnknownSet, null);
            var rules = new SetRules(BookRow.CentrelineTold, FocusGoals.RateOf(FocusGoals.Chosen(_recorder.Store.LoadCoaching()), draft));
            return (CommandResult.Ok, FlightSetView.Of(set, rows, rules, unread));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>What the page of an answer draws, from the book as it is held. While flights are still to be read a type may be theirs, so none is refused.</summary>
    public (CommandResult Result, AnswerPageView? View) AnswerPage(string id, TimeZoneInfo zone, AnswerChoice? choice = null)
    {
        try
        {
            var (rows, _, unread) = Book(zone, ScoreDraft.Current);
            if (choice is not null && !Core.Insights.Split.Fits(id, choice)) return (CommandResult.UnknownChoice, null);
            if (IsUnknown(choice?.Type, rows, unread)) return (CommandResult.UnknownType, null);
            return Answers.One(id, rows, unread, BookRow.CentrelineTold, Answers.Seen(_recorder.Store.LoadCoaching()), choice) is { } answer
                ? (CommandResult.Ok, AnswerPages.Of(answer, rows, BookRow.CentrelineTold, choice, unread)) : (CommandResult.UnknownAnswer, null);
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    private static bool IsUnknown(string? type, IReadOnlyList<BookRow> rows, int unread) => type is not null && unread == 0 && !rows.Any(r => r.Aircraft == type);

    /// <summary>The answers of the first page, those of one type for this one.</summary>
    /// <param name="type">Null: the one flown last.</param>
    public (CommandResult Result, AnswersView? View) AnswersFor(string? type, TimeZoneInfo zone)
    {
        try
        {
            var (rows, _, unread) = Book(zone, ScoreDraft.Current);
            return IsUnknown(type, rows, unread) ? (CommandResult.UnknownType, null)
                : (CommandResult.Ok, Answers.Of(rows, unread, BookRow.CentrelineTold, Answers.Seen(_recorder.Store.LoadCoaching()), type));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>A second opening within this of the one kept writes nothing: it would tell nothing new, and a press costs the disk nothing.</summary>
    private static readonly TimeSpan SeenAgain = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Keeps when an answer was opened, for the whole book and not for one device. Only a type of the book is taken, so there is one
    /// row for each question and type of it at most.
    /// </summary>
    /// <param name="type">Null: the one flown last.</param>
    public (CommandResult Result, SeenView? View) SeeAnswer(string id, DateTimeOffset now, TimeZoneInfo zone, string? type = null)
    {
        try
        {
            var store = _recorder.Store;
            var held = store.LoadCoaching();
            var (rows, _, unread) = Book(zone, ScoreDraft.Current);
            var choice = new AnswerChoice(type);
            if (!Core.Insights.Split.Fits(id, choice)) return (CommandResult.UnknownChoice, null);
            if (IsUnknown(type, rows, unread)) return (CommandResult.UnknownType, null);
            if (Answers.One(id, rows, unread, BookRow.CentrelineTold, Answers.Seen(held), choice) is not { } answer) return (CommandResult.UnknownAnswer, null);
            // Without an answer there is no page that was opened.
            if (answer.State != Answers.Answered) return (CommandResult.AnswerNotYet, null);
            var topic = Answers.SeenTopic(id, answer.Type);
            var seen = held.Where(r => r.Kind == Answers.SeenKind).ToList();
            if (seen.FirstOrDefault(r => r.Topic == topic) is { } before && now >= before.At && now - before.At < SeenAgain) return (CommandResult.Ok, new(id, answer.Type, before.At));
            store.SaveCoaching(Answers.SeenKind, [.. seen.Where(r => r.Topic != topic), new(Answers.SeenKind, topic, now, null, null, null)]);
            return (CommandResult.Ok, new(id, answer.Type, now));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>
    /// The page of a flight of the book without what its track says: see <see cref="ReadTrackOf(TrackWork)"/>. An id that is not in
    /// the book is looked up nowhere else.
    /// </summary>
    public (CommandResult Result, FlightPageWork<FlightPageView>? Page) OpenFlightPage(string id, TimeZoneInfo zone)
    {
        try
        {
            var store = _recorder.Store;
            if (OpenInBook(id, zone) is not var (ids, rows, at, flight, plan)) return (CommandResult.NoFlight, null);
            var (events, since) = (store.LoadEvents(id), store.LoadSince(FlightStore.Since1016));
            // The flights beside it may still be to be read: their ids are known.
            ids.RemoveAll(_unreadableFlights.Contains);
            var place = ids.IndexOf(id);
            var page = FlightPage.Of(rows, at, plan.Plan, plan.Unread, RealTableView.Of(TwinToCompare(flight))) with
            {
                Before = place > 0 ? ids[place - 1] : null, After = place + 1 < ids.Count ? ids[place + 1] : null,
            };
            return (CommandResult.Ok, new(id, track => FlightPage.With(page, flight, plan.Plan, track, events, since)));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>The minutes of a flight of the book, read as <see cref="OpenFlightPage"/> is.</summary>
    public (CommandResult Result, FlightPageWork<MomentsView>? Moments) OpenMoments(string id, TimeZoneInfo zone)
    {
        try
        {
            var store = _recorder.Store;
            if (OpenInBook(id, zone) is not var (_, rows, at, flight, plan)) return (CommandResult.NoFlight, null);
            var (row, events, briefing) = (rows[at], store.LoadEvents(id), store.LoadBriefing(id));
            return (CommandResult.Ok, new(id, track => FlightMoments.Of(row, flight, plan.Plan, plan.Unread, briefing, track, events)));
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>A flight of this book that is over, among the others. Null: there is none of this id.</summary>
    /// <returns>The ids of the book, its rows and which of them it is.</returns>
    private (List<string> Ids, IReadOnlyList<BookRow> Rows, int At, StoredFlight Flight, KeptPlan Plan)? OpenInBook(string id, TimeZoneInfo zone)
    {
        var store = _recorder.Store;
        var ids = store.LoadCompleted(_source).Select(f => f.Id).Where(f => !_unreadableFlights.Contains(f)).ToList();
        if (!ids.Contains(id)) return null;
        // While the book is still being read it goes before the others.
        FromBook(id);
        // A stopped flight stands beside those that count, and beside no others.
        var rows = WholeBook(zone, ScoreDraft.Current).Rows.Where(r => !r.Stopped || r.Flight.Id == id).ToList();
        var at = rows.FindIndex(r => r.Flight.Id == id);
        if (at < 0 || store.Load(id) is not { } flight) return null;
        return (ids, rows, at, flight, PlanOf(flight, store.LoadPlan(id)));
    }

    /// <summary>Reads the next part of its track, also while a flight is recorded. Again: there is more. Later: the flight file can't be used.</summary>
    public BookTurn ReadTrackOf(TrackWork page)
    {
        try
        {
            var part = _recorder.Store.LoadTrack(page.FlightId, page.Rows.Count == 0 ? long.MinValue : page.Rows[^1].Seq, RowsATurn);
            page.Rows.AddRange(part);
            return part.Count < RowsATurn ? BookTurn.Work : BookTurn.Again;
        }
        catch (StoreException e) when (IsOfFlight(e))
        {
            page.Unreadable = true;
            return BookTurn.Done;
        }
        catch (StoreException) { return BookTurn.Later; }
    }
}
