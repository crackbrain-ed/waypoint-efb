using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>Wires the window's job and its answers to the session's channel.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The flight whose plan the window is making. Used on the session's channel only.</summary>
    private string? _job;
    /// <summary>What that window tells its flight, with the values its form was filled in with.</summary>
    private Told? _told;
    /// <summary>How often a job was stopped here: what a stopped one still says of its steps is dropped.</summary>
    private int _planStops;
    /// <summary>A page was seen in one of the windows, and the read it asks for has not answered yet.</summary>
    private FollowUp? _followUp;

    private sealed class FollowUp(string flightId, ReadReason reason)
    {
        public readonly string FlightId = flightId;
        public readonly ReadReason Reason = reason;
        public bool Reading;
    }

    /// <summary>On the session's channel. False when the window is not to be used for this flight.</summary>
    /// <param name="asked">The pilot pressed for the page. Only then does it open once more after wayPoint's press.</param>
    private bool MakePlan(FlightSession session, string id, bool asked)
    {
        var told = new Told(this, id) { Asked = asked, Planner = session.PlannerId, Pilot = _plans?.Setup.Of(session.PlannerId).Pilot };
        if (session.PlanJobFor(id, told) is not { } job) return false;
        told.Job = job;
        (_job, _told) = (id, told);
        // An open window keeps what it said: another press only brings it to the front.
        if (!session.WindowUp(id)) session.Making(id, new(job.Pressed ? MakingAt.Pressed : job.Presses ? MakingAt.Working : MakingAt.Yours));
        // One window per site: the check's or the sign-in's goes, and the step looks itself.
        StopSignIn(session.PlannerId);
        session.HandOver.Make(job);
        return true;
    }

    /// <summary>
    /// "Use my browser instead", from the window's notice or from the page: the choice is kept, the window closes, and the same
    /// filled page opens in the pilot's browser.
    /// </summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> UseBrowserAsync(string id)
    {
        if (_plans is not { } plans) return await Command((_, _) => CommandResult.NotPlanFlight);
        if (await plans.Setup.InBrowserAsync(plans.Setup.Programs.Declared(_session.PlannerId)) != SetupResult.Ok) return await Command((_, _) => CommandResult.StoreUnavailable);
        return await Command((s, _) =>
        {
            if (!s.PlanInBrowser(id)) return CommandResult.NotPlanFlight;
            var (result, address) = s.OpenPlanPage(id);
            if (address is not null) plans.Opener.Open(address);
            return result;
        });
    }

    /// <summary>Before a command answers and after each work item: a plan's or a booking's job that is no longer wanted ends. It starts nothing.</summary>
    private void EndWindows()
    {
        try
        {
            if (_job is { } job && !_session.WindowWanted(job))
            {
                if (_session.HandOver.TakeBack()) _session.PressGivenBack(job);
                _session.DropMaking();
                EndPlan();
            }
            // Generate is the pilot's again: the window stays for them, and a press allowed just before is not made.
            else if (_job is { } mine && _plans is { } plans && !plans.Setup.Of(_session.PlannerId).On(SettingUse.MakePlan) && _session.HandOver.TakeBack())
            {
                _session.PressGivenBack(mine);
                _session.Making(mine, new(MakingAt.Yours));
            }
            // Allowed and not made yet, and the form is not this flight's any more. A yes still to be asked for is judged when it is.
            else if (_job is { } its && _told is { } told && _session.PlanPressed(its) && !told.Still(_session) && _session.HandOver.TakeBack())
            {
                _session.PressGivenBack(its);
                PlanChanged(_session, its);
            }
        }
        finally
        {
            try { BookingJobs(); }
            finally
            {
                try { EndJumpseat(); }
                finally { EndSwitch(); }
            }
        }
    }

    private void EndPlan()
    {
        (_job, _told) = (null, null);
        _planStops++;
        _session.HandOver.Stop();
    }

    /// <summary>The form was filled in for another flight than this one is now: its window goes, and a new one opens on the pilot's press.</summary>
    private void PlanChanged(FlightSession session, string id)
    {
        EndPlan();
        session.Making(id, new(MakingAt.Changed));
    }

    /// <summary>After each work item: jobs no longer wanted end, and the briefing's read is kept wanted.</summary>
    private void Window()
    {
        EndWindows();
        if (_followUp is { } f && _session.FlightId != f.FlightId) _followUp = null;
        // Never served by a read that began earlier: it goes first, and is made after the one under way.
        if (_followUp is { Reading: false } wanted && !_held.Contains(wanted.Reason)) _held.Insert(0, wanted.Reason);
    }

    /// <summary>The page's own read is over, or none can be made: it never stays on "reading".</summary>
    private void FollowUpRead()
    {
        if (_followUp is not { FlightId: var id, Reason: var reason }) return;
        _followUp = null;
        if (reason == ReadReason.BookingSeen)
        {
            // Said only while the booking ask is still open: a plan that was found has closed it.
            if (_session.BookingStepOf(id) is not { At: WayPoint.Core.Booking.BookingAt.AlreadyBooked })
                _session.Booking(id, new(WayPoint.Core.Booking.BookingAt.NoPlanYet), _source.Clock.GetUtcNow());
            return;
        }
        // A window opened since then speaks for itself.
        if (_session.MakingOf(id) is { At: MakingAt.Reading }) _session.Making(id, new(MakingAt.NotFound));
    }

    private sealed class Told(SessionWorker worker, string id) : IPlanJobTold
    {
        /// <summary>Set before the job is handed over.</summary>
        public PlanJob? Job;
        public bool Asked { get; init; }
        /// <summary>Whom the planner knew the pilot by when the form was filled in.</summary>
        public PlannerId? Pilot { get; init; }
        /// <summary>The flight's planner.</summary>
        public string? Planner { get; init; }
        private readonly int _stops = worker._planStops;

        private bool Stopped => _stops != worker._planStops;

        public void Step(MakingStep step) => worker.Post(s =>
        {
            if (!Stopped) s.Making(id, step);
        });

        /// <summary>On the session's channel.</summary>
        public bool Still(FlightSession session) => Job is { } job && worker._plans?.Setup.Of(Planner).Pilot == Pilot && session.StillPlans(job);

        public bool MayAct => worker._hasHand;
        public bool SwitchedOn => worker._plans?.Setup.Of(Planner).On(SettingUse.MakePlan) == true;

        public async Task<bool> MayPressAsync()
        {
            try
            {
                return await worker.Command((s, now) =>
                {
                    if (Stopped) return false;
                    if (!s.WindowWanted(id) || Still(s)) return s.MayPress(id, now);
                    worker.PlanChanged(s, id);
                    return false;
                });
            }
            catch (OperationCanceledException) { return false; }
        }

        // Also of a job that was stopped: its yes was the flight's only one.
        public void NotPressed() => worker.Post(s => s.PressGivenBack(id));

        public void BriefingSeen() => worker.Post(s =>
        {
            s.Making(id, new(MakingAt.Reading));
            // Told late, after a cancel and a Start, it must not take the next flight's follow-up.
            if (s.FlightId == id) worker._followUp = new(id, ReadReason.BriefingSeen);
        });

        public void NoWindow() => InBrowser(MakingAt.NoRuntime);
        public void NoPage() => InBrowser(MakingAt.InBrowser);

        private void InBrowser(MakingAt why) => worker.Post(s =>
        {
            if (Stopped || !s.WindowWanted(id) || Job is not { } job) return;
            // After wayPoint's press a plan may be there: the filled page is not put before the pilot again by itself.
            if (Asked || !s.PressMade(id)) worker._plans?.Opener.Open(job.Address);
            s.Making(id, new(why));
        });

        public void UseBrowser() => _ = Task.Run(async () =>
        {
            try { await worker.UseBrowserAsync(id); }
            catch (Exception e) { worker._log?.Invoke($"The change to the browser failed: {e.GetType().Name}"); }
        });
    }

    private void Post(Action<FlightSession> work) => _work.Writer.TryWrite((s, _) => work(s));
}
