using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>What the book has to do next.</summary>
public enum BookTurn
{
    /// <summary>Flights to be read as they are kept.</summary>
    Read,
    /// <summary>A flight to work out.</summary>
    Work,
    /// <summary>Something was done or is being read: ask again.</summary>
    Again,
    /// <summary>Not now: a flight is recorded, or the flight file can't be used.</summary>
    Later,
    Done,
}

/// <summary>One flight to be worked out. Its track is read a part at a time, and then <see cref="WorkOut"/> runs beside the session.</summary>
/// <param name="From">What the rows of its track say.</param>
/// <param name="Keep">False without its plan: what comes out then holds for this run alone.</param>
public sealed record BookWork(string FlightId, Func<IReadOnlyList<TrackRow>, IReadOnlyList<Metric>> From, bool Keep)
{
    internal List<TrackRow> Rows { get; } = [];
    public IReadOnlyList<Metric> WorkOut() => From(Rows);
}

/// <summary>
/// The logbook in memory, the newest flight first: read as its rows are kept, and then, while nothing is recorded, worked out one
/// flight at a time where the rows are of a method before this one's.
/// </summary>
public sealed partial class FlightSession
{
    /// <summary>The flights a look reads itself. A book this small is whole at each look, and a goal opens at as many.</summary>
    private const int ReadAtOnce = InsightsRules.GoalFlights;
    /// <summary>The rows of a track that are read in one turn: about an hour of a flight, so a long one holds nothing up.</summary>
    internal const int RowsATurn = 4000;

    private readonly Dictionary<string, LogbookFlight> _book = [];
    /// <summary>Counts each change: a flight whose plan was read late takes its own place.</summary>
    private int _bookVersion;
    private readonly HashSet<string> _unreadableFlights = [];
    /// <summary>The flights the book lacks, newest first, from one look at the list.</summary>
    private readonly List<string> _toRead = [];
    /// <summary>Nothing has come to the list since it was looked at.</summary>
    private bool _bookListed;
    /// <summary>Every flight was read once. Until then the pages beside the logbook are told of none: a part of them would count too few.</summary>
    private bool _bookWhole;
    private IReadOnlyCollection<LogbookFlight> BookTold => _bookWhole ? [.. _book.Values.Where(f => !EndJudge.WasStopped(f.Judged))] : [];

    /// <summary>The held flight until it is put away: its rows can still change, so it is never kept.</summary>
    private string? OpenToChange => _flight is { Status: FlightStatus.Completed } f && f.Id != _doneId && !IsOver(f) ? f.Id : null;

    /// <summary>What the book does by itself next. Read: it lacks flights, or has not looked since one may have come.</summary>
    public BookTurn BookNext => !NothingRecorded ? BookTurn.Later : !_bookListed || _toRead.Count > 0 ? BookTurn.Read : BookTurn.Work;

    /// <summary>
    /// Reads up to <paramref name="max"/> flights the book does not have yet, as their rows are kept: no track is read. More: there
    /// are others, or a plan is still being read. The list is looked at once, not at each step.
    /// </summary>
    public (CommandResult Result, bool More) FillBook(int max)
    {
        try
        {
            if (_toRead.Count == 0) ListBook();
            for (var (at, turn) = (0, 0); at < _toRead.Count && turn < max; turn++)
            {
                var id = _toRead[at];
                bool? waits = false;
                var flight = BookLacks(id) ? ReadForBook(id, ref waits) : null;
                if (waits is true)
                {
                    at++;
                    continue;
                }
                _toRead.RemoveAt(at);
                if (flight is null) continue;
                _book[id] = flight;
                if (_bookWhole) _bookVersion++;
            }
            if (!_bookWhole && _toRead.Count == 0) (_bookWhole, _bookVersion) = (true, _bookVersion + 1);
            return (CommandResult.Ok, _toRead.Count > 0);
        }
        catch (StoreException)
        {
            _toRead.Clear();
            _bookListed = false;
            return (CommandResult.StoreUnavailable, false);
        }
    }

    private void InBook(LogbookFlight flight)
    {
        _book[flight.Id] = flight;
        _bookVersion++;
        if (flight.PlanUnread) _bookListed = false;
    }

    /// <summary>A flight as the book has it, read now where it is not in it yet. Null: it can't be read.</summary>
    private LogbookFlight? FromBook(string id)
    {
        if (!BookLacks(id) && _book.TryGetValue(id, out var held) && id != OpenToChange) return held;
        if (ReadForBook(id) is not { } flight) return null;
        if (id != OpenToChange) InBook(flight);
        return flight;
    }

    private void ListBook()
    {
        var ids = _recorder.Store.LoadCompleted(_source).Select(f => f.Id).ToList();
        var held = ids.ToHashSet();
        foreach (var gone in _book.Keys.Where(k => !held.Contains(k)).ToList())
        {
            _book.Remove(gone);
            _bookVersion++;
        }
        ids.Reverse();
        _toRead.AddRange(ids.Where(BookLacks));
        _bookListed = true;
    }

    /// <summary>One in the book without its plan is read again once the planner may be asked.</summary>
    private bool BookLacks(string id) => !_unreadableFlights.Contains(id) && id != OpenToChange
        && (!_book.TryGetValue(id, out var had) || (had.PlanUnread && !_keptPlans.RestingFor(ReaderOf(had.On))));

    /// <summary>Null, and remembered, for a flight whose own rows can't be read. One whose plan is being read is read without it.</summary>
    private LogbookFlight? ReadForBook(string id, IReadOnlyList<Metric>? worked = null)
    {
        bool? waits = null;
        return ReadForBook(id, ref waits, worked);
    }

    /// <param name="waits">Set, and nothing is read, when the flight's plan is being read. Null: it is read without its plan then.</param>
    /// <param name="worked">What was worked out just now. Null: what is kept, of whatever method.</param>
    private LogbookFlight? ReadForBook(string id, ref bool? waits, IReadOnlyList<Metric>? worked = null)
    {
        try
        {
            var store = _recorder.Store;
            if (store.Load(id) is not { } flight) return null;
            var record = store.LoadPlan(id);
            var plan = PlanOf(flight, record);
            var givenUp = plan.Unread && _keptPlans.RestingFor(ReaderOf(Scenarios.Of(flight.Start)));
            if (plan.Unread && waits is not null && !givenUp)
            {
                waits = true;
                return null;
            }
            // The flight that was flown just now is the one its debrief shows: it is worked out with it.
            var metrics = worked ?? (id == OpenToChange ? MetricsOf(flight, kept: plan) : Kept(store.LoadMetrics(id)).Metrics);
            return LogbookFlight.From(flight, plan.Plan, store.LoadEnds(id), metrics, store.LoadEvents(id), store.LoadNetwork(id), Scenarios.Of(flight.Start),
                record?.PickedAt, store.LoadSince(FlightStore.Since1016)) with { PlanUnread = plan.Unread, PlanGivenUp = givenUp, NotWorkedOut = metrics.Count == 0 };
        }
        catch (StoreException e) when (IsOfFlight(e))
        {
            _log?.Invoke($"A flight can't be read for the logbook: {e.Message}");
            _unreadableFlights.Add(id);
            return null;
        }
    }

    /// <summary>
    /// The kept metrics as they may be told, and whether nothing has to be worked out: they are of this method, or this method could not
    /// work them out. Then the ones of before that still stand are all there will be.
    /// </summary>
    private static (IReadOnlyList<Metric> Metrics, bool Current) Kept(IReadOnlyList<Metric> held)
    {
        IReadOnlyList<Metric> own = held.Any(m => m.Key == MetricKeys.Failed) ? held.Where(m => m.Key != MetricKeys.Failed).ToList() : held;
        if (!held.Any(m => m.Key == MetricKeys.Failed && m.Method == FlightMetrics.Method))
            return (own.Where(m => MetricMethods.Stands(m.Method, m.Key)).ToList(), own.Count > 0 && own.All(m => m.Method == FlightMetrics.Method));
        return ([.. own.Select(m => MetricMethods.Stands(m.Method, m.Key) ? m with { Method = FlightMetrics.Method } : CantTell(m.Key, m.Unit, m.Sources)),
            CantTell(MetricKeys.Failed, null, "track")], true);
    }

    private static Metric CantTell(string key, string? unit, string sources) => new(key, null, unit, Confidence.CantTell, Reasons.Unreadable, FlightMetrics.Method, sources);

    /// <summary>
    /// The next flight to work out: those without a value yet first, then the newest, with all that is needed of it read but its track: see <see cref="ReadTrackOf"/>.
    /// Never while a flight is recorded.
    /// </summary>
    public (BookTurn Turn, BookWork? Work) NextBookWork()
    {
        if (!NothingRecorded) return (BookTurn.Later, null);
        if (_book.Values.Where(f => f.Id != OpenToChange && (f.NotWorkedOut || f.Metrics.Any(m => m.Method != FlightMetrics.Method)))
            .MaxBy(f => (f.WaitsFor(MetricKeys.Score), f.FirstSampleAt)) is not { Id: var id }) return (BookTurn.Done, null);
        try
        {
            var store = _recorder.Store;
            if (store.Load(id) is not { } flight)
            {
                _book.Remove(id);
                _bookVersion++;
                return (BookTurn.Again, null);
            }
            // A page may have worked it out since.
            if (Kept(store.LoadMetrics(id)).Current)
            {
                Reread(id);
                return (BookTurn.Again, null);
            }
            var plan = PlanOf(flight, store.LoadPlan(id));
            if (plan.Unread && !_keptPlans.RestingFor(ReaderOf(Scenarios.Of(flight.Start)))) return (BookTurn.Again, null);
            var (events, briefing, runways) = (store.LoadEvents(id), store.LoadBriefing(id), Runways);
            return (BookTurn.Work, new(id, rows => FlightMetrics.From(flight, rows, events, plan.Plan, plan.Unread, runways, briefing), !plan.Unread));
        }
        catch (StoreException e) when (IsOfFlight(e))
        {
            CantWorkOut(id, e.Message);
            return (BookTurn.Again, null);
        }
        catch (StoreException) { return (BookTurn.Later, null); }
    }

    /// <summary>Reads the next part of its track, which is only read. Work: all of it is there. Again: there is more.</summary>
    public BookTurn ReadTrackOf(BookWork work)
    {
        if (!NothingRecorded || !_book.ContainsKey(work.FlightId)) return BookTurn.Later;
        try
        {
            var part = _recorder.Store.LoadTrack(work.FlightId, work.Rows.Count == 0 ? long.MinValue : work.Rows[^1].Seq, RowsATurn);
            work.Rows.AddRange(part);
            return part.Count < RowsATurn ? BookTurn.Work : BookTurn.Again;
        }
        catch (StoreException e) when (IsOfFlight(e))
        {
            CantWorkOut(work.FlightId, e.Message);
            return BookTurn.Done;
        }
        catch (StoreException) { return BookTurn.Later; }
    }

    /// <summary>Puts what was worked out in the place of the old rows. A flight that is recorded by now goes first: this one is done anew after it.</summary>
    public void BookWorked(BookWork work, IReadOnlyList<Metric> metrics)
    {
        if (!NothingRecorded || !_book.ContainsKey(work.FlightId)) return;
        try { if (work.Keep) _recorder.Store.SaveMetrics(work.FlightId, metrics); }
        catch (StoreException e) { _log?.Invoke($"The flight's metrics could not be saved: {e.Message}"); }
        Reread(work.FlightId, metrics);
    }

    /// <summary>A flight that can't be worked out by this method. That is kept beside its old rows, so it is not tried again before the next method.</summary>
    public void BookFailed(BookWork work, string why)
    {
        if (NothingRecorded && _book.ContainsKey(work.FlightId)) CantWorkOut(work.FlightId, why);
    }

    private void CantWorkOut(string id, string why)
    {
        _log?.Invoke($"A flight can't be worked out for the logbook: {why}");
        var failed = CantTell(MetricKeys.Failed, null, "track");
        IReadOnlyList<Metric> held = [];
        try
        {
            held = _recorder.Store.LoadMetrics(id).Where(m => m.Key != MetricKeys.Failed).ToList();
            _recorder.Store.SaveMetrics(id, [.. held, failed]);
        }
        catch (StoreException e) { _log?.Invoke($"That could not be kept: {e.Message}"); }
        Reread(id, Kept([.. held, failed]).Metrics);
    }

    private void Reread(string id, IReadOnlyList<Metric>? worked = null)
    {
        // The routes and the airlines beside the logbook come from no metric, so they are not made anew for it.
        try
        {
            if (ReadForBook(id, worked) is { } flight) _book[id] = flight;
            // It can't be read any more: it is out of the book, and the next flight has its turn.
            else if (_book.Remove(id)) _bookVersion++;
        }
        catch (StoreException e) { _log?.Invoke($"A flight can't be read for the logbook: {e.Message}"); }
    }

    /// <summary>The fault lies in this flight's own rows, not in the file as a whole. 11 = a damaged page.</summary>
    private static bool IsOfFlight(StoreException e) =>
        e.Code == "store-unreadable" || e.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 11 };

    /// <summary>
    /// Every flight of this source that can be read, how many completed ones there are, and how many of them are still to be read: a look
    /// reads the newest few it lacks and waits for no others.
    /// </summary>
    private (IReadOnlyList<BookRow> Rows, int Completed, int Unread) WholeBook(TimeZoneInfo zone, ScoreDraft draft)
    {
        IReadOnlyList<EarlierFlight> completed;
        // A file that isn't open can also say "unreadable": no list means no logbook.
        try { completed = _recorder.Store.LoadCompleted(_source); }
        catch (StoreException e) { throw new StoreException("store-unavailable", e.Message, e); }
        Dictionary<string, LogbookFlight> read = [];
        var (unread, now) = (0, 0);
        // First, for it may read flights into the book. The one that is still open to change is worked out with it.
        var open = completed.Any(f => f.Id == OpenToChange) && !_unreadableFlights.Contains(OpenToChange!) ? ReadForBook(OpenToChange!) : null;
        var beside = BesideScenery(open is null ? null : (open.Id, open.Metrics));
        foreach (var f in completed.Reverse())
        {
            if (_unreadableFlights.Contains(f.Id)) continue;
            if (_book.TryGetValue(f.Id, out var held) && f.Id != OpenToChange) read[f.Id] = held;
            else if (now == ReadAtOnce) unread++;
            else
            {
                now++;
                if ((f.Id == open?.Id ? open : ReadForBook(f.Id)) is not { } flight) continue;
                read[f.Id] = flight;
                if (f.Id == OpenToChange) continue;
                InBook(flight);
            }
        }
        ReadLogbook();
        return (BookRow.Of(completed, read, _airports, zone, draft, _recorder.Store.LoadSince(FlightStore.Since1016), unread, Places, beside), completed.Count, unread);
    }

    /// <summary>The flights that count: see <see cref="BookRow.Counted"/>.</summary>
    private (IReadOnlyList<BookRow> Rows, int Completed, int Unread) Book(TimeZoneInfo zone, ScoreDraft draft)
    {
        var (rows, completed, unread) = WholeBook(zone, draft);
        var counted = BookRow.Counted(rows);
        return (counted, completed - rows.Count + counted.Count, unread);
    }
}
