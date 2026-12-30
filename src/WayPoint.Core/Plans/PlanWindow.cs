using System.Text.RegularExpressions;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plans;

/// <summary>Where a job's window starts, all it may show and the script it runs there, for the plugin of the flight's planner.</summary>
/// <param name="Made">How the path begins on which the site shows the plan that was made.</param>
/// <param name="SignInHosts">Where the site's sign-in leads.</param>
public sealed record PlanPlace(string Title, Uri Start, PageRules Rules, string Script, string Made, IReadOnlyList<string> SignInHosts)
{
    /// <summary>As <see cref="PageRequest.Account"/>.</summary>
    public string? Account { get; init; }
}

/// <summary>
/// Makes a plan on the planner's own page in wayPoint's window: one job at a time. The window is hidden while wayPoint works
/// and shown when the pilot asks for it, or from the start when the pilot makes the press. While wayPoint is locked nothing is
/// looked at or pressed, and the pilot closing the window ends the job. What is read and pressed on the page is the planner's
/// plugin's; whether there is anything to press, and that it goes to the page once at most, is decided here.
/// </summary>
/// <param name="place">Asked at each job. It asks nothing of a plugin; null opens no window.</param>
public sealed class PlanWindow(IPageWindowHost host, TimeProvider clock, Func<PlanJob, PlanPlace?> place, Action<string>? log = null,
    Action<IReadOnlyList<RawAirframe>>? airframes = null) : IPlanHandOver
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How long the flight's yes is good for, if nothing takes it back. The plugin's part is one call without a wait, so this is for
    /// a PC under load alone.
    /// </summary>
    public static readonly TimeSpan YesLasts = TimeSpan.FromSeconds(2);

    private TimeProvider Clock => clock;
    private bool MayShow => host.MayShow();

    private sealed class Running(PlanJob job, PlanPlace to)
    {
        public PlanJob Job = job;
        public readonly Uri Start = to.Start;
        public readonly PlanSteps Steps = new(to.Start, job.Fields, job.Pressed, to.Made, to.SignInHosts, presses: job.Presses);
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        /// <summary>From just before an act or a press until it is over.</summary>
        public bool AtWork;
        public MakingStep? Told;
        public bool Shown = !job.Presses;
        /// <summary>The press is asked for and not handed to the page yet; and the pilot took it back before it was.</summary>
        public bool Asking, TakenBack;
    }

    private readonly object _gate = new();
    private Running? _running;

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    public bool Works
    {
        get { lock (_gate) return _running is { } running && (running.AtWork || running is { Job.Presses: true, Steps.Step.Works: true }); }
    }

    /// <summary>Said to be at work first, and only then asked: who takes the hand away does it the other way round.</summary>
    private bool Begins(Running running)
    {
        lock (_gate) running.AtWork = true;
        return running.Job.Told.MayAct;
    }

    /// <summary>The plan id of the job under way, if any.</summary>
    public string? Making
    {
        get { lock (_gate) return _running?.Job.Fields.FirstOrDefault(f => f.Holds == PlanningValue.Tag)?.Sent; }
    }

    public void Make(PlanJob job)
    {
        if (place(job) is not { } to)
        {
            Stop();
            job.Told.NoPage();
            return;
        }
        var start = to.Start;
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
                    open.Window?.Again();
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
        lock (_gate) running = _running = new(job, to);
        var window = host.Open(new(to.Title, start, to.Rules, to.Script, () => PilotClosed(running))
            { Plugin = job.On.Plugin, Account = to.Account, Browser = () => running.Job.Told.UseBrowser() }, end => Ended(running, end));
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

    /// <summary>The pilot closed the window: the job ends, and the page opens again only on a press.</summary>
    private void PilotClosed(Running running)
    {
        lock (_gate)
        {
            if (_running != running) return;
            End(running);
            _running = null;
            running.Job.Told.Step(new(MakingAt.Closed));
        }
        Note(running, "closed by the pilot");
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
            Note(running, "not available");
            running.Job.Told.NoWindow();
            return;
        }
        // A window that crashed is closed for good too.
        if (end == PageEnd.Crashed) running.Window?.Close();
        Note(running, "closed");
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
            if (!Current(running) || !running.Job.Told.MayAct) return;
            var (on, sent) = (running.Job.On, running.Job.Fields);
            bool shown;
            lock (_gate) shown = running.Shown;
            var answer = await window.AskAsync(PlanMaking.Look(sent), acts: false);
            // The page was so at this time, however long the plugin takes to read it.
            var seen = clock.GetUtcNow();
            if (!Current(running)) return;
            var look = answer?.Json is { } json ? await on.ReadAsync(json, sent, running.Stop.Token) : answer is { Check: true } ? PageLook.Checking : null;
            if (!Current(running)) return;
            if (look is not null) airframes?.Invoke(look.Airframes);
            var next = running.Steps.Look(look, answer?.Address, answer?.Document ?? 0, seen, shown);
            if (next is PlanNext.Press or PlanNext.Reopen && !Begins(running)) return;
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
                    Note(running, "briefing");
                    running.Job.Told.BriefingSeen();
                    return;
            }
            Tell(running);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Note(running, $"a look failed ({e.GetType().Name})"); }
        finally
        {
            lock (_gate) running.AtWork = false;
            running.One.Release();
        }
    }

    private async Task Press(Running running, IPageWindow window, PlanNext.Press press)
    {
        // The flight records the press before the click, and says no once it no longer wants the plan.
        lock (_gate) (running.Asking, running.TakenBack) = (true, false);
        var told = running.Job.Told;
        var yes = await told.MayPressAsync();
        var may = yes;
        lock (_gate)
        {
            may &= !running.TakenBack;
            if (!may) running.Asking = false;
        }
        if (yes && (!may || !Current(running))) told.NotPressed();
        if (!may)
        {
            Refused();
            return;
        }
        if (!Current(running)) return;
        // From here on the press is used, whatever comes of it: only the site says whether there is a plan.
        var (job, form) = (running.Job, new Form(this, running, window, press));
        var pressed = false;
        try { pressed = (await job.On.MakeAsync(() => job.Told.SwitchedOn, job.Fields, press.Values, form, running.Stop.Token)).Is(out var state) && state == ActState.Done; }
        // Given up with its window, or a fault of the core's own: what went to the page is told below.
        catch (Exception) { }
        var went = form.Over();
        if (went != Went.ToThePage) told.NotPressed();
        if (!Current(running)) return;
        if (went == Went.TakenBack) Refused();
        else if (went == Went.Nowhere && !job.Told.SwitchedOn)
        {
            // Switched off since the flight's yes: the press is the pilot's, as when it is off before.
            Refused();
            job.Told.Step(new(MakingAt.Yours));
        }
        else
        {
            // Without an answer the pilot looks: it is never said that there is no plan, and never pressed again.
            running.Steps.PressMade(clock.GetUtcNow(), pressed && went == Went.ToThePage);
            if (went == Went.Nowhere) Note(running, "no press was made");
        }

        // The flight has said why, if there was something to say.
        void Refused()
        {
            running.Steps.Refused(press.Origin);
            running.Told = running.Steps.Step;
        }
    }

    private enum Went { Nowhere, TakenBack, ToThePage }

    /// <summary>The page for one press. It is taken back, or it goes to the page: both are decided under the window's gate.</summary>
    private sealed class Form(PlanWindow of, Running running, IPageWindow window, PlanNext.Press press) : IOpenForm
    {
        private readonly long _yes = of.Clock.GetTimestamp();
        private bool _went, _over;

        public async Task<Answer<string>> PressAsync(CancellationToken ct)
        {
            static Answer<string> No(string why) => Answer.CantTell<string>(why);
            // Locked away or switched off since the look: the plugin may have taken its time.
            var wanted = of.MayShow && running.Job.Told.SwitchedOn;
            lock (of._gate)
            {
                if (!wanted || _went || _over || of._running != running || running.TakenBack || of.Clock.GetElapsedTime(_yes) > YesLasts) return No("the press is not wanted now");
                (_went, running.Asking) = (true, false);
            }
            return await window.AskAsync(PlanMaking.Press(press.Origin, press.Values), acts: true, press.Document).WaitAsync(ct) switch
            {
                { Json.Length: > PluginPages.LongestAnswer } => No("the page's answer is too long"),
                { Json: { } json } => Answer.Of(json),
                _ => No("the page said nothing"),
            };
        }

        /// <summary>The plugin's call is back, or was given up: nothing it still does reaches the page.</summary>
        public Went Over()
        {
            lock (of._gate)
            {
                (_over, running.Asking) = (true, false);
                return _went ? Went.ToThePage : running.TakenBack ? Went.TakenBack : Went.Nowhere;
            }
        }
    }

    /// <param name="what">Words of the core's alone.</param>
    private void Note(Running running, string what) => log?.Invoke($"{running.Job.On.Name} window: {what}");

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
        Note(running, Regex.Replace(step.At.ToString(), "(?<=.)(?=[A-Z])", " ").ToLowerInvariant());
    }
}
