using WayPoint.Core.Plans;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>Wires the window's job and its answers to the session's channel.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The flight whose plan the window is making. Used on the session's channel only.</summary>
    private string? _job;
    /// <summary>A page was seen in one of the windows, and the read it asks for has not answered yet.</summary>
    private FollowUp? _followUp;

    private sealed class FollowUp(string flightId, ReadReason reason)
    {
        public readonly string FlightId = flightId;
        public readonly ReadReason Reason = reason;
        public bool Reading;
    }

    /// <summary>On the session's channel. False when the window is not to be used for this flight.</summary>
    private bool MakePlan(FlightSession session, string id)
    {
        var told = new Told(this, id);
        if (session.PlanJobFor(id, told) is not { } job) return false;
        told.Address = job.Address;
        _job = id;
        // An open window keeps what it said: another press only brings it to the front.
        if (!session.WindowUp(id)) session.Making(id, new(job.Pressed ? MakingAt.Pressed : job.Presses ? MakingAt.Working : MakingAt.Yours));
        // One window per site: the check's or the sign-in's goes, and the step looks itself.
        _plans?.Sessions?.Stop(SignInSites.Plan);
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
        if (await plans.Setup.SimBriefInBrowserAsync(true) != SetupResult.Ok) return await Command((_, _) => CommandResult.StoreUnavailable);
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
                _job = null;
                _session.DropMaking();
                _session.HandOver.Stop();
            }
            // Generate is the pilot's again: the window stays for them, and a press allowed just before is not made.
            else if (_job is { } mine && _plans?.Setup.Settings.MakePlan == false && _session.HandOver.TakeBack())
                _session.Making(mine, new(MakingAt.Yours));
        }
        finally { BookingJobs(); }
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
        public Uri? Address;

        public void Step(MakingStep step) => worker.Post(s => s.Making(id, step));

        public bool SwitchedOn => worker._plans?.Setup.Settings.MakePlan == true;

        public async Task<bool> MayPressAsync()
        {
            try { return await worker.Command((s, now) => s.MayPress(id, now)); }
            catch (OperationCanceledException) { return false; }
        }

        public void BriefingSeen() => worker.Post(s =>
        {
            s.Making(id, new(MakingAt.Reading));
            // Told late, after a cancel and a Start, it must not take the next flight's follow-up.
            if (s.FlightId == id) worker._followUp = new(id, ReadReason.BriefingSeen);
        });

        public void NoWindow() => worker.Post(s =>
        {
            if (!s.WindowWanted(id) || Address is null) return;
            worker._plans?.Opener.Open(Address);
            s.Making(id, new(MakingAt.NoRuntime));
        });

        public void UseBrowser() => _ = Task.Run(async () =>
        {
            try { await worker.UseBrowserAsync(id); }
            catch (Exception e) { worker._log?.Invoke($"The change to the browser failed: {e.GetType().Name}"); }
        });
    }

    private void Post(Action<FlightSession> work) => _work.Writer.TryWrite((s, _) => work(s));
}
