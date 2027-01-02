using System.Text.RegularExpressions;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;

namespace WayPoint.Core.Booking;

/// <param name="LookOnly">A press that may have booked is there: the job looks for its booking, and never acts or presses.</param>
/// <param name="CheckFirst">A second try: look for a booking before anything is done.</param>
public sealed record BookingJob(string FlightId, BookingSite Site, BookingValues Values, bool LookOnly, IBookingJobTold Told,
    bool CheckFirst = false)
{
    /// <summary>The pilot books: wayPoint only looks at the page they have open.</summary>
    public bool ByHand { get; init; }
    /// <summary>The pilot asked to see the airline's page: the window is shown from the start, and stays while a look goes on.</summary>
    public bool Show { get; init; }
    /// <summary>The window begins on the booking that is open, not on the list of flights.</summary>
    public bool OnBooking { get; init; }
    /// <summary>
    /// The pilot's username at the airline the flight was picked from; null: not known. Personal: for the page to compare, never logged,
    /// stored or shown.
    /// </summary>
    public string? Pilot { get; init; }
    public override string ToString() => FlightId;
}

/// <summary>What a job tells its flight. Every call returns at once.</summary>
public interface IBookingJobTold
{
    void Step(BookingStep step);
    /// <summary>The time the press is written down with, only once it is in the file. Null: no.</summary>
    Task<DateTimeOffset?> MayPressAsync(BookingValues read);
    /// <summary>The job is over, and the press it was allowed at that time was not made. Nothing else is said of such a job.</summary>
    /// <param name="noPart">The page was never asked to.</param>
    void NotMade(DateTimeOffset recorded, bool noPart);
    void Booked(string number);
    void NoWindow();
    /// <summary>The airline's plugin has no part to book with now: no window was opened.</summary>
    void NoPart() => NoWindow();
    /// <summary>The pilot's switch for the press is on. Asked once more right before it, on any thread.</summary>
    bool SwitchedOn => true;
    /// <summary>This wayPoint acts. While it doesn't, nothing is done in the window, which stays as it is. Any thread.</summary>
    bool MayAct => true;
    /// <summary>A job that may press goes on after a fault of the site. Null: not while nobody looks; false: no more. Any thread.</summary>
    bool? GoesOn => true;
    /// <summary>The route list departs from this one airport.</summary>
    void At(string icao);
}

public interface IBookingHandOver
{
    /// <summary>Books in a window of wayPoint's own. Returns at once.</summary>
    void Book(BookingJob job);
    /// <summary>Nobody waits for the booking any more.</summary>
    void Stop();
    /// <summary>
    /// Brings the window of the flight's own booking job to the front, while that still works or waits. False: there is none, or it has
    /// ended and can tell nothing more of its press.
    /// </summary>
    bool Front(string flightId) => false;
    /// <summary>
    /// Takes back a press that was asked for. True: it is certain never to be made, and the caller says why. False: there is none, or the page has it.
    /// </summary>
    bool TakeBack() => false;
    /// <summary>Brings the window the pilot has open without a flight to the front, on the page they left it at. False: there is none.</summary>
    bool FrontByHand() => false;
    /// <summary>When wayPoint's own limit lets a window of the airline be opened; null: now.</summary>
    Outside.OutsideHold? Until(BookingSite site, bool onBooking) => null;
    /// <summary>A job is running.</summary>
    bool Busy => false;
    /// <summary>That job has no window and waits for a site that is down.</summary>
    bool WaitsForSite => false;
    /// <summary>A press or wayPoint's own way to it is under way: the window does not merely wait for the pilot.</summary>
    bool Works => Busy;
}

/// <summary>
/// The airline's own pages in wayPoint's window, one job at a time. The window is hidden while wayPoint works and shown when the
/// pilot asks for it, or from the start when the pilot books. Closing it ends the job. wayPoint books there, or only looks while the pilot books (<see cref="BookingJob.ByHand"/>).
/// What is read and pressed there is the plugin's of the airline; whether there is anything to press, and that it goes to the page
/// once at most, is decided here.
/// </summary>
/// <param name="source">The airline at this address; null when no plugin in use has it there.</param>
public sealed class BookingWindow(IPageWindowHost host, TimeProvider clock, Func<BookingSite, AirlineSource?> source, Action<string>? log = null,
    Func<DateTimeOffset>? today = null, Action<string?, SessionState>? session = null) : IBookingHandOver
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    private sealed class Running(BookingJob job, AirlineSource source, Uri start, Func<DateTimeOffset>? today)
    {
        public BookingJob Job = job;
        public readonly AirlineSource Source = source;
        public readonly AirlinePaths Paths = source.Place!.Paths;
        public readonly Uri Start = start;
        public readonly BookingHand? Hand = job.ByHand ? new(source.Place!.Paths) : null;
        public BookingSteps Steps = new(source.Place!.Paths, job.Values, job.LookOnly, today: today, checkFirst: job.CheckFirst, pilot: job.Pilot);
        /// <summary>What is said while a fault of the site is waited out, without a window.</summary>
        public BookingStep? Fault;
        public readonly ErrorPage Error = new();
        public BookingStep Step => Fault ?? Hand?.Step ?? Steps.Step;
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        /// <summary>From just before an act or a press until it is over.</summary>
        public bool AtWork;
        public BookingStep? Told;
        /// <summary>The one press, from before the session is asked for it.</summary>
        public OnePress? Press;
        public bool MayHaveBooked;
        public bool Shown = job.ByHand || job.Show;
        public string? Page;
        public string? At;
        public SessionState? Session;

        /// <summary>A press that may have booked is looked for, and no other one is ever made.</summary>
        public void Waits(OutsideHold fault)
        {
            if (MayHaveBooked) Job = Job with { LookOnly = true };
            Fault = new(Job.LookOnly ? BookingAt.CantTell : BookingAt.Limited, Shown: fault.Words) { Again = fault.At };
            Shown = false;
        }

        public void GoesOn() => (Fault, Steps) = (null, new(Paths, Job.Values, Job.LookOnly, today: today, checkFirst: true, pilot: Job.Pilot));
    }

    private readonly object _gate = new();
    private Running? _running;

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    public bool WaitsForSite { get { lock (_gate) return _running is { Fault: not null }; } }

    public bool Works
    {
        get { lock (_gate) return _running is { } running && (running.AtWork || running is { Hand: null, Step.Works: true }); }
    }

    /// <summary>Said to be at work first, and only then asked: who takes the hand away does it the other way round.</summary>
    private bool Begins(Running running)
    {
        lock (_gate) running.AtWork = true;
        return running.Job.Told.MayAct;
    }

    public void Book(BookingJob job)
    {
        if (source(job.Site) is not { Place: { Books: not null } to } from)
        {
            Stop();
            job.Told.NoPart();
            return;
        }
        var start = StartOf(to, job.OnBooking);
        Running running;
        lock (_gate)
        {
            // By the start address alone: page rules have no equality of their own.
            if (_running is { } open && open.Job.FlightId == job.FlightId && open.Start == start && open.Job.ByHand == job.ByHand
                // A look never goes on in the window of the job that pressed, nor a booking in the window of a look.
                && open.Job.LookOnly == job.LookOnly
                // Nor a look for another press's airports.
                && (!job.LookOnly || open.Job.Values == job.Values)
                // A look that has ended is made anew: its page is as old as its answer.
                && !(job.LookOnly && open.Step.At == BookingAt.CantTell))
            {
                open.Job = job with { Show = open.Job.Show };
                // While wayPoint works there is nothing to look at.
                if (open.Hand is not null || !open.Step.Works)
                {
                    open.Shown = true;
                    open.Window?.Again();
                }
                return;
            }
            End(_running);
            _running = null;
        }
        var limited = host.Until(start);
        var down = limited is { Why: OutsideWhy.Down } && !job.ByHand && (job.LookOnly || job.Told.GoesOn != false);
        if (limited is not null && !down)
        {
            job.Told.Step(new(BookingAt.Limited, Shown: limited.Words));
            return;
        }
        lock (_gate)
        {
            running = _running = new(job, from, start, today);
            if (down) running.Waits(OutsideHold.Tries(from.Name, limited!.At, clock.GetUtcNow()));
        }
        if (!down && !OpenWindow(running)) return;
        Tell(running);
        _ = Watch(running);
    }

    /// <summary>Outside the gate: it may report the end at once. False: the job is over.</summary>
    private bool OpenWindow(Running running)
    {
        var to = running.Source.Place!;
        var window = host.Open(new(to.Books!.Title, running.Start, to.Rules, to.Books.Script, () => PilotClosed(running)) { Plugin = running.Source.Plugin, Account = to.Account },
            end => Ended(running, end));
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

    /// <summary>The site answered its page with a fault. A job that has ended says what it said.</summary>
    private void SiteDown(Running running, IPageWindow window, PageAnswer down)
    {
        var now = clock.GetUtcNow();
        if (running.Hand is not null && running.Error.Over(down, now, () => host.Until(running.Start))) window.Go(running.Start);
        if (running.Hand is not null) return;
        lock (_gate)
        {
            if (_running != running || running.Steps.Step is { Works: false, Waits: false } step && !(running.MayHaveBooked && step.At == BookingAt.CantTell)) return;
            running.Waits(OutsideHold.Tries(running.Source.Name, down.Again, now));
            running.Window = null;
        }
        window.Close();
        Tell(running);
    }

    public bool Front(string flightId)
    {
        lock (_gate)
        {
            if (_running is not { Job: { LookOnly: false, ByHand: false } job } open || job.FlightId != flightId || open.Step is { Works: false, Waits: false }) return false;
            open.Shown = true;
            open.Window?.Again();
            return true;
        }
    }

    public bool FrontByHand()
    {
        lock (_gate)
        {
            if (_running is not { Job: { ByHand: true, FlightId: "" } } open) return false;
            open.Shown = true;
            open.Window?.Again();
            return true;
        }
    }

    private static Uri StartOf(AirlinePlace to, bool onBooking) => onBooking && to.Booking is { } made ? made : to.Flights;

    public Outside.OutsideHold? Until(BookingSite site, bool onBooking) => source(site)?.Place is { } to ? host.Until(StartOf(to, onBooking)) : null;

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
        lock (_gate) return _running?.Press?.TakeBack() == true;
    }

    // Callers hold _gate. Off this thread, so what waits for it goes on only once the job is not the window's any more.
    private static void End(Running? running)
    {
        if (running is null) return;
        _ = running.Stop.CancelAsync();
        running.Window?.Close();
    }

    /// <summary>The pilot closed the window: the job ends, and the site opens again only on a press.</summary>
    private void PilotClosed(Running running) => Over(running, new(BookingAt.Closed), "closed by the pilot");

    private void Over(Running running, BookingStep step, string why)
    {
        lock (_gate)
        {
            if (_running != running) return;
            End(running);
            _running = null;
            running.Job.Told.Step(step);
        }
        Note(running, why);
    }

    private void Ended(Running running, PageEnd end)
    {
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            _ = running.Stop.CancelAsync();
            // Told under the gate, so no step of this window is told after it.
            if (end != PageEnd.NotAvailable) running.Job.Told.Step(end == PageEnd.Limited ? new(BookingAt.Limited, Shown: host.Until(running.Start)?.Words) : new(BookingAt.Closed));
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
        // Locked away from the screen: nothing is done where the pilot can't see it.
        if (running is not { Window: not null } and not { Fault: not null } || !host.MayShow()) return;
        await running.One.WaitAsync();
        try
        {
            if (!Current(running) || (running.Hand is null && !running.Job.Told.MayAct)) return;
            if (running.Fault is { Again: { } again })
            {
                var goesOn = running.Job.LookOnly ? true : running.Job.Told.GoesOn;
                if (goesOn == false) Over(running, new(BookingAt.Limited, Shown: $"{running.Source.Name} had a fault, so wayPoint stopped and booked nothing.") { GaveUp = true }, "stopped after a fault");
                if (goesOn != true || clock.GetUtcNow() < again) return;
                running.GoesOn();
                if (OpenWindow(running)) Tell(running);
                return;
            }
            if (running.Window is not { } window) return;
            var answer = await window.AskAsync(running.Hand is null ? BookingCommand.Look(running.Job.Values) : BookingCommand.LookOnly, acts: false);
            // The page was so at this time, however long the plugin takes to read it.
            var seen = clock.GetUtcNow();
            if (!Current(running)) return;
            if (answer is { Down: true }) { SiteDown(running, window, answer); return; }
            var look = await running.Source.ReadBookingAsync(answer, running.Stop.Token);
            if (!Current(running)) return;
            if (answer?.Address is { } address) Page(running, running.Paths.Shown(address));
            // Told before the step, so the state is never behind what the ask says.
            if (look is not null && answer?.Address is { } at && BookingSteps.Session(look, at, running.Paths) is { } state && state != running.Session)
            {
                running.Session = state;
                session?.Invoke(running.Job.Site.Airline, state);
            }
            if (look is not null && answer?.Address is { } here && BookingHand.Airport(look, here, running.Paths) is { } airport && airport != running.At)
                running.Job.Told.At(running.At = airport);
            if (running.Hand is { } hand)
            {
                // Looked at, and nothing else: no act, no press and no other page.
                if (hand.Look(look, answer?.Address, seen) is { } made) Finish(running, made);
                else Tell(running);
                return;
            }
            var next = running.Steps.Look(look, answer?.Address, answer?.Document ?? 0, seen, unread: look is null && answer?.Json is not null);
            if (next is BookingNext.Act or BookingNext.Press or BookingNext.Reopen && !Begins(running)) return;
            // Said before the act, so the ask never lags behind what is done.
            if (next is not (BookingNext.Finished or BookingNext.Press)) Tell(running);
            switch (next)
            {
                case BookingNext.Act act:
                    var done = await window.AskAsync(act.Command, acts: true, act.Document);
                    if (!Current(running)) return;
                    running.Steps.Acted(done?.Json is { } said ? PageSaid.Done(said) == true : null, clock.GetUtcNow());
                    break;
                case BookingNext.Press press:
                    Tell(running);
                    await Press(running, window, press);
                    break;
                case BookingNext.Reopen:
                    window.Go(running.Start);
                    break;
                case BookingNext.Finished finished:
                    Finish(running, finished.Number);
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

    private void Finish(Running running, string number)
    {
        Tell(running);
        lock (_gate)
        {
            if (_running != running) return;
            End(running);
            _running = null;
        }
        Note(running, "booked");
        running.Job.Told.Booked(number);
    }

    private async Task Press(Running running, IPageWindow window, BookingNext.Press press)
    {
        // There before the flight is asked, so its yes can be taken back at any moment until the page has the press.
        var told = running.Job.Told;
        OnePress form = new(_gate, clock, () => _running == running, () => told.SwitchedOn, () => window.AskAsync(press.Command, acts: true, press.Document));
        lock (_gate) running.Press = form;
        // The flight records the press before the click, and says no once it no longer wants the booking.
        DateTimeOffset? may;
        try { may = await told.MayPressAsync(press.Values); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Never stays on "checking the form": there is no click without the record.
            form.Yes(false);
            Note(running, $"the press was not recorded ({e.GetType().Name})");
            running.Steps.Refused(BookingAt.NotRecorded);
            return;
        }
        if (!form.Yes(may is not null) || may is not { } recorded)
        {
            Refused();
            return;
        }
        if (!Current(running))
        {
            // The window went right after the yes: nothing was handed to the page, and nothing will be.
            form.Over();
            NeverAsked();
            return;
        }
        // From here on the press is used, whatever comes of it.
        try { await running.Source.BookAsync(() => told.SwitchedOn, press.Values, press.Look, form, running.Stop.Token); }
        // The window went meanwhile: what became of the press is still known here, or it is not known at all.
        catch (OperationCanceledException) { }
        switch (form.Over())
        {
            case Went.ToThePage:
                var said = await form.SaidAsync(running.Stop.Token);
                running.MayHaveBooked = PageSaid.Done(said) != false;
                var airline = PageSaid.Airline(said);
                if (airline == "unread") Note(running, "airline not checked");
                running.Steps.PressMade(PageSaid.Done(said), clock.GetUtcNow(), recorded, airline == "other", notices: PageSaid.Notices(said));
                if (running.Steps.Step.NotMade is not null) SayNotMade(false);
                break;
            case Went.TakenBack:
                Refused();
                break;
            // The plugin asked for no press, or too late: nothing was pressed, and that is certain.
            default:
                NeverAsked();
                break;
        }

        void NeverAsked()
        {
            Note(running, "no press was made");
            running.Steps.PressMade(false, clock.GetUtcNow(), recorded, noPart: true);
            SayNotMade(true);
        }

        // This job alone knows it, so it is told at once: as its step, or by itself where the window went meanwhile. Under the gate, so
        // the window can't go in between.
        void SayNotMade(bool noPart)
        {
            lock (_gate)
            {
                if (_running == running) Tell(running);
                else told.NotMade(recorded, noPart);
            }
        }

        // The flight has said why, if there was something to say.
        void Refused()
        {
            running.Steps.Refused(BookingAt.NotPressed);
            running.Told = running.Steps.Step;
        }
    }

    /// <param name="what">Words of the core's alone.</param>
    private void Note(Running running, string what) => log?.Invoke($"{running.Source.Name} window: {what}");

    private bool Current(Running running)
    {
        lock (_gate) return _running == running;
    }

    private void Page(Running running, string shown)
    {
        if (running.Page == shown) return;
        running.Page = shown;
        Note(running, $"page {shown}");
    }

    /// <summary>A step is told once. The log gets its name only.</summary>
    private void Tell(Running running)
    {
        var step = running.Step;
        lock (_gate)
        {
            if (_running != running || step == running.Told) return;
            // Put away again once wayPoint goes on.
            if (running is { Shown: true, Hand: null, Job.Show: false } && step.Works)
            {
                running.Shown = false;
                running.Window?.Hide();
            }
            if ((step.At == BookingAt.NoticesFirst) != (running.Told?.At == BookingAt.NoticesFirst))
                running.Window?.Name(step.At == BookingAt.NoticesFirst ? PageTitles.Notices(running.Source.Place!.Name) : null);
            running.Told = step;
            running.Job.Told.Step(step);
        }
        Note(running, $"{Regex.Replace(step.At.ToString(), "(?<=.)(?=[A-Z])", " ").ToLowerInvariant()}");
    }
}
