using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Network;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>Wires the filing window's job and its answers to the session's channel.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The flight being filed in the window, its network, and the pilot's id there it was started under.</summary>
    private (string FlightId, string Network, MemberId Id)? _filingJob;
    /// <summary>The job whose press was allowed. Until it goes to the page it is taken back once a fact it was allowed on is gone.</summary>
    private FilingTold? _filingYes;
    /// <summary>How often a job was stopped here: what a stopped one still says is dropped.</summary>
    private int _filingStops;

    /// <summary>
    /// Before a command answers and after each work item: a job that is over ends, so a press it was allowed is not made any more.
    /// It starts nothing, so it may run more than once.
    /// </summary>
    private void EndFiling()
    {
        if (_plans is not { Filing: { } window } plans || _filingJob is not { } job) return;
        if (_session.FilingHeld(job.FlightId) && plans.Setup.Of(job.Network).Member == job.Id)
        {
            if (_filingYes is not { } yes || yes.Still(_session, _source.Clock.GetUtcNow())) return;
            _filingYes = null;
            if (window.TakeBack()) _session.FilingTakenBack(job.FlightId);
            return;
        }
        (_filingJob, _filingYes) = (null, null);
        _filingStops++;
        try { window.Stop(); }
        // A window stopped from here tells the flight nothing itself.
        finally { _session.FilingStopped(job.FlightId); }
    }

    /// <summary>On the session's channel, once after each piece of work: a job that is over ends, and a due one starts.</summary>
    private void FilingJobs(FlightSession session, DateTimeOffset now)
    {
        if (_plans is not { Filing: { } window }) return;
        EndFiling();
        if (!Acts) return;
        if (session.FlightId is not { } id) return;
        var told = new FilingTold(this, id);
        if (session.FilingDue(told, now) is { } due) File(window, told, due);
    }

    /// <summary>On the session's channel.</summary>
    private void File(IFilingHandOver window, FilingTold told, FilingJob job)
    {
        if (_plans?.Setup.Of(job.On.Plugin).Member is not { } member) return;
        (told.PlanId, told.Network, told.Name) = (job.PlanId, job.On.Plugin, job.On.Name);
        _filingJob = (job.FlightId, job.On.Plugin, member);
        // A yes belongs to its own job. A job that only looks can leave the window as it is, with the press still under way.
        if (!job.LookOnly) _filingYes = null;
        // One window per site: the check's or the sign-in's goes, and the step looks itself.
        StopSignIn(job.On.Plugin);
        window.File(job);
    }

    /// <summary>The filing ask's button: wayPoint's window, or what it always did.</summary>
    /// <param name="site">The airline's site, or the network's filing page in the pilot's browser, whatever wayPoint does itself.</param>
    public Task<(CommandResult Result, Snapshot Snapshot)> OpenFilingAsync(string id, bool site = false) => HandCommand((s, _) =>
    {
        var window = _plans?.Filing;
        var told = new FilingTold(this, id);
        var (result, address, job) = s.OpenFilingWindow(id, site || window is null, told);
        if (job is not null)
        {
            // Without a runtime the press does what it did before wayPoint had a window.
            // With the press used, the page without the values.
            told.Fallback = s.FilingRecordOf?.PressedAt is null && !s.IsAway ? s.OpenFiling(id).Address : job.Address;
            File(window!, told, job);
        }
        else if (address is not null)
        {
            // The pilot files there: a press of wayPoint's that was allowed just before must not come as a second filing.
            if (window?.TakeBack() == true) s.FilingTakenBack(id);
            _plans?.Opener.Open(address);
        }
        return result;
    });

    /// <summary>"File it again": the job itself starts as the first one did, once a feed was read.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> FileAgainAsync(string id) => HandCommand((s, now) => s.FileAgain(id, now));

    public Task<(CommandResult Result, Snapshot Snapshot)> GoOnUnfiledAsync(string id) => Command((s, now) => s.GoOnUnfiled(id, now));

    private sealed class FilingTold(SessionWorker worker, string id) : IFilingJobTold
    {
        /// <summary>Set before the window has the job.</summary>
        public string PlanId = "", Network = "", Name = "";
        /// <summary>The page to open when there is no window and the pilot pressed for one.</summary>
        public Uri? Fallback;
        private readonly int _stops = worker._filingStops;

        private bool Stopped => _stops != worker._filingStops;

        public void Step(FilingStep step) => worker._work.Writer.TryWrite((s, _) =>
        {
            if (!Stopped) s.FilingStepped(id, step);
        });

        public bool MayAct => worker.Acts;
        public bool SwitchedOn => worker._plans?.Setup.Of(Network).On(SettingUse.File) == true;

        /// <summary>The ID can change before the job is stopped: no press under another one.</summary>
        private bool Current => !Stopped && worker._filingJob is { } job && worker._plans?.Setup.Of(job.Network).Member == job.Id;

        /// <summary>On the session's channel.</summary>
        public bool Still(FlightSession session, DateTimeOffset now) => Current && session.StillFiles(id, PlanId, Network, now);

        public async Task<bool> MayPressAsync()
        {
            try
            {
                return await worker.Command((s, now) =>
                {
                    if (!Current || !s.MayFile(id, PlanId, now)) return false;
                    worker._filingYes = this;
                    return true;
                });
            }
            catch (Exception e)
            {
                // No answer is a no: the window never presses on one.
                worker._log?.Invoke($"{Name} filing: the press could not be asked for ({e.GetType().Name})");
                return false;
            }
        }

        public void NoWindow() => worker._work.Writer.TryWrite((s, _) =>
        {
            if (Stopped || !s.FilingHeld(id)) return;
            if (Fallback is not null) worker._plans?.Opener.Open(Fallback);
            s.FilingStepped(id, new(FilingAt.NoRuntime));
        });
    }
}
