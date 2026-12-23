using WayPoint.Core.Insights;
using WayPoint.Core.Session;

namespace WayPoint.App;

public sealed partial class SessionWorker
{
    private const int FlightsATurn = 5;
    /// <summary>Each may need a whole flight of samples.</summary>
    private const int ApproachesATurn = 2;

    /// <summary>The logbook's local time: this PC's. A test sets its own.</summary>
    public TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Local;

    public async Task<(CommandResult Result, InsightsView? View)> InsightsAsync()
    {
        var (result, view) = await Booked((s, now) => s.Insights(now, Zone));
        if (view is not { Logbook: [var newest, ..] }) return (result, view);
        // In a turn of its own, so the sim's samples get through. A debrief that can't be read leaves the rest as it is.
        try { view = view with { Home = view.Home with { Latest = (await DebriefAsync(newest.Id)).Debrief } }; }
        catch (Exception e) when (e is not OperationCanceledException) { _log?.Invoke($"The latest debrief was not read: {e.GetType().Name}"); }
        return (result, view);
    }

    /// <summary>The last ten approaches, read a few a turn. Works also while the flight file can't keep them.</summary>
    public async Task<(CommandResult Result, ApproachesView? View)> ApproachesAsync()
    {
        // The logbook first: it finds the flights that can't be read.
        await Booked((_, _) => true);
        while (true)
        {
            var (filled, more) = await Command((s, _) => s.FillApproaches(ApproachesATurn));
            // An approach that was not read is not one without a recording.
            if (filled != CommandResult.Ok) return (filled, null);
            if (!more) break;
        }
        return await Booked((s, _) => s.Approaches(Zone));
    }

    public Task<(CommandResult Result, CoachingView? View)> SaveGoalsAsync(IReadOnlyList<GoalChoice> goals, string? version) =>
        Booked((s, now) => s.SaveGoals(goals, version, now, Zone));

    public Task<(CommandResult Result, CoachingView? View)> MuteAsync(string? topic, bool forGood) =>
        Booked((s, now) => s.Mute(topic, forGood, now, Zone));

    public Task<(CommandResult Result, CoachingView? View)> UnmuteAsync(string? topic) => Booked((s, now) => s.Unmute(topic, now, Zone));

    /// <summary>Reads the logbook ahead, so Insights opens at once. Nothing waits for it and nothing depends on it.</summary>
    public async Task ReadAheadAsync()
    {
        try { await Booked((_, _) => true); }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"The logbook was not read ahead: {e.GetType().Name}"); }
    }

    /// <summary>
    /// Reads what the logbook lacks a few flights a turn, so the sim's samples get through, then runs the command. A file
    /// that can't be read is left for the command to answer.
    /// </summary>
    private async Task<T> Booked<T>(Func<FlightSession, DateTimeOffset, T> command)
    {
        while ((await Command((s, _) => s.FillBook(FlightsATurn))).More)
            if (_session.KeptPlans.Reading is { } reading) await reading.WaitAsync(_stop.Token);
        return await Command(command);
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
