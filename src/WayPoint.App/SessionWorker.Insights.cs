using System.Diagnostics;
using WayPoint.Core.Insights;
using WayPoint.Core.Session;

namespace WayPoint.App;

public sealed partial class SessionWorker
{
    private const int FlightsATurn = 5;
    /// <summary>Each may need a whole flight of samples.</summary>
    private const int ApproachesATurn = 2;
    /// <summary>The longest a page waits for the logbook to be read. What is still to come then is said in the answer.</summary>
    private static readonly TimeSpan LongestLook = TimeSpan.FromMilliseconds(500);
    /// <summary>How long the book rests after each flight it worked out, against the time that took: about a fifth of one core is used.</summary>
    internal const int BookRests = 4;
    /// <summary>How often a book with nothing to do, or that has to wait for a flight's end, looks again.</summary>
    private static readonly TimeSpan BookWaits = TimeSpan.FromSeconds(5);
    /// <summary>1 once the book is being worked out: there is one such loop.</summary>
    private int _bookLoop;

    /// <summary>The logbook's local time: this PC's. A test sets its own.</summary>
    public TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Local;

    public async Task<(CommandResult Result, InsightsView? View)> InsightsAsync()
    {
        _ = ReadAheadAsync();
        await LookAtBook();
        await LookAtLandings();
        var (result, view) = await Command((s, now) => s.Insights(now, Zone));
        if (view is not { Logbook: [var newest, ..] }) return (result, view);
        // In a turn of its own, so the sim's samples get through. A debrief that can't be read leaves the rest as it is.
        try { view = view with { Home = view.Home with { Latest = (await DebriefAsync(newest.Id)).Debrief } }; }
        catch (Exception e) when (e is not OperationCanceledException) { _log?.Invoke($"The latest debrief was not read: {e.GetType().Name}"); }
        return (result, view);
    }

    /// <summary>The flights behind a number.</summary>
    /// <param name="written">The set as the request has it. One that is not known to its last part is refused before anything is read.</param>
    public async Task<(CommandResult Result, FlightSetView? View)> FlightSetAsync(string? written)
    {
        if (FlightSet.Read(written) is not { } set) return (CommandResult.UnknownSet, null);
        await LookAtBook();
        await LookAtLandings();
        return await Command((s, _) => s.FlightsOf(set, Zone));
    }

    /// <summary>What the page of an answer draws. No track is read for it.</summary>
    public async Task<(CommandResult Result, AnswerPageView? View)> AnswerPageAsync(string id, AnswerChoice choice)
    {
        if (!Answers.Has(id)) return (CommandResult.UnknownAnswer, null);
        if (!Split.Fits(id, choice)) return (CommandResult.UnknownChoice, null);
        await LookAtBook();
        await LookAtLandings();
        return await Command((s, _) => s.AnswerPage(id, Zone, choice));
    }

    public async Task<(CommandResult Result, AnswersView? View)> AnswersAsync(string? type)
    {
        await LookAtBook();
        await LookAtLandings();
        return await Command((s, _) => s.AnswersFor(type, Zone));
    }

    public async Task<(CommandResult Result, SeenView? View)> AnswerSeenAsync(string id, string? type)
    {
        if (!Answers.Has(id)) return (CommandResult.UnknownAnswer, null);
        if (!Split.Fits(id, new(type))) return (CommandResult.UnknownChoice, null);
        await LookAtBook();
        await LookAtLandings();
        return await Command((s, now) => s.SeeAnswer(id, now, Zone, type));
    }

    /// <summary>One track at a time is held in memory for the pages, however many ask.</summary>
    private readonly SemaphoreSlim _flightPages = new(1);

    /// <summary>
    /// What the page of a flight draws. Its track is read a part a turn, so the sim's samples and every other page go in between, and
    /// it is worked out off the session's thread. Also while a flight is recorded.
    /// </summary>
    /// <param name="gone">The page that asked has closed.</param>
    public Task<(CommandResult Result, FlightPageView? View)> FlightPageAsync(string id, CancellationToken gone) =>
        WithTrack(s => s.OpenFlightPage(id, Zone), gone);

    /// <summary>The minutes of a flight, read the same way.</summary>
    public Task<(CommandResult Result, MomentsView? View)> MomentsAsync(string id, CancellationToken gone) =>
        WithTrack(s => s.OpenMoments(id, Zone), gone);

    private async Task<(CommandResult Result, TView? View)> WithTrack<TView>(Func<FlightSession, (CommandResult Result, FlightPageWork<TView>? Page)> open, CancellationToken gone) where TView : class
    {
        await LookAtBook();
        // Its score is the one its debrief has.
        await LookAtLandings();
        using var over = CancellationTokenSource.CreateLinkedTokenSource(gone, _stop.Token);
        await _flightPages.WaitAsync(over.Token);
        try
        {
            var (result, page) = await WithPlans((s, _) => open(s));
            if (page is null) return (result, null);
            BookTurn turn;
            do
            {
                over.Token.ThrowIfCancellationRequested();
                turn = await Command((s, _) => s.ReadTrackOf(page));
            }
            while (turn is BookTurn.Again);
            return turn is BookTurn.Later ? (CommandResult.StoreUnavailable, null) : (CommandResult.Ok, await Task.Run(page.WorkOut));
        }
        finally { _flightPages.Release(); }
    }

    /// <summary>The last approaches, read a few a turn. Works also while the flight file can't keep them.</summary>
    /// <param name="type">A type of the book. Null: all of them.</param>
    /// <param name="count">One of <see cref="InsightsRules.ApproachCounts"/>, as the page wrote it. Null: ten.</param>
    /// <param name="range">One of <see cref="Split.Bands"/>, for the band of a type's approaches. Null: none.</param>
    public async Task<(CommandResult Result, ApproachesView? View)> ApproachesAsync(string? type = null, string? count = null, string? range = null)
    {
        if (range is not null && (type is null || !Split.Bands.Contains(range))) return (CommandResult.UnknownChoice, null);
        if (count is not null && !InsightsRules.ApproachCounts.Any(c => c.ToString(System.Globalization.CultureInfo.InvariantCulture) == count))
            return (CommandResult.UnknownCount, null);
        var most = count is null ? InsightsRules.Approaches : int.Parse(count, System.Globalization.CultureInfo.InvariantCulture);
        // The logbook first: it finds the flights that can't be read.
        await LookAtBook();
        IReadOnlyList<string>? on = null;
        if (type is not null)
        {
            (var known, on) = await Command((s, _) => s.FlightsOn(type, Zone));
            if (on is null) return (known, null);
        }
        while (true)
        {
            var (filled, more) = await Command((s, _) => s.FillApproaches(ApproachesATurn, on, most));
            // An approach that was not read is not one without a recording.
            if (filled != CommandResult.Ok) return (filled, null);
            if (!more) break;
        }
        if (range is not null)
        {
            // What is kept is read in moments. An older flight without it is worked out from its samples: what is not done in time is not in the band's count.
            var (began, ranged) = (Stopwatch.GetTimestamp(), on!.Take(Split.MostOf(range)).ToList());
            while (Stopwatch.GetElapsedTime(began) < LongestLook && await Command((s, _) => s.FillApproaches(ApproachesATurn, ranged, int.MaxValue)) is (CommandResult.Ok, true)) { }
        }
        return await Command((s, _) => s.Approaches(Zone, type, most, range));
    }

    public Task<(CommandResult Result, CoachingView? View)> SaveGoalsAsync(IReadOnlyList<GoalChoice> goals, string? version) =>
        Command((s, now) => s.SaveGoals(goals, version, now, Zone));

    public Task<(CommandResult Result, CoachingView? View)> MuteAsync(string? topic, bool forGood) =>
        Command((s, now) => s.Mute(topic, forGood, now, Zone));

    public Task<(CommandResult Result, CoachingView? View)> UnmuteAsync(string? topic) => Command((s, now) => s.Unmute(topic, now, Zone));

    /// <summary>
    /// Reads the logbook ahead, so Insights opens at once, and then works out again the flights whose values are of an earlier method.
    /// It goes on for as long as wayPoint runs, in small steps beside everything else. Nothing waits for it and nothing depends on it.
    /// </summary>
    public async Task ReadAheadAsync()
    {
        if (Interlocked.Exchange(ref _bookLoop, 1) == 1) return;
        while (!_stop.IsCancellationRequested)
        {
            TimeSpan rest;
            try { rest = await BookStep(); }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                _log?.Invoke($"The logbook was not read ahead: {e.GetType().Name}");
                rest = BookWaits;
            }
            try { await Task.Delay(rest, _stop.Token); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>One step of the book. A flight is worked out off the session's thread, so a press or a page waits for no more than a part of its reading.</summary>
    /// <returns>How long to rest.</returns>
    private async Task<TimeSpan> BookStep()
    {
        var began = Stopwatch.GetTimestamp();
        TimeSpan Rest() => Stopwatch.GetElapsedTime(began) * BookRests;

        var (turn, work) = await Command((s, _) => s.BookNext switch
        {
            BookTurn.Work => s.NextBookWork(),
            BookTurn.Read when s.FillBook(FlightsATurn).Result == CommandResult.Ok => (BookTurn.Read, null),
            _ => (BookTurn.Later, null),
        });
        if (turn is BookTurn.Later or BookTurn.Done) return BookWaits;
        if (turn is BookTurn.Read)
        {
            await PlansRead();
            return Stopwatch.GetElapsedTime(began);
        }
        if (work is null)
        {
            await PlansRead();
            return Rest();
        }
        do turn = await Command((s, _) => s.ReadTrackOf(work));
        while (turn is BookTurn.Again);
        if (turn is BookTurn.Later) return BookWaits;
        if (turn is not BookTurn.Work) return Rest();
        IReadOnlyList<Metric>? metrics = null;
        var why = "";
        try { metrics = await Task.Run(work.WorkOut); }
        // Too little memory says nothing about the flight.
        catch (Exception e) when (e is not OutOfMemoryException) { why = e.GetType().Name; }
        if (_stop.IsCancellationRequested) return TimeSpan.Zero;
        await Command((s, _) =>
        {
            if (metrics is not null) s.BookWorked(work, metrics);
            else s.BookFailed(work, why);
            return true;
        });
        return Rest();
    }

    private Task PlansRead() => _session.KeptPlans.Reading is { } reading ? reading.WaitAsync(_stop.Token) : Task.CompletedTask;

    /// <summary>
    /// Reads what the logbook lacks a few flights a turn, so the sim's samples get through, and no longer than a moment: a page never
    /// waits for the whole book. A file that can't be read is left for the look itself to answer.
    /// </summary>
    private async Task LookAtBook()
    {
        var began = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(began) < LongestLook && (await Command((s, _) => s.FillBook(FlightsATurn))).More)
            if (_session.KeptPlans.Reading is { } reading && LongestLook - Stopwatch.GetElapsedTime(began) is { Ticks: > 0 } left)
                await Task.WhenAny(reading, Task.Delay(left, _stop.Token));
    }

    /// <summary>The same for the landings that say whether the scenery of a runway fits. True when flights came.</summary>
    private async Task<bool> LookAtLandings()
    {
        var (began, any) = (Stopwatch.GetTimestamp(), false);
        while (Stopwatch.GetElapsedTime(began) < LongestLook)
        {
            var (read, more) = await Command((s, _) => s.FillLandings(FlightsATurn));
            any |= read;
            if (!more) break;
            if (_session.KeptPlans.Reading is { } reading && LongestLook - Stopwatch.GetElapsedTime(began) is { Ticks: > 0 } left)
                await Task.WhenAny(reading, Task.Delay(left, _stop.Token));
        }
        return any;
    }

    /// <summary>It waits off the channel. The planner's guard ends each reading.</summary>
    public async Task<T> WithPlans<T>(Func<FlightSession, DateTimeOffset, T> look)
    {
        var (seen, missed) = await Command((s, now) =>
        {
            s.KeptPlans.TakeMissed();
            var seen = look(s, now);
            return (seen, s.KeptPlans.TakeMissed());
        });
        if (missed is null) return seen;
        await missed.WaitAsync(_stop.Token);
        return await Command(look);
    }
}
