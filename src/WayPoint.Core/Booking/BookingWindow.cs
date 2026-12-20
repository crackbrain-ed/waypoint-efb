using System.Text.RegularExpressions;
using WayPoint.Core.Pages;

namespace WayPoint.Core.Booking;

/// <param name="Pressed">The one press of this flight is used already.</param>
/// <param name="CheckFirst">A second try: look for a booking before anything is done.</param>
public sealed record BookingJob(string FlightId, BookingSite Site, BookingValues Values, bool Pressed, IBookingJobTold Told,
    bool CheckFirst = false)
{
    /// <summary>The pilot books: wayPoint only looks at the page they have open.</summary>
    public bool ByHand { get; init; }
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
    /// <summary>True only after the press is in the file.</summary>
    Task<bool> MayPressAsync(BookingValues read);
    void Booked(string number);
    void NoWindow();
    /// <summary>The route list departs from this one airport.</summary>
    void At(string icao);
}

public interface IBookingHandOver
{
    /// <summary>Books in a window of wayPoint's own. Returns at once.</summary>
    void Book(BookingJob job);
    /// <summary>Nobody waits for the booking any more.</summary>
    void Stop();
    /// <summary>A job is running.</summary>
    bool Busy => false;
}

/// <summary>
/// vAMSYS's own pages in wayPoint's window, one job at a time. The window is hidden while wayPoint works and shown when the
/// pilot asks for it, or from the start when the pilot books. Closing it ends the job. wayPoint books there, or only looks while the pilot books (<see cref="BookingJob.ByHand"/>).
/// </summary>
public sealed class BookingWindow(IPageWindowHost host, TimeProvider clock, Func<BookingSite, BookingSite> site, Action<string>? log = null,
    Func<DateTimeOffset>? today = null, Action<SessionState>? session = null) : IBookingHandOver
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    private sealed class Running(BookingJob job, BookingSite to, Func<DateTimeOffset>? today)
    {
        public BookingJob Job = job;
        public readonly Uri Start = to.Start;
        public readonly BookingHand? Hand = job.ByHand ? new() : null;
        public readonly BookingSteps Steps = new(to, job.Values, job.Pressed, today: today, checkFirst: job.CheckFirst, pilot: job.Pilot);
        public BookingStep Step => Hand?.Step ?? Steps.Step;
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        public BookingStep? Told;
        public bool Shown = job.ByHand;
        public string? Page;
        public string? At;
        public SessionState? Session;
    }

    private readonly object _gate = new();
    private Running? _running;

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    public void Book(BookingJob job)
    {
        var to = site(job.Site);
        Running running;
        lock (_gate)
        {
            // By the start address alone: page rules have no equality of their own.
            if (_running is { } open && open.Job.FlightId == job.FlightId && open.Start == to.Start && open.Job.ByHand == job.ByHand)
            {
                open.Job = job;
                // While wayPoint works there is nothing to look at.
                if (open.Hand is not null || !open.Step.Works)
                {
                    open.Shown = true;
                    open.Window?.Front();
                }
                return;
            }
            End(_running);
            _running = null;
        }
        if (host.Until(to.Start) is { } limited)
        {
            job.Told.Step(new(BookingAt.Limited, Shown: limited.Words));
            return;
        }
        lock (_gate) running = _running = new(job, to, today);
        // Outside the gate: it may report the end at once.
        var window = host.Open(new("vAMSYS · wayPoint", to.Start, to.Rules, BookingPageScript.Source, () => PilotClosed(running)),
            end => Ended(running, end));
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

    // Callers hold _gate.
    private static void End(Running? running)
    {
        if (running is null) return;
        running.Stop.Cancel();
        running.Window?.Close();
    }

    /// <summary>The pilot closed the window: the job ends, and vAMSYS opens again only on a press.</summary>
    private void PilotClosed(Running running)
    {
        lock (_gate)
        {
            if (_running != running) return;
            End(running);
            _running = null;
            running.Job.Told.Step(new(BookingAt.Closed));
        }
        log?.Invoke("vAMSYS window: closed by the pilot");
    }

    private void Ended(Running running, PageEnd end)
    {
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            running.Stop.Cancel();
            // Told under the gate, so no step of this window is told after it.
            if (end != PageEnd.NotAvailable) running.Job.Told.Step(end == PageEnd.Limited ? new(BookingAt.Limited, Shown: host.Until(running.Start)?.Words) : new(BookingAt.Closed));
        }
        if (end == PageEnd.NotAvailable)
        {
            log?.Invoke("vAMSYS window: not available");
            running.Job.Told.NoWindow();
            return;
        }
        if (end == PageEnd.Crashed) running.Window?.Close();
        log?.Invoke("vAMSYS window: closed");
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
            var answer = await window.AskAsync(running.Hand is null ? BookingPageScript.Look(running.Job.Values) : BookingPageScript.LookOnly, acts: false);
            if (!Current(running)) return;
            var look = answer?.Json is { } json ? BookingPageScript.Parse(json) : answer is { Check: true } ? BookingLook.Checking(answer.Address) : null;
            if (answer?.Address is { } address) Page(running, BookingAddress.Shown(address));
            // Told before the step, so the state is never behind what the ask says.
            if (look is not null && answer?.Address is { } at && BookingSteps.Session(look, at) is { } state && state != running.Session)
            {
                running.Session = state;
                session?.Invoke(state);
            }
            if (look is not null && answer?.Address is { } here && BookingHand.Airport(look, here) is { } airport && airport != running.At)
                running.Job.Told.At(running.At = airport);
            if (running.Hand is { } hand)
            {
                // Looked at, and nothing else: no act, no press and no other page.
                if (hand.Look(look, answer?.Address, clock.GetUtcNow()) is { } made) Finish(running, made);
                else Tell(running);
                return;
            }
            var next = running.Steps.Look(look, answer?.Address, answer?.Document ?? 0, clock.GetUtcNow());
            // Said before the act, so the ask never lags behind what is done.
            if (next is not (BookingNext.Finished or BookingNext.Press)) Tell(running);
            switch (next)
            {
                case BookingNext.Act act:
                    var done = await window.AskAsync(act.Command, acts: true, act.Document);
                    if (!Current(running)) return;
                    running.Steps.Acted(done?.Json is { } said ? BookingPageScript.Done(said) : null, clock.GetUtcNow());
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
        catch (Exception e) { log?.Invoke($"vAMSYS window: a look failed ({e.GetType().Name})"); }
        finally { running.One.Release(); }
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
        log?.Invoke("vAMSYS window: booked");
        running.Job.Told.Booked(number);
    }

    private async Task Press(Running running, IPageWindow window, BookingNext.Press press)
    {
        // The flight records the press before the click, and says no once it no longer wants the booking.
        bool may;
        try { may = await running.Job.Told.MayPressAsync(press.Values); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Never stays on "checking the form": there is no click without the record.
            log?.Invoke($"vAMSYS window: the press was not recorded ({e.GetType().Name})");
            running.Steps.Refused(BookingAt.NotRecorded);
            return;
        }
        if (!may)
        {
            running.Steps.Refused(BookingAt.NotPressed);
            // The flight has said why, if there was something to say.
            running.Told = running.Steps.Step;
            return;
        }
        if (!Current(running)) return;
        var answer = await window.AskAsync(press.Command, acts: true, press.Document);
        var airline = answer?.Json is { } said ? BookingPageScript.Airline(said) : null;
        if (airline == "unread") log?.Invoke("vAMSYS window: airline not checked");
        running.Steps.PressMade(answer?.Json is { } json ? BookingPageScript.Done(json) : null, clock.GetUtcNow(), airline == "other");
    }

    private bool Current(Running running)
    {
        lock (_gate) return _running == running;
    }

    private void Page(Running running, string shown)
    {
        if (running.Page == shown) return;
        running.Page = shown;
        log?.Invoke($"vAMSYS window: page {shown}");
    }

    /// <summary>A step is told once. The log gets its name only.</summary>
    private void Tell(Running running)
    {
        var step = running.Step;
        lock (_gate)
        {
            if (_running != running || step == running.Told) return;
            // Put away again once wayPoint goes on.
            if (running is { Shown: true, Hand: null } && step.Works)
            {
                running.Shown = false;
                running.Window?.Hide();
            }
            running.Told = step;
            running.Job.Told.Step(step);
        }
        log?.Invoke($"vAMSYS window: {Regex.Replace(step.At.ToString(), "(?<=.)(?=[A-Z])", " ").ToLowerInvariant()}");
    }
}
