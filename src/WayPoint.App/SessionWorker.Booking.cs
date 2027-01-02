using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Booking;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>Wires the booking window's job and its answers to the session's channel.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The flight being booked in the window, and the airline and its host it was started for.</summary>
    private (string FlightId, string? Airline, string Host, bool ByHand, bool LookOnly)? _bookingJob;
    /// <summary>What that job tells the flight with.</summary>
    private BookingTold? _bookingTold;
    /// <summary>What the flight said yes to, until the page has its press or the job is over.</summary>
    private (string FlightId, BookingValues Values, string Site, DateTimeOffset Recorded)? _bookingYes;

    /// <summary>On the session's channel. False when the window is not to be used: the browser is, as before.</summary>
    /// <param name="show">The pilot asked for the airline's page: a look is made in front of them.</param>
    private bool Book(FlightSession session, string id, Uri fallback, DateTimeOffset now, bool show = false)
    {
        // An airline that wayPoint books at on no page is booked at in the pilot's browser.
        if (_plans is not { Booking: { } window } plans || session.Site.Books is null) return false;
        var told = new BookingTold(this, id, fallback);
        if (session.BookingJobFor(id, told) is not { } job) return false;
        // Only the job that pressed can say what became of it: while it works or waits, nothing takes its window.
        if (job.LookOnly && window.Front(id)) return true;
        job = job with { Show = show && job.LookOnly };
        // Picked from the airline's list: the booking is for that airline alone. No list is read while a flight is open.
        if (job is { ByHand: false, LookOnly: false, Values.Row: not null }) job = job with { Pilot = plans.Lists?.Pilot };
        (told.Site, told.Press, told.Until) = (job.Site, job.LookOnly ? session.OpenPress : null, (session.DispatchedAt ?? now).AddMinutes(30));
        _bookingYes = null;
        _bookingJob = (id, job.Site.Airline, job.Site.Start.Host, job.ByHand, job.LookOnly);
        (_bookingTold, session.BookingLooks) = (told, job.LookOnly);
        // Stopped at wayPoint's own limit, right before the press: that window does nothing more.
        if (session.BookingStepOf(id) is { At: BookingAt.Limited }) window.Stop();
        // An open window keeps what it said: another press on Open only brings it to the front.
        if (session.BookingStepOf(id) is null or { At: BookingAt.Closed or BookingAt.NoRuntime or BookingAt.CantTell or BookingAt.Limited })
            session.Booking(id, new(job.ByHand ? BookingAt.Yours : BookingAt.Opening), now);
        // One window per site: a reading of the lists, a check or a sign-in goes, and the step looks itself.
        StopReading();
        StopSignIn(job.Site.Airline);
        window.Book(job);
        return true;
    }

    /// <summary>
    /// Opening the airline's site from Fly: the same window without a flight. wayPoint looks at the page the pilot has open, for where the
    /// airline has them, and does nothing on it. A window a jumpseat left open for the pilot is the one they mean: it stays as they left it.
    /// </summary>
    /// <param name="early">A page was opened in the PC's browser a moment ago: no other one is.</param>
    public Task<(CommandResult Result, Snapshot Snapshot)> OpenAirlineAsync(Func<bool>? early = null) => Command((s, _) =>
    {
        if (_plans is not { } plans || SiteOf(PilotsAirline) is not { } airline || KeptOut(PilotsAirline)) return CommandResult.SetupNeeded;
        if (!s.CanStart) return CommandResult.FlightOpen;
        if (Jumpseating) return CommandResult.Jumpseating;
        s.BookingsOpened();
        // Before anything is stopped: that closes it.
        if (plans.Jumpseat is { Left: true } left && left.Show()) return CommandResult.Ok;
        var site = BookingSite.For(airline, PilotsAirline);
        // With a booking open the window opens on it, not on the list of additional flights.
        var open = (ReadsAirline || s.Looks) && plans.Lists?.View.Open is not null;
        // The limit is on the pages wayPoint opens in its own windows. In the pilot's browser the page is theirs, and wayPoint reads nothing there.
        var limited = plans.Booking?.Until(site, open) is not null;
        if (limited && plans.Booking!.FrontByHand()) return CommandResult.Ok;
        if (plans.Booking is not { } window || limited)
        {
            if (early?.Invoke() == true) return CommandResult.OpenedJustNow;
            // Nothing tells when that page is closed: wayPoint's own page in front again does.
            (_listBefore, _bookingsOpen) = (plans.Lists?.ReadAt, true);
            plans.Opener.Open(airline.Uri);
            return CommandResult.Ok;
        }
        StopReading();
        StopSignIn(PilotsAirline);
        (_bookingYes, _bookingsOpen) = (null, true);
        var told = new BookingTold(this, "", airline.Uri) { Site = site };
        _bookingJob = ("", PilotsAirline, told.Site.Start.Host, true, false);
        window.Book(new("", told.Site, BookingValues.None, false, told) { ByHand = true, OnBooking = open });
        return CommandResult.Ok;
    });

    private void StopReading()
    {
        _plans?.Lists?.Stop();
        _plans?.Events?.Stop();
        LeaveJumpseat();
        (_eventsDue, _eventsAgain) = (false, false);
    }

    /// <summary>On the session's channel: kept with its time, for the airline saved now.</summary>
    private void AirportSeen(FlightSession session, string icao, string host, DateTimeOffset now)
    {
        if (_plans is not { } plans || SiteOf(PilotsAirline) is not { } airline
            || !string.Equals(airline.Host, host, StringComparison.OrdinalIgnoreCase)) return;
        AirlineAirport airport = new(icao, now);
        session.AirlineAirportSeen(airport);
        plans.AirlineAirport?.Save(airline, airport);
    }

    /// <summary>"Try again": the old window goes, and the new job looks for a booking before it does anything. With an open press it only looks.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> RetryBookingAsync(string id) => HandCommand((s, now) =>
    {
        var result = Jumpseating ? CommandResult.Jumpseating : s.RetryBooking(id, now);
        if (result != CommandResult.Ok || _plans is not { Booking: { } window }) return result;
        BookAnew(s, window, id, now);
        return result;
    });

    private void BookAnew(FlightSession s, IBookingHandOver window, string id, DateTimeOffset now)
    {
        var (_, address) = s.OpenPlanPage(id);
        window.Stop();
        s.DropBooking();
        if (address is not null && !Book(s, id, address, now)) _plans!.Opener.Open(address);
    }

    /// <summary>The job in the window ends, and nothing it still says is heard.</summary>
    private void EndBookingJob()
    {
        if (_bookingTold is { } told) told.Over = true;
        (_bookingJob, _bookingYes, _bookingTold) = (null, null, null);
        _plans?.Booking?.Stop();
    }

    /// <summary>"I've booked it": from here on only "Book it for me" makes wayPoint book. A window the pilot books in stays.</summary>
    private void SaidBooked(FlightSession session, string id, DateTimeOffset now) => session.SaidBooked(id, () =>
    {
        if (_bookingJob is { ByHand: false }) EndBookingJob();
    }, now);

    /// <summary>The same where the planner can't be asked now: what the pilot said stands all the same.</summary>
    public Task<bool> SaidBookedAsync(string id) => Command((s, now) => { SaidBooked(s, id, now); return true; });

    /// <summary>"No booking there": the job ends and what it still says is not heard, then the open press ends. The next job looks before it books.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> NoBookingThereAsync(string id, DateTimeOffset? press) => Command((s, now) => s.NoBookingThere(id, press, EndBookingJob, now));

    /// <summary>A job ends once its flight no longer wants it, the airline's address changed, or wayPoint may not book any more.</summary>
    private void BookingJobs()
    {
        if (_bookingJob is not { } job || _plans is not { Booking: { } window } plans) return;
        // Switched off: a press that went to the page is still read to its answer, and all else of the job ends. A look goes with the
        // airline alone: it books nothing, so no other switch is about it.
        var off = KeptOut(job.Airline) || (!job.ByHand && !job.LookOnly && _session.BookingOut(job.FlightId));
        var back = off && _bookingYes is not null && window.TakeBack();
        if (off && !back && !job.LookOnly && _session.BookingSent(job.FlightId) && _session.BookingWanted(job.FlightId)
            && string.Equals(SiteOf(job.Airline)?.Host, job.Host, StringComparison.OrdinalIgnoreCase)) return;
        if (!off && (job.FlightId == "" ? _session.CanStart : _session.BookingWanted(job.FlightId) || (job.ByHand && _session.BookingPageWanted(job.FlightId)))
            && string.Equals(SiteOf(job.Airline)?.Host, job.Host, StringComparison.OrdinalIgnoreCase)
            && (job.ByHand || job.LookOnly || plans.Setup.Of(job.Airline).On(SettingUse.Book)))
        {
            // Allowed and not made yet, and it is not the flight's booking any more. A yes still to be asked for is judged when it is.
            if (_bookingYes is not { } yes || _session.BookingOff(yes.FlightId, yes.Values) is not { } why) return;
            _bookingYes = null;
            if (!window.TakeBack()) return;
            plans.Outside?.GiveBack(yes.Site);
            _session.BookingTakenBack(yes.FlightId, yes.Recorded, why, _source.Clock.GetUtcNow());
            return;
        }
        // Allowed and not made: certain only while the window can still take it back, so before it goes.
        if (_bookingYes is { } allowed && (back || window.TakeBack()))
        {
            plans.Outside?.GiveBack(allowed.Site);
            _session.BookingNotMade(allowed.FlightId, allowed.Recorded, _source.Clock.GetUtcNow());
        }
        (_bookingJob, _bookingYes) = (null, null);
        window.Stop();
        // "Booked" stays said; anything else of a job that is over does not.
        if (_session.BookingStepOf(job.FlightId) is not { At: BookingAt.Booked or BookingAt.NoPlanYet }) _session.DropBooking();
    }

    /// <summary>Some seconds after the booking page: the one read for the plan.</summary>
    private void ReadAfterBooking(string id)
    {
        var wait = _plans!.BookedWait;
        _reads.Add(Task.Run(async () =>
        {
            try
            {
                await Task.Delay(wait, Rounds, _stop.Token);
                // The flight may have been cancelled and another started meanwhile: its own follow-up must stay.
                _work.Writer.TryWrite((s, _) => { if (s.FlightId == id) _followUp = new(id, ReadReason.BookingSeen); });
            }
            catch (OperationCanceledException) { }
        }));
    }

    /// <summary>The press never went to the page, so it was no turn. By the press's own time: a later turn at the site is another press's.</summary>
    private void NoTurn(DateTimeOffset recorded)
    {
        if (_bookingYes is not { } yes || !yes.Recorded.EqualsExact(recorded)) return;
        _plans?.Outside?.GiveBack(yes.Site);
        _bookingYes = null;
    }

    private sealed class BookingTold(SessionWorker worker, string id, Uri fallback) : IBookingJobTold
    {
        /// <summary>The airline's site of the job, set before the window has it.</summary>
        public BookingSite Site = null!;
        /// <summary>The press this job is about: the one it looks for, or its own once that was allowed. On the session's channel.</summary>
        public DateTimeOffset? Press;
        /// <summary>The pilot ended what this job was about: no step of it counts any more. On the session's channel.</summary>
        public bool Over;
        /// <summary>A wait for the site ends in a press only so soon after the pilot's Dispatch: a later one is theirs.</summary>
        public DateTimeOffset Until;

        public void Step(BookingStep step) => worker._work.Writer.TryWrite((s, now) =>
        {
            // The last turn went between the look at the limit and the page: the press still opens it.
            if (id == "" && step.At == BookingAt.Limited)
            {
                worker._plans?.Opener.Open(fallback);
                return;
            }
            // The site got no press, so its turn is free for the one after the notices.
            if (step is { NotMade: { } recorded } and ({ NoPart: true } or { At: BookingAt.NoticesFirst })) worker.NoTurn(recorded);
            if (Over) return;
            if (id == "" && step.At == BookingAt.Closed) worker.BackFromBookings(s, now);
            // The pilot comes back from the page of the booking they fly: one read for the plan they made there.
            if (step.At == BookingAt.Closed && s.BookingPageWanted(id)) worker.ReadAfterBooking(id);
            // Its press may have booked: from here on the job only looks for it.
            if (step is { At: BookingAt.CantTell, Again: not null } && worker._bookingJob is { } job) (s.BookingLooks, worker._bookingJob) = (true, job with { LookOnly = true });
            s.Booking(id, step, now);
            // The booking is there already: one read for its plan, so a matching one carries the flight on.
            if (step.At == BookingAt.AlreadyBooked && s.BookingStepOf(id) is { At: BookingAt.AlreadyBooked }) worker.ReadAfterBooking(id);
        });

        public void NotMade(DateTimeOffset recorded, bool noPart) => worker._work.Writer.TryWrite((s, now) =>
        {
            if (noPart) worker.NoTurn(recorded);
            s.BookingNotMade(id, recorded, now);
        });

        public async Task<DateTimeOffset?> MayPressAsync(BookingValues read)
        {
            try
            {
                return await worker.Command<DateTimeOffset?>((s, now) =>
                {
                    if (Over) return null;
                    // A floor between two bookings and a few a day, over all flights.
                    var calls = worker._plans?.Outside;
                    if (s.Site.Books is { } books && calls?.Until(books.Site) is { } held)
                    {
                        s.Booking(id, new(BookingAt.Limited, Shown: held.Words), now);
                        return null;
                    }
                    if (s.Site.Books is not { } its || !s.MayBook(id, Site, read, now) || s.OpenPress is not { } recorded) return null;
                    calls?.Take(its.Site);
                    worker._bookingYes = (id, read, its.Site, recorded);
                    Press = recorded;
                    return recorded;
                });
            }
            catch (OperationCanceledException) { return null; }
        }

        public void Booked(string number) => worker._work.Writer.TryWrite((s, now) =>
        {
            if (s.Booked(id, number, now, Press)) worker.ReadAfterBooking(id);
        });

        public void At(string icao) => worker._work.Writer.TryWrite((s, now) => { if (Site.Airline == worker.PilotsAirline) worker.AirportSeen(s, icao, Site.Start.Host, now); });

        public bool MayAct => worker.Acts;
        public bool? GoesOn => worker._source.Clock.GetUtcNow() >= Until ? false : worker.ScreenSeen() ? true : null;
        public bool SwitchedOn => worker._plans?.Setup.Of(Site.Airline).On(SettingUse.Book) == true;

        public void NoWindow() => InBrowser(false);
        public void NoPart() => InBrowser(true);

        private void InBrowser(bool noPart) => worker._work.Writer.TryWrite((s, now) =>
        {
            if (id == "")
            {
                worker._plans?.Opener.Open(fallback);
                return;
            }
            // Not for another airline than the one saved now: its site is not opened, so it is not said to be.
            if (Over || !s.BookingWanted(id)
                || !string.Equals(worker.SiteOf(Site.Airline)?.Host, Site.Start.Host, StringComparison.OrdinalIgnoreCase)) return;
            worker._plans?.Opener.Open(fallback);
            s.Booking(id, new(BookingAt.NoRuntime) { NoPart = noPart }, now);
        });
    }
}
