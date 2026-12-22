using System.Text.RegularExpressions;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;

namespace WayPoint.Core.Network;

/// <summary>
/// Files the plan by pressing the one button of the filing page in wayPoint's window: one job at a time. The window is
/// hidden while wayPoint works, and shown when the pilot asks for it.
/// </summary>
public sealed class FilingWindow(IPageWindowHost host, TimeProvider clock, Func<PlanSite> site, Action<string>? log = null,
    Action<SessionState>? session = null) : IFilingHandOver
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    private sealed class Running(FilingJob job, Uri start)
    {
        public FilingJob Job = job;
        public readonly Uri Start = start;
        public readonly FilingSteps? Steps = job.LookOnly || job.Text is null ? null : new(start, job.Text, filed: job.Filed);
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        public FilingStep? Told;
        public bool Shown = job.LookOnly;
        public SessionState? Session;
        /// <summary>The flight is asked for the press; and the pilot took it back before it was handed to the page.</summary>
        public bool Asking, TakenBack;
    }

    private readonly object _gate = new();
    private Running? _running;

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    public void File(FilingJob job)
    {
        var to = site();
        var start = to.At(job.Address);
        Running running;
        lock (_gate)
        {
            // The held window of the flight is shown as it stands: nothing is opened again over a filled form.
            if (_running is { } open && open.Job.FlightId == job.FlightId && (open.Start == start || job.LookOnly))
            {
                // While wayPoint works there is nothing to look at.
                if (open.Steps is null || !(open.Told ?? open.Steps.Step).Works)
                {
                    open.Shown = true;
                    open.Window?.Front();
                }
                return;
            }
            End(_running);
            _running = null;
        }
        if (host.Until(start) is { } limited)
        {
            // A window that only looks is the pilot's: nothing is filed when the limit ends.
            job.Told.Step(new(FilingAt.Limited, Shown: limited.Words, Until: job.LookOnly || job.Text is null ? null : limited.At));
            return;
        }
        lock (_gate) running = _running = new(job, start);
        // No script runs in a window that only looks.
        var script = running.Steps is null ? "function () { return null; }" : FilingPageScript.Source;
        var window = host.Open(new(running.Steps is null ? "myVATSIM · wayPoint" : PageTitles.SignInVatsim, start, to.Rules, script, () =>
        {
            lock (_gate) running.Shown = false;
        }), end => Ended(running, end));
        lock (_gate)
        {
            if (_running != running)
            {
                window.Close();
                return;
            }
            running.Window = window;
            if (running.Shown) window.Front();
        }
        if (running.Steps is null) return;
        Tell(running);
        _ = Watch(running);
    }

    public void Stop()
    {
        lock (_gate)
        {
            End(_running);
            _running = null;
        }
    }

    public bool TakeBack()
    {
        lock (_gate)
        {
            if (_running is not { Asking: true } running) return false;
            running.TakenBack = true;
            return true;
        }
    }

    // Callers hold _gate.
    private static void End(Running? running)
    {
        if (running is null) return;
        running.Stop.Cancel();
        running.Window?.Close();
    }

    private void Ended(Running running, PageEnd end)
    {
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            running.Stop.Cancel();
            if (end != PageEnd.NotAvailable && running.Steps is not null) running.Job.Told.Step(end == PageEnd.Limited ? new(FilingAt.Limited, Shown: host.Until(running.Start)?.Words) : new(FilingAt.Closed));
        }
        if (end == PageEnd.NotAvailable)
        {
            log?.Invoke("VATSIM filing window: not available");
            running.Job.Told.NoWindow();
            return;
        }
        if (end == PageEnd.Crashed) running.Window?.Close();
        log?.Invoke("VATSIM filing window: closed");
    }

    private async Task Watch(Running running)
    {
        var stop = running.Stop.Token;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(Every, clock, stop);
                await LookAsync();
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One look at the page, and what follows from it.</summary>
    public async Task LookAsync()
    {
        Running? running;
        lock (_gate) running = _running;
        if (running?.Window is not { } window || running.Steps is not { } steps) return;
        await running.One.WaitAsync();
        try
        {
            if (!Current(running)) return;
            var answer = await window.AskAsync(FilingPageScript.Look(), acts: false);
            if (!Current(running)) return;
            var look = answer?.Json is { } json ? FilingPageScript.Parse(json) : answer is { Check: true } ? FilingLook.Checking : null;
            if (look is not null && answer is { Check: false, Address: { } address } && FilingSteps.Session(look, address, running.Start) is { } state
                && state != running.Session)
            {
                running.Session = state;
                session?.Invoke(state);
            }
            var next = steps.Look(look, answer?.Address, answer?.Document ?? 0, clock.GetUtcNow());
            switch (next)
            {
                case FilingNext.Press press:
                    await Press(running, steps, window, press);
                    break;
                case FilingNext.Reopen:
                    window.Go(running.Start);
                    break;
            }
            Tell(running);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { log?.Invoke($"VATSIM filing window: a look failed ({e.GetType().Name})"); }
        finally { running.One.Release(); }
    }

    private async Task Press(Running running, FilingSteps steps, IPageWindow window, FilingNext.Press press)
    {
        // The flight records the press before the click, and says no once it no longer wants the filing.
        lock (_gate) (running.Asking, running.TakenBack) = (true, false);
        var may = await running.Job.Told.MayPressAsync();
        lock (_gate)
        {
            running.Asking = false;
            // Under the gate: it is taken back, or it goes to the page.
            may &= !running.TakenBack;
        }
        if (!may)
        {
            steps.Refused();
            // The flight has said why.
            running.Told = steps.Step;
            return;
        }
        if (!Current(running)) return;
        var answer = await window.AskAsync(FilingPageScript.Press(press.Values, press.Origin), acts: true, press.Document);
        // Used either way: only the feed says whether it was filed.
        steps.PressMade(clock.GetUtcNow());
        if (answer?.Json is not { } json || !FilingPageScript.Pressed(json)) log?.Invoke("VATSIM filing window: the click did not answer");
    }

    private bool Current(Running running)
    {
        lock (_gate) return _running == running;
    }

    /// <summary>A step is told once. The log gets its name only.</summary>
    private void Tell(Running running)
    {
        var step = running.Steps!.Step;
        lock (_gate)
        {
            if (_running != running || step == running.Told) return;
            if (running is { Shown: true, Told: { } before } && (before.Waits ? !step.Waits : step.Works && before.Works))
            {
                running.Shown = false;
                running.Window?.Hide();
            }
            running.Told = step;
            running.Job.Told.Step(step);
        }
        log?.Invoke($"VATSIM filing window: {Regex.Replace(step.At.ToString(), "(?<=.)(?=[A-Z])", " ").ToLowerInvariant()}");
    }
}
