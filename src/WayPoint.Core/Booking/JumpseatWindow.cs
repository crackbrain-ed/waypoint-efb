using WayPoint.Core.Pages;

namespace WayPoint.Core.Booking;

/// <param name="Pressed">Submit was pressed, or nobody can tell that it was not.</param>
/// <param name="Proof">The page's message and its menu both named the asked airport after the press.</param>
/// <param name="Message">What vAMSYS said to the press, for the pilot only.</param>
/// <param name="Found">Where vAMSYS has the pilot, when that is not where they pressed from.</param>
public sealed record JumpseatOver(JumpseatAt At, bool Pressed, bool Proof = false, string? Message = null, string? Found = null);

/// <summary>What a jumpseat tells of itself.</summary>
public interface IJumpseatTold
{
    void Step(JumpseatAt at);
    /// <summary>True only after the press is written down. When it says no, it has said why and stopped the window.</summary>
    Task<bool> MayPressAsync();
    /// <summary>The last word of this jumpseat; not told after <see cref="JumpseatWindow.Stop"/>. At is Working when the pilot closed the window before the press.</summary>
    void Over(JumpseatOver over);
}

/// <summary>
/// One jumpseat in one hidden window of wayPoint's own: the route list, its box, one Submit. The window is shown while the
/// pilot has something to do there, and left open for them when wayPoint stops on a page it does not know. Only step names are logged.
/// </summary>
public sealed class JumpseatWindow(IPageWindowHost host, TimeProvider clock, Func<BookingSite, BookingSite> site, Action<string>? log = null,
    Action<SessionState>? session = null)
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    private sealed class Running(JumpseatAsk ask, BookingSite to, IJumpseatTold told)
    {
        public readonly JumpseatAsk Ask = ask;
        public readonly BookingSite To = to;
        public readonly IJumpseatTold Told = told;
        public readonly JumpseatSteps Steps = new(ask, new BookingLimits());
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        public JumpseatAt Said = JumpseatAt.Working;
        public bool Shown, Pressed;
        public SessionState? Session;
    }

    private readonly object _gate = new();
    private Running? _running;
    /// <summary>Over, with its window left open for the pilot.</summary>
    private Running? _left;

    /// <summary>One is at work. A window left open for the pilot is not.</summary>
    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    /// <summary>Over, and its window left open for the pilot.</summary>
    public bool Left
    {
        get { lock (_gate) return _left is not null; }
    }

    /// <summary>When wayPoint's own limit lets the page be opened; null: now.</summary>
    public Outside.OutsideHold? Until(BookingSite airline) => host.Until(site(airline).Start);

    public void Begin(BookingSite airline, JumpseatAsk ask, IJumpseatTold told)
    {
        Stop();
        Running running;
        lock (_gate) running = _running = new(ask, site(airline), told);
        // Outside the gate: it may report the end at once.
        var window = host.Open(new(PageTitles.Jumpseat, running.To.Start, running.To.Rules, JumpseatPageScript.Source, () => PilotClosed(running)),
            end => WindowEnded(running, end));
        lock (_gate)
        {
            if (_running != running)
            {
                window.Close();
                return;
            }
            running.Window = window;
        }
        _ = Watch(running);
    }

    /// <summary>Brings the window to the front: of the jumpseat at work, or the one left open.</summary>
    public bool Show()
    {
        lock (_gate)
        {
            if ((_running ?? _left) is not { } running) return false;
            running.Shown = true;
            running.Window?.Front();
            return true;
        }
    }

    /// <summary>Closes the window left open for the pilot. One at work stays.</summary>
    public void Leave()
    {
        lock (_gate)
        {
            _left?.Window?.Close();
            _left = null;
        }
    }

    /// <summary>Closes the window, and tells nothing.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            foreach (var running in new[] { _running, _left })
            {
                running?.Stop.Cancel();
                running?.Window?.Close();
            }
            (_running, _left) = (null, null);
        }
    }

    /// <summary>
    /// Stops the one at work if its press was not handed to the page, and tells nothing. True: it was stopped, and the press is
    /// certain never to come. False: there is none, or it may have been pressed.
    /// </summary>
    public bool StopUnpressed()
    {
        lock (_gate)
        {
            // Under the gate that the press is marked under, so it is one or the other.
            if (_running is not { Pressed: false }) return false;
            Stop();
            return true;
        }
    }

    private void PilotClosed(Running running)
    {
        lock (_gate)
        {
            if (_left == running)
            {
                _left = null;
                running.Window?.Close();
            }
        }
        Finish(running, new(running.Pressed ? JumpseatAt.NoAnswer : JumpseatAt.Working, running.Pressed));
    }

    private void WindowEnded(Running running, PageEnd end) => Finish(running, running.Pressed ? new(JumpseatAt.NoAnswer, true)
        : new(end switch { PageEnd.NotAvailable => JumpseatAt.NoWindow, PageEnd.Limited => JumpseatAt.Limited, _ => JumpseatAt.NotLoaded }, false));

    private void Finish(Running running, JumpseatOver over, bool show = false)
    {
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            running.Stop.Cancel();
            if (show)
            {
                _left = running;
                running.Window?.Front();
            }
            else running.Window?.Close();
        }
        log?.Invoke($"jumpseat: {over.At}{(over.Pressed ? ", pressed" : "")}");
        running.Told.Over(over);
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

    private bool Current(Running running)
    {
        lock (_gate) return _running == running;
    }

    /// <summary>One look at the page, and what follows from it.</summary>
    public async Task LookAsync()
    {
        Running? running;
        lock (_gate) running = _running;
        // Locked away from the screen: nothing is done where the pilot can't see it. After the press there are only looks.
        if (running?.Window is not { } window || (!running.Pressed && !host.MayShow())) return;
        await running.One.WaitAsync();
        try
        {
            if (!Current(running)) return;
            var answer = await window.AskAsync(JumpseatPageScript.Look(running.Ask), acts: false);
            if (!Current(running)) return;
            var look = answer?.Json is { } json ? JumpseatPageScript.Parse(json) : answer is { Check: true } ? JumpseatLook.Checking(answer.Address) : null;
            if (look is { Ready: true } && answer?.Address is { } at && SessionOf(look, at) is { } state && state != running.Session)
            {
                running.Session = state;
                session?.Invoke(state);
            }
            switch (running.Steps.Look(look, answer?.Address, answer?.Document ?? 0, clock.GetUtcNow()))
            {
                case JumpseatNext.Act act:
                    await window.AskAsync(act.Command, acts: true, act.Document);
                    break;
                case JumpseatNext.Press press:
                    await Press(running, window, press);
                    return;
                case JumpseatNext.Reopen:
                    window.Go(running.To.Start);
                    break;
                case JumpseatNext.Stop stop:
                    Finish(running, new(stop.At, false, Found: stop.Found), stop.Show);
                    return;
                case JumpseatNext.Answered answered:
                    Finish(running, new(answered.InTime ? JumpseatAt.Reading : JumpseatAt.NoAnswer, true, answered.Proof, answered.Message));
                    return;
            }
            Tell(running);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { log?.Invoke($"jumpseat: a look failed ({e.GetType().Name})"); }
        finally { running.One.Release(); }
    }

    public static SessionState? SessionOf(JumpseatLook look, Uri address) =>
        look.Path != address.AbsolutePath ? null
        // vAMSYS shows the choice page only to a pilot who is signed in: whatever its look says, it never says signed out.
        : BookingAddress.Kind(address) == BookingPageKind.AirlineChoice ? null
        : look.SignIn ? SessionState.SignedOut
        : look is { Robot: false } && BookingAddress.Kind(address) == BookingPageKind.Routes ? SessionState.SignedIn : null;

    private async Task Press(Running running, IPageWindow window, JumpseatNext.Press press)
    {
        // The same page, its box and the picker, read back once more. Only then is the press written down, and only then made:
        // the script looks at all of it again in the same breath as the click.
        var check = await window.AskAsync(JumpseatPageScript.Act("check", running.Ask, press.Look), acts: false, press.Document);
        if (!Current(running)) return;
        if (check?.Json is not { } fits || !BookingPageScript.Done(fits))
        {
            running.Steps.NotReady();
            return;
        }
        if (!await running.Told.MayPressAsync()) return;
        lock (_gate)
        {
            if (_running != running) return;
            running.Pressed = true;
        }
        running.Steps.Pressing(press.Look);
        PageAnswer? answer = null;
        try { answer = await window.AskAsync(JumpseatPageScript.Act("press", running.Ask, press.Look), acts: true, press.Document); }
        // Whether it was clicked can't be told then, so it counts as pressed.
        finally { running.Steps.PressMade(clock.GetUtcNow()); }
        if (answer?.Json is not { } said || !JumpseatPageScript.NotClicked(said)) return;
        var why = JumpseatPageScript.WhyNot(said, running.Ask);
        Finish(running, new(why.At, false, Found: why.Found), why.Show);
    }

    /// <summary>A change of where it stands. The window is shown while the pilot is needed, and put away once wayPoint goes on.</summary>
    private void Tell(Running running)
    {
        var at = running.Steps.At;
        lock (_gate)
        {
            if (_running != running || at == running.Said) return;
            running.Said = at;
            if (at != JumpseatAt.Working)
            {
                running.Shown = true;
                running.Window?.Front();
            }
            else if (running.Shown)
            {
                running.Shown = false;
                running.Window?.Hide();
            }
        }
        log?.Invoke($"jumpseat: {at}");
        running.Told.Step(at);
    }
}
