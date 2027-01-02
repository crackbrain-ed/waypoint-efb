using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

/// <param name="Pressed">Submit was pressed, or nobody can tell that it was not.</param>
/// <param name="Proof">The page's message and its menu both named the asked airport after the press.</param>
/// <param name="Message">What the site said to the press, for the pilot only.</param>
/// <param name="Found">Where the airline has the pilot, when that is not where they pressed from.</param>
public sealed record JumpseatOver(JumpseatAt At, bool Pressed, bool Proof = false, string? Message = null, string? Found = null);

/// <summary>What a jumpseat tells of itself.</summary>
public interface IJumpseatTold
{
    void Step(JumpseatAt at);
    /// <summary>It stands at NoticesFirst, with how many the pilot has to read; null when that is not known.</summary>
    void Notices(int? unread) => Step(JumpseatAt.NoticesFirst);
    /// <summary>True only after the press is written down. When it says no, it has said why and stopped the window.</summary>
    Task<bool> MayPressAsync();
    /// <summary>
    /// The last word of this jumpseat; not told after <see cref="JumpseatWindow.Stop"/>. At is Working when the pilot closed the window before the press.
    /// The window stays busy until whoever is told says <see cref="JumpseatWindow.Took"/>.
    /// </summary>
    void Over(JumpseatOver over);
    /// <summary>The pilot's switch for the press is on. Asked once more right before it, on any thread.</summary>
    bool SwitchedOn => true;
}

/// <summary>
/// One jumpseat in one hidden window of wayPoint's own: the route list, its box, one Submit. The window is shown while the
/// pilot has something to do there, and left open for them when wayPoint stops on a page it does not know. Only step names are logged.
/// What is read and pressed there is the plugin's of the airline; that it is once at most is decided here.
/// </summary>
/// <param name="source">The airline at this address; null when no plugin in use has it there.</param>
public sealed class JumpseatWindow(IPageWindowHost host, TimeProvider clock, Func<BookingSite, AirlineSource?> source, Action<string>? log = null,
    Action<SessionState>? session = null)
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    private sealed class Running(JumpseatAsk ask, AirlineSource source, IJumpseatTold told)
    {
        public readonly JumpseatAsk Ask = ask;
        public readonly AirlineSource Source = source;
        public AirlinePlace To => Source.Place!;
        public readonly IJumpseatTold Told = told;
        public readonly JumpseatSteps Steps = new(ask, new BookingLimits(), source.Place!.Paths);
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        public JumpseatAt Said = JumpseatAt.Working;
        public int? Notices;
        public bool Shown;
        /// <summary>The one press, from before the session is asked for it.</summary>
        public OnePress? Press;
        /// <summary>The page has the press, and only the page can say that it did not make it.</summary>
        public bool Pressed => Press?.WentToThePage == true;
        public SessionState? Session;
    }

    private readonly object _gate = new();
    private Running? _running;
    /// <summary>Over, with its window left open for the pilot.</summary>
    private Running? _left;
    /// <summary>Over, and its last word is on its way: nothing else at the site starts before it is taken.</summary>
    private JumpseatAsk? _ending;

    /// <summary>One is at work, or how it ended is not taken yet. A window left open for the pilot is no work.</summary>
    public bool Busy
    {
        get { lock (_gate) return _running is not null || _ending is not null; }
    }

    /// <summary>It is over, and how it ended is not taken yet.</summary>
    public bool Ending
    {
        get { lock (_gate) return _ending is not null; }
    }

    /// <summary>How the jumpseat of this ask ended is taken. The word of an earlier one frees no later one.</summary>
    public void Took(JumpseatAsk ask)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_ending, ask)) _ending = null;
        }
    }

    /// <summary>Told when the window left open for the pilot is gone, by them or with its browser.</summary>
    public Action Gone { get; set; } = () => { };

    /// <summary>Over, and its window left open for the pilot.</summary>
    public bool Left
    {
        get { lock (_gate) return _left is not null; }
    }

    /// <summary>When wayPoint's own limit lets the page be opened; null: now.</summary>
    public Outside.OutsideHold? Until(BookingSite airline) => source(airline)?.Place is { } to ? host.Until(to.Flights) : null;

    /// <summary>The airline at this address moves its pilots, and wayPoint can press it there now.</summary>
    public bool Offers(BookingSite airline) => source(airline)?.Place is { Jumpseats: not null };

    public void Begin(BookingSite airline, JumpseatAsk ask, IJumpseatTold told)
    {
        Stop();
        if (source(airline) is not { Place: { Jumpseats: { } jumpseats } to } from)
        {
            told.Over(new(JumpseatAt.NoWindow, false));
            return;
        }
        Running running;
        lock (_gate) running = _running = new(ask, from, told);
        // Outside the gate: it may report the end at once.
        var window = host.Open(new(jumpseats.Title, to.Flights, to.Rules, jumpseats.Script, () => PilotClosed(running)) { Plugin = from.Plugin, Account = to.Account },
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
            running.Window?.Again();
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
                _ = running?.Stop.CancelAsync();
                running?.Window?.Close();
            }
            (_running, _left, _ending) = (null, null, null);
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
            // Under the gate that the press is handed over under, so it is one or the other.
            if (_running is not { Pressed: false } running) return false;
            running.Press?.TakeBack();
            Stop();
            return true;
        }
    }

    private void PilotClosed(Running running)
    {
        NotLeft(running);
        EndsWith(running, pressed => new(pressed ? JumpseatAt.NoAnswer : JumpseatAt.Working, pressed));
    }

    /// <summary>The window left open for the pilot is gone, by them or with its browser: there is nothing to show any more.</summary>
    private void NotLeft(Running running)
    {
        lock (_gate)
        {
            if (_left != running) return;
            _left = null;
            running.Window?.Close();
        }
        Gone();
    }

    private void WindowEnded(Running running, PageEnd end)
    {
        NotLeft(running);
        EndsWith(running, pressed => pressed ? new(JumpseatAt.NoAnswer, true)
            : new(end switch { PageEnd.NotAvailable => JumpseatAt.NoWindow, PageEnd.Limited => JumpseatAt.Limited, _ => JumpseatAt.NotLoaded }, false));
    }

    private void Finish(Running running, JumpseatOver over, bool show = false) => EndsWith(running, _ => over, show);

    /// <param name="how">Given whether the page had the press when the window stopped being the jumpseat's: after that it never gets one.</param>
    private void EndsWith(Running running, Func<bool, JumpseatOver> how, bool show = false)
    {
        JumpseatOver over;
        lock (_gate)
        {
            if (_running != running) return;
            over = how(running.Pressed);
            _running = null;
            _ = running.Stop.CancelAsync();
            if (show)
            {
                _left = running;
                running.Window?.Front();
            }
            else running.Window?.Close();
            // Last under the gate: from here on it is told for certain, so it can't stay.
            _ending = running.Ask;
        }
        running.Told.Over(over);
        log?.Invoke($"jumpseat: {over.At}{(over.Pressed ? ", pressed" : "")}");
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
            var answer = await window.AskAsync(JumpseatCommand.Look(running.Ask), acts: false);
            // The page was so at this time, however long the plugin takes to read it.
            var seen = clock.GetUtcNow();
            if (!Current(running)) return;
            if (answer is { Down: true }) { Finish(running, running.Pressed ? new(JumpseatAt.NoAnswer, true) : new(JumpseatAt.Limited, false)); return; }
            var look = await running.Source.ReadJumpseatAsync(answer, running.Stop.Token);
            if (!Current(running)) return;
            if (look is { Ready: true } && answer?.Address is { } at && SessionOf(look, at, running.To.Paths) is { } state && state != running.Session)
            {
                running.Session = state;
                session?.Invoke(state);
            }
            switch (running.Steps.Look(look, answer?.Address, answer?.Document ?? 0, seen, unread: look is null && answer?.Json is not null))
            {
                case JumpseatNext.Act act:
                    await window.AskAsync(act.Command, acts: true, act.Document);
                    break;
                case JumpseatNext.Press press:
                    await Press(running, window, press);
                    return;
                case JumpseatNext.Reopen:
                    window.Go(running.To.Flights);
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

    public static SessionState? SessionOf(JumpseatLook look, Uri address, AirlinePaths paths) =>
        look.Path != address.AbsolutePath ? null
        // The site shows the choice page only to a pilot who is signed in: whatever its look says, it never says signed out.
        : paths.Kind(address) == BookingPageKind.AirlineChoice ? null
        : look.SignIn ? SessionState.SignedOut
        : look.Notices is not null ? SessionState.SignedIn
        : look is { Robot: false } && paths.Kind(address) == BookingPageKind.Routes ? SessionState.SignedIn : null;

    private async Task Press(Running running, IPageWindow window, JumpseatNext.Press press)
    {
        // The same page, its box and the picker, read back once more. Only then is the press written down, and only then made:
        // the script looks at all of it again in the same breath as the click.
        var check = await window.AskAsync(JumpseatCommand.Act("check", running.Ask, press.Look), acts: false, press.Document);
        if (!Current(running)) return;
        if (PageSaid.Done(check?.Json) != true)
        {
            running.Steps.NotReady();
            return;
        }
        var command = JumpseatCommand.Act("press", running.Ask, press.Look);
        OnePress form = new(_gate, clock, () => _running == running, () => running.Told.SwitchedOn, () => window.AskAsync(command, acts: true, press.Document));
        lock (_gate) running.Press = form;
        // A no is said by the session, which has stopped the window. So it is when its yes is taken back.
        if (!form.Yes(await running.Told.MayPressAsync()) || !Current(running)) return;
        running.Steps.Pressing(press.Look);
        await running.Source.JumpseatAsync(() => running.Told.SwitchedOn, running.Ask.Icao, form, running.Stop.Token);
        if (form.Over() != Went.ToThePage)
        {
            // The plugin asked for no press, or too late: nothing was pressed, and that is certain.
            log?.Invoke("jumpseat: no press was made");
            Finish(running, new(JumpseatAt.NotPressed, false), show: true);
            return;
        }
        string? said = null;
        try { said = await form.SaidAsync(running.Stop.Token); }
        // Whether it was clicked can't be told then, so it counts as pressed.
        finally { running.Steps.PressMade(clock.GetUtcNow()); }
        if (PageSaid.Done(said) != false) return;
        var why = PageSaid.WhyNot(said, running.Ask);
        Finish(running, new(why.At, false, Found: why.Found), why.Show);
    }

    /// <summary>A change of where it stands. The window is shown while the pilot is needed, and put away once wayPoint goes on.</summary>
    private void Tell(Running running)
    {
        var (at, notices) = (running.Steps.At, running.Steps.Notices);
        lock (_gate)
        {
            if (_running != running || (at == running.Said && notices == running.Notices)) return;
            // Another number alone brings no window to the front.
            var moved = at != running.Said;
            if (moved && (at == JumpseatAt.NoticesFirst || running.Said == JumpseatAt.NoticesFirst))
                running.Window?.Name(at == JumpseatAt.NoticesFirst ? PageTitles.Notices(running.To.Name) : null);
            (running.Said, running.Notices) = (at, notices);
            if (moved && at != JumpseatAt.Working)
            {
                running.Shown = true;
                running.Window?.Front();
            }
            else if (moved && running.Shown)
            {
                running.Shown = false;
                running.Window?.Hide();
            }
        }
        log?.Invoke($"jumpseat: {at}");
        if (at == JumpseatAt.NoticesFirst) running.Told.Notices(notices);
        else running.Told.Step(at);
    }
}
