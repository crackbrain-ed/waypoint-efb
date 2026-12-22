using System.Text.RegularExpressions;
using WayPoint.Core.Pages;
using WayPoint.Core.Session;

namespace WayPoint.Core.Plans;

/// <summary>Where the window goes: its allow-list, and what stands for the planning address.</summary>
public sealed record PlanSite(PageRules Rules, Func<Uri, Uri> At)
{
    public static PlanSite SimBrief { get; } = new(new PageRules(SimBriefAddress.Origins), address => address);
}

/// <summary>
/// Makes a plan on SimBrief's own page in wayPoint's window: one job at a time. The window is hidden while wayPoint works
/// and shown when the pilot asks for it, or from the start when the pilot presses Generate. While wayPoint is locked nothing is
/// looked at or pressed, and the pilot closing the window ends the job.
/// </summary>
public sealed class PlanWindow(IPageWindowHost host, TimeProvider clock, Func<PlanSite> site, Action<string>? log = null,
    Action<IReadOnlyList<RawAirframe>>? airframes = null) : IPlanHandOver
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    private sealed class Running(PlanJob job, Uri start)
    {
        public PlanJob Job = job;
        public readonly Uri Start = start;
        public readonly PlanSteps Steps = new(start, job.Fields, job.Pressed, presses: job.Presses);
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        public MakingStep? Told;
        public bool Shown = !job.Presses;
        /// <summary>The flight is asked for the press; and the pilot took it back before it was handed to the page.</summary>
        public bool Asking, TakenBack;
    }

    private readonly object _gate = new();
    private Running? _running;

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    /// <summary>The plan id of the job under way, if any.</summary>
    public string? Making
    {
        get { lock (_gate) return _running?.Job.Fields.FirstOrDefault(f => f.Name == "static_id")?.Sent; }
    }

    public Uri Page(FlightValues values, string staticId, string? airframe = null) => SimBriefAddress.Prefill(values, staticId, airframe);

    public void Make(PlanJob job)
    {
        var to = site();
        var start = to.At(job.Address);
        Running running;
        lock (_gate)
        {
            if (_running is { } open && open.Job.FlightId == job.FlightId && open.Start == start)
            {
                open.Job = job;
                // While wayPoint works there is nothing to look at.
                if (!open.Steps.Step.Works)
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
            job.Told.Step(new(MakingAt.Limited, Shown: limited.Words));
            return;
        }
        lock (_gate) running = _running = new(job, start);
        var window = host.Open(new("SimBrief · wayPoint", start, to.Rules, PlanPageScript.Source, () => PilotClosed(running))
            { Browser = () => running.Job.Told.UseBrowser() }, end => Ended(running, end));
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

    /// <summary>The pilot closed the window: the job ends, and SimBrief opens again only on a press.</summary>
    private void PilotClosed(Running running)
    {
        lock (_gate)
        {
            if (_running != running) return;
            End(running);
            _running = null;
            running.Job.Told.Step(new(MakingAt.Closed));
        }
        log?.Invoke("SimBrief window: closed by the pilot");
    }

    private void Ended(Running running, PageEnd end)
    {
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            running.Stop.Cancel();
            // Told under the gate, so no step of this window is told after it.
            if (end != PageEnd.NotAvailable) running.Job.Told.Step(end == PageEnd.Limited ? new(MakingAt.Limited, Shown: host.Until(running.Start)?.Words) : new(MakingAt.Closed));
        }
        if (end == PageEnd.NotAvailable)
        {
            log?.Invoke("SimBrief window: not available");
            running.Job.Told.NoWindow();
            return;
        }
        // A window that crashed is closed for good too.
        if (end == PageEnd.Crashed) running.Window?.Close();
        log?.Invoke("SimBrief window: closed");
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
        // Locked away from the screen: nothing is done where the pilot can't see it.
        if (running?.Window is not { } window || !host.MayShow()) return;
        await running.One.WaitAsync();
        try
        {
            if (!Current(running)) return;
            var answer = await window.AskAsync(PlanPageScript.Look(running.Job.Fields.Select(f => f.Name)), acts: false);
            if (!Current(running)) return;
            var look = answer?.Json is { } json ? PlanPageScript.Parse(json) : answer is { Check: true } ? PageLook.Checking : null;
            if (look is not null) airframes?.Invoke(look.Airframes);
            var next = running.Steps.Look(look, answer?.Address, answer?.Document ?? 0, clock.GetUtcNow());
            switch (next)
            {
                case PlanNext.Press press:
                    await Press(running, window, press);
                    break;
                case PlanNext.Reopen:
                    window.Go(running.Start);
                    break;
                case PlanNext.Finished:
                    lock (_gate)
                    {
                        if (_running != running) return;
                        End(running);
                        _running = null;
                    }
                    log?.Invoke("SimBrief window: briefing");
                    running.Job.Told.BriefingSeen();
                    return;
            }
            Tell(running);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { log?.Invoke($"SimBrief window: a look failed ({e.GetType().Name})"); }
        finally { running.One.Release(); }
    }

    private async Task Press(Running running, IPageWindow window, PlanNext.Press press)
    {
        // The flight records the press before the click, and says no once it no longer wants the plan.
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
            running.Steps.Refused(press.Origin);
            // The flight has said why, if there was something to say.
            running.Told = running.Steps.Step;
            return;
        }
        if (!Current(running)) return;
        var answer = await window.AskAsync(PlanPageScript.Press(press.Values, press.Origin), acts: true, press.Document);
        running.Steps.PressMade(clock.GetUtcNow(), answer?.Json is { } json && PlanPageScript.Pressed(json));
    }

    private bool Current(Running running)
    {
        lock (_gate) return _running == running;
    }

    /// <summary>A step is told once. The log gets its name only.</summary>
    private void Tell(Running running)
    {
        var step = running.Steps.Step;
        lock (_gate)
        {
            if (_running != running || step == running.Told) return;
            // Put away again once wayPoint goes on; where the pilot presses, it is theirs to the end.
            if (running is { Shown: true, Job.Presses: true } && step.Works)
            {
                running.Shown = false;
                running.Window?.Hide();
            }
            running.Told = step;
            running.Job.Told.Step(step);
        }
        log?.Invoke($"SimBrief window: {Regex.Replace(step.At.ToString(), "(?<=.)(?=[A-Z])", " ").ToLowerInvariant()}");
    }
}
