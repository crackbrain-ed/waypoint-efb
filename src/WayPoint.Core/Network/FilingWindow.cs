using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Network;

/// <summary>Where a job's window starts, all it may show and the script it runs there, for the plugin of the job's network.</summary>
/// <param name="Title">Of the window wayPoint works in, on which the pilot may have to sign in.</param>
/// <param name="LookTitle">Of one that is only looked at.</param>
/// <param name="SignInHosts">Where every page is a step of signing in.</param>
public sealed record FilingPlace(string Title, string LookTitle, Uri Start, PageRules Rules, string Script, IReadOnlyList<string> SignInHosts)
{
    /// <summary>As <see cref="PageRequest.Account"/>.</summary>
    public string? Account { get; init; }
}

/// <summary>
/// Files the plan by pressing the one button of the filing page in wayPoint's window: one job at a time. The window is
/// hidden while wayPoint works, and shown when the pilot asks for it. What is read and pressed on the form is the plugin's of the
/// job's network; whether there is anything to press, and that it goes to the page once at most, is decided here.
/// </summary>
/// <param name="place">Asked when a window opens. It asks nothing of a plugin; null opens none.</param>
public sealed class FilingWindow(IPageWindowHost host, TimeProvider clock, Func<FilingJob, FilingPlace?> place, Action<string>? log = null,
    Action<string, SessionState>? session = null) : IFilingHandOver
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How long the flight's yes is good for, if nothing takes it back. The plugin's part is one call without a wait, so this is for
    /// a PC under load alone.
    /// </summary>
    public static readonly TimeSpan YesLasts = TimeSpan.FromSeconds(2);

    private sealed class Running(FilingJob job, FilingPlace to)
    {
        public FilingJob Job = job;
        public readonly FilingPlace To = to;
        public readonly Uri Start = to.Start;
        public readonly FilingSteps? Steps = job.LookOnly || job.Text is null ? null : new(to.Start, job.Text, filed: job.Filed, signInHosts: to.SignInHosts);
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        /// <summary>From just before an act or a press until it is over.</summary>
        public bool AtWork;
        public FilingStep? Told;
        public bool Shown = job.LookOnly;
        public SessionState? Session;
        /// <summary>The press is asked for and not handed to the page yet; and the pilot took it back before it was.</summary>
        public bool Asking, TakenBack;
        public volatile bool Sent;
        /// <summary>How often the site answered since the press that its page has expired.</summary>
        public int Expired;
    }

    // A form whose token has expired.
    private const int PageExpired = 419;

    private const string Look = """{"do":"look"}""";

    private TimeProvider Clock => clock;
    private readonly object _gate = new();
    private Running? _running;

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    public bool Works
    {
        get { lock (_gate) return _running is { } running && (running.AtWork || running.Steps?.Step.Works == true); }
    }

    /// <summary>Said to be at work first, and only then asked: who takes the hand away does it the other way round.</summary>
    private bool Begins(Running running)
    {
        lock (_gate) running.AtWork = true;
        return running.Job.Told.MayAct;
    }

    public void File(FilingJob job)
    {
        if (place(job) is not { } to)
        {
            Stop();
            job.Told.NoWindow();
            return;
        }
        var start = to.Start;
        var mayOpen = host.Until(start) is null;
        Running running;
        lock (_gate)
        {
            if (_running is { } open && open.Job.FlightId == job.FlightId && (open.Start == start || job.LookOnly))
            {
                // While wayPoint works there is nothing to look at.
                if (open.Steps is not null && (open.Told ?? open.Steps.Step).Works) return;
                // The page after a press may be an error, and that window opens nothing again: the pilot looks in one that can't press.
                // The sign-in it waits for is done in this one, which sees when it is done.
                if (!(open.Sent && job.LookOnly && mayOpen) || open.Told is { Waits: true })
                {
                    open.Shown = true;
                    // Its address may hold an older plan: opened afresh for a job at another one only when nothing is pressed there any more.
                    if (open.Start == start || open.Steps is { MayPress: false }) open.Window?.Again();
                    else open.Window?.Front();
                    return;
                }
                // The filled form again would invite a second filing.
                if (open.Start == start)
                {
                    start = Unfilled(start);
                    to = to with { Start = start };
                }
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
        lock (_gate) running = _running = new(job, to);
        if (!Open(running, start, end => Ended(running, end)) || running.Steps is null) return;
        Tell(running);
        _ = Watch(running);
    }

    private static Uri Unfilled(Uri start) => new UriBuilder(start) { Query = "" }.Uri;

    /// <summary>False when the job was over before its window was there.</summary>
    private bool Open(Running running, Uri start, Action<PageEnd> ended)
    {
        var to = running.To;
        // No script runs in a window that only looks.
        var script = running.Steps is null ? "function () { return null; }" : to.Script;
        var window = host.Open(new(running.Steps is null ? to.LookTitle : to.Title, start, to.Rules, script, () =>
        {
            lock (_gate) running.Shown = false;
        })
        {
            Plugin = running.Job.On.Plugin, Account = to.Account,
            Answered = status => { if (status == PageExpired && running.Sent) Interlocked.Increment(ref running.Expired); },
        }, ended);
        lock (_gate)
        {
            if (_running != running)
            {
                window.Close();
                return false;
            }
            running.Window = window;
            if (running.Shown) window.Front();
            return true;
        }
    }

    /// <summary>The page after the press has expired: a new window, as the one that pressed opens nothing again.</summary>
    private void OpenAfterPress(Running running)
    {
        var start = Unfilled(running.Start);
        if (host.Until(start) is not null) return;
        lock (_gate)
        {
            if (_running != running) return;
            running.Window?.Close();
        }
        Note(running, "the page has expired, opened again");
        // Told as a crash: without a window the pilot's browser would open the filled form.
        Open(running, start, end => Ended(running, end == PageEnd.NotAvailable ? PageEnd.Crashed : end));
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
            Note(running, "not available");
            running.Job.Told.NoWindow();
            return;
        }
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
        if (running?.Window is not { } window || running.Steps is not { } steps) return;
        await running.One.WaitAsync();
        try
        {
            if (!Current(running) || !running.Job.Told.MayAct) return;
            bool shown;
            lock (_gate) shown = running.Shown;
            var answer = await window.AskAsync(Look, acts: false);
            // The page was so at this time, however long the plugin takes to read it.
            var seen = clock.GetUtcNow();
            if (!Current(running)) return;
            var look = answer?.Json is { } json ? await running.Job.On.ReadAsync(json, running.Stop.Token) : answer is { Check: true } ? FilingSteps.Checking : null;
            if (!Current(running)) return;
            if (look is not null && answer is { Check: false, Address: { } address } && FilingSteps.Session(look, address, running.Start, running.To.SignInHosts) is { } state
                && state != running.Session)
            {
                running.Session = state;
                session?.Invoke(running.Job.On.Plugin, state);
            }
            var next = steps.Look(look, answer?.Address, answer?.Document ?? 0, seen, shown, Volatile.Read(ref running.Expired));
            if (next is FilingNext.Press or FilingNext.Reopen && !Begins(running)) return;
            switch (next)
            {
                case FilingNext.Press press:
                    await Press(running, steps, window, press);
                    break;
                case FilingNext.Reopen when running.Sent:
                    OpenAfterPress(running);
                    break;
                case FilingNext.Reopen:
                    window.Go(running.Start);
                    break;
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

    private async Task Press(Running running, FilingSteps steps, IPageWindow window, FilingNext.Press press)
    {
        // The flight records the press before the click, and says no once it no longer wants the filing.
        lock (_gate) (running.Asking, running.TakenBack) = (true, false);
        var may = await running.Job.Told.MayPressAsync();
        lock (_gate)
        {
            may &= !running.TakenBack;
            if (!may) running.Asking = false;
        }
        if (!may)
        {
            Refused();
            return;
        }
        if (!Current(running)) return;
        // From here on the press is used, whatever comes of it: only the feed says whether it was filed.
        var form = new Form(this, running, window, press);
        var pressed = false;
        try { pressed = (await running.Job.On.FileAsync(() => running.Job.Told.SwitchedOn, press.Values, form, running.Stop.Token)).Is(out var state) && state == ActState.Done; }
        // Given up with its window, or a fault of the core's own: what went to the page is told below.
        catch (Exception) { }
        switch (form.Over())
        {
            case Went.ToThePage:
                steps.PressMade(clock.GetUtcNow());
                if (!pressed) Note(running, "the click did not answer");
                break;
            case Went.TakenBack:
                Refused();
                break;
            // The plugin asked for no press, or too late. The flight has it as used, so none follows.
            default:
                steps.NotMade();
                Note(running, "no press was made");
                break;
        }

        // The flight has said why.
        void Refused()
        {
            steps.Refused();
            running.Told = steps.Step;
        }
    }

    private enum Went { Nowhere, TakenBack, ToThePage }

    /// <summary>The form for one press. It is taken back, or it goes to the page: both are decided under the window's gate.</summary>
    private sealed class Form(FilingWindow of, Running running, IPageWindow window, FilingNext.Press press) : IOpenForm
    {
        private readonly long _yes = of.Clock.GetTimestamp();
        private bool _went, _over;

        public async Task<Answer<string>> PressAsync(CancellationToken ct)
        {
            static Answer<string> No(string why) => Answer.CantTell<string>(why);
            // The values the steps judged, and none of the plugin's.
            var command = JsonSerializer.Serialize(new { @do = "press", origin = press.Origin, values = press.Values });
            lock (of._gate)
            {
                if (_went || _over || of._running != running || running.TakenBack || of.Clock.GetElapsedTime(_yes) > YesLasts) return No("the press is not wanted now");
                (_went, running.Sent, running.Asking) = (true, true, false);
            }
            return await window.AskAsync(command, acts: true, press.Document).WaitAsync(ct) switch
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
    private void Note(Running running, string what) => log?.Invoke($"{running.Job.On.Name} filing window: {what}");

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
        Note(running, Regex.Replace(step.At.ToString(), "(?<=.)(?=[A-Z])", " ").ToLowerInvariant());
    }
}
