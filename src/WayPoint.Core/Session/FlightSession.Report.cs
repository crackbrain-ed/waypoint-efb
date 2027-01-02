using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

/// <summary>
/// The report of a finished flight, until it was seen as sent or the pilot finished without it. It outlives Done
/// and a restart in a small file of its own.
/// </summary>
public sealed partial class FlightSession
{
    private readonly IReportKeeper? _reports;
    /// <summary>The flights finished without their report seen as sent, the newest first. Only the pilot's word or the log ends one.</summary>
    private readonly List<ReportKept> _unsent = [];
    private ReportKept? Reminder(string? id) => _unsent.Find(r => r.FlightId == id);
    /// <summary>The tracker of the reminder's flight, while it can be opened: here and in use. No other is given for it.</summary>
    private PluginEntry? UnsentTracker(ReportKept? reminder) =>
        reminder is not null && _plugins?.Filler<IFlightTracker>(reminder.Tracker)?.Plugin is { Usable: true } its ? its : null;

    /// <summary>
    /// The tracker that a press of this flight may open: the reminder's own, else the one of the flight held. A flight that was put away
    /// has none, but for its reminder. Known false: the flight is neither.
    /// </summary>
    public (bool Known, string? Tracker, string Called) TrackerToOpen(string id) => Reminder(id) is { } its
        ? (true, UnsentTracker(its)?.Id, UnsentTracker(its)?.Called ?? "your tracker") : (HoldsFlight(id) && id != _doneId, TrackerId, TrackerName);

    /// <summary>This flight has a reminder, and its tracker can be opened.</summary>
    public bool ReminderOpens(string id) => UnsentTracker(Reminder(id)) is not null;

    /// <summary>The finished flight taken up from the file: for its report and for nothing else.</summary>
    private ReportKept? _takenForReport;
    /// <summary>The flight file was not open yet, so what the small file names was not looked for: it is not written over.</summary>
    private bool _reportUnread;

    /// <summary>A flight that ended longer ago than this comes back as Fly's reminder only, not with its question.</summary>
    private static readonly TimeSpan ReportAskedFor = TimeSpan.FromDays(7);

    /// <summary>The flight held was finished before this run. Its report is pressed for only after "Send it".</summary>
    private bool ReportOnly => _takenForReport is { } kept && kept.FlightId == _flight?.Id;

    /// <summary>The interrupted flight that an older version left parked, with only Resume missing to finish it. Null once it goes on.</summary>
    private string? _stoodBefore;

    /// <summary>Finished before this run, or its end was read by an older version alone: nothing is pressed for its report before "Send it".</summary>
    private bool EndedBefore => ReportOnly || EndGoesOn || (_stoodBefore is { } id && id == _flight?.Id);

    public bool ReportOpen => OpenReport() is not null;

    /// <summary>The report of the finished flight on screen while it is not seen as sent; null otherwise.</summary>
    private (string FlightId, string Callsign)? OpenReport()
    {
        if (_flight is not { } flight || !OnStand(flight)) return null;
        var ask = _rowsUnread ? null : Plan?.StateOf(AskIds.Of(TrackerStep.Complete));
        // Taken up from the file it is open until something says otherwise: its rows may not be readable yet.
        return flight.State.Report?.Open ?? (ask == "open" || (ask is null && ReportOnly))
            ? (flight.Id, Plan?.Picked?.Callsign ?? (ReportOnly ? _takenForReport!.Callsign : "")) : null;
    }

    private ReportView? ReportViewOf(DateTimeOffset now)
    {
        var value = _flight?.State.Report;
        if (OpenReport() is null) return Reminder(_flight?.Id) is not null ? new(false, value?.Is == ReportIs.MayBeSent, false) : null;
        var handling = Handled();
        var maybe = _rowsUnread || Plan is not { Log.Readable: true } || (handling?.ReportMayBeSent ?? ReportOnly)
            || (value?.Is == ReportIs.MayBeSent && handling?.Sends != true);
        var facts = Plan is { } plan ? Facts(plan, now, false, null, null, null) : null;
        var (stands, waitsFor) = ReportGoes(now);
        return new(MaySendReport(now), maybe, EndedBefore, _rowsUnread || facts is null ? null : handling?.ReportHeld(facts, maybe), stands, waitsFor);
    }

    private (string? Stands, string? For) ReportGoes(DateTimeOffset now) =>
        Handled() is { } handling && Plan is { } plan ? handling.ReportGoes(Facts(plan, now, false, null, null, null)) : (null, null);

    /// <summary>It may be going out at this moment: nobody can say then that there is none.</summary>
    private bool ReportGoesNow(string id, DateTimeOffset now) => HoldsFlight(id) && OpenReport() is not null && ReportGoes(now).Stands == "works";

    private bool MaySendReport(DateTimeOffset now) =>
        Handled() is { } handling && Plan is { } plan && handling.MaySend(Facts(plan, now, false, null, null, null));

    /// <summary>"Send it". After a restart nothing is pressed before this; otherwise what is under way goes on.</summary>
    public CommandResult SendReport(string id, DateTimeOffset now)
    {
        if (_flight?.Id != id) return CommandResult.NoFlight;
        if (OpenReport() is null) return CommandResult.AskClosed;
        return Handled() is { } handling && Plan is { } plan && handling.Send(Facts(plan, now, false, null, null, null))
            ? CommandResult.Ok : CommandResult.ReportYours;
    }

    /// <summary>The one place that sets the value of the flight held.</summary>
    /// <returns>False when it says nothing new.</returns>
    private bool Say(StoredFlight flight, ReportIs said, SaidBy by, DateTimeOffset now, bool tried = true, bool? stillThere = null)
    {
        var next = FlightReport.Next(flight.State.Report, said, by, now, tried);
        if (stillThere is { } still && next.Is == ReportIs.MayBeSent) next = next with { StillThere = still };
        if (next == flight.State.Report) return false;
        Put(flight, next);
        ForgetFlown();
        _recorder.Touch();
        return true;
    }

    private static void Put(StoredFlight flight, FlightReport next)
    {
        flight.State.Report = next;
        // Versions before 1.0.19 know a flown booking by this alone.
        if (next is { Is: ReportIs.Sent, By: SaidBy.Pilot } && flight.State.Booking is { Number: not null } booking) flight.State.Booking = booking with { ReportSaid = true };
    }

    /// <summary>What the log and the tracker's window show of the report of a flight that is parked and not put away.</summary>
    private bool SeeReport(StoredFlight flight, PlanFlow plan, DateTimeOffset now)
    {
        if (_rowsUnread || flight.Id == _doneId) return false;
        var ask = plan.StateOf(AskIds.Of(TrackerStep.Complete));
        if (On.Tracker is null || !(StaysOpen(flight) || (RecordingOver(flight) && ask is not null))) return false;
        var changed = false;
        // Closed as seen by a line of this run it proves nothing yet.
        if (flight.State.Report is null && FlightReport.OfAsk(ask == "seen" && plan.ReportSending ? null : ask, now) is var first) changed = Say(flight, first.Is, first.By, now);
        var handling = _handling?.FlightId == flight.Id ? _handling : null;
        if (handling is { ReportProven: true }) return Say(flight, ReportIs.Sent, SaidBy.TrackerLog, now) || changed;
        if (plan.ReportSending && handling?.HoldsReport != true) return Say(flight, ReportIs.MayBeSent, SaidBy.TrackerLog, now, stillThere: handling?.StillThere) || changed;
        if (handling?.MayBeMade(TrackerStep.Submit) ?? plan.TrackerPressed(TrackerStep.Submit)) return Say(flight, ReportIs.MayBeSent, SaidBy.WayPoint, now, stillThere: handling?.StillThere) || changed;
        if (!StaysOpen(flight) || handling is null) return changed;
        if (handling.LeftUnsent) return Say(flight, ReportIs.None, SaidBy.WayPoint, now) || changed;
        // Tracked again after all.
        if (!handling.ShowsThisFlight || flight.State.Report is not { Is: ReportIs.None, By: SaidBy.WayPoint } gone) return changed;
        flight.State.Report = new(ReportIs.NotSent, SaidBy.WayPoint, now, gone.Tried);
        _recorder.Touch();
        return true;
    }

    /// <summary>The flight goes on, so its report is still to come. One that may be out stays.</summary>
    private static void ReportToCome(StoredFlight flight)
    {
        if (flight.State.Report is { MayBeOut: false }) flight.State.Report = null;
    }

    /// <summary>wayPoint's own Submit is known not to have been made, also where another flight began before that was known.</summary>
    private void SubmitNotMade(string id)
    {
        try
        {
            var held = _flight?.Id == id;
            if (!held && !_recorder.Flush(_clockNow, stamp: false)) return;
            if ((held ? _flight : _recorder.Store.Load(id)) is not { State.Report: { Is: ReportIs.MayBeSent, By: SaidBy.WayPoint } report } flight) return;
            flight.State.Report = new(ReportIs.NotSent, SaidBy.WayPoint, report.At);
            if (held) _recorder.Touch();
            else
            {
                _recorder.Store.Save(new(flight, [], [], []));
                ForgetFlown();
                if (_ended is { } ended && ended.FlightId == id) _ended = ended with { Report = flight.State.Report };
            }
            if (_unsent.FindIndex(r => r.FlightId == id) is >= 0 and var at)
            {
                _unsent[at] = _unsent[at] with { SubmitAt = null, Stopped = true };
                KeepReport();
            }
        }
        // The report stays in doubt, which asks for more than is needed and hides nothing.
        catch (StoreException) { }
    }

    /// <summary>The pilot's word on the report of the flight on screen: "It's sent", or that there is none. An ask still open closes with it.</summary>
    private CommandResult AnswerReport(string id, ReportIs said, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id || Plan is not { } plan) return CommandResult.NoAsk;
        if (OpenReport() is null) return CommandResult.AskClosed;
        if (said == ReportIs.None && EndHeld() is not null) KeepAnswer(flight, EndSaid.NoReport, now);
        Say(flight, said, SaidBy.Pilot, now);
        CloseReportAsk(plan, said, now);
        KeepReport();
        return CommandResult.Ok;
    }

    private void CloseReportAsk(PlanFlow plan, ReportIs said, DateTimeOffset now)
    {
        const AskId ask = AskId.TrackerComplete;
        if (!_rowsUnread && plan.StateOf(ask) == "open")
        {
            var effects = (said == ReportIs.Sent ? plan.Done(ask, now) : plan.Skip(ask, now)).Effects;
            TrackerAskAnswered(plan.FlightId, ask);
            Apply(effects, now);
        }
        else _recorder.Flush(now, stamp: false);
    }

    /// <summary>"It's sent", on Fly's reminder or where the finished flight asks.</summary>
    public CommandResult ReportSent(string id, DateTimeOffset now)
    {
        if (Reminder(id) is { } reminder) return AnswerReminder(reminder, ReportIs.Sent, now);
        return AnswerReport(id, ReportIs.Sent, now) is CommandResult.Ok ? CommandResult.Ok : CommandResult.AskClosed;
    }

    private CommandResult AnswerReminder(ReportKept reminder, ReportIs said, DateTimeOffset now)
    {
        if (!KeepSaid(reminder.FlightId, said, now, SaidBy.Pilot)) return CommandResult.StoreUnavailable;
        _unsent.Remove(reminder);
        KeepReport();
        return CommandResult.Ok;
    }

    /// <summary>The flight is put away: its open report becomes Fly's reminder. A doubt that nobody looks at any more is kept with it.</summary>
    private void LeaveReport(DateTimeOffset now)
    {
        if (OpenReport() is not { } open) return;
        if (!_rowsUnread && ReportViewOf(now) is { MayBeSent: true } && Say(_flight!, ReportIs.MayBeSent, SaidBy.WayPoint, now, tried: false)) _recorder.Flush(now, stamp: false);
        Leave(open.FlightId, open.Callsign, false, stopped: ReportGoes(now).Stands is not null && _flight!.State.Report is not { Is: ReportIs.MayBeSent });
    }

    private void Leave(string id, string callsign, bool elsewhere, bool stopped = false)
    {
        _unsent.RemoveAll(r => r.FlightId == id);
        _unsent.Insert(0, new(id, callsign, true, elsewhere, _flight?.EndedAt) { Tracker = ReportTracker, SubmitAt = SubmitAt, Stopped = stopped });
    }

    private DateTimeOffset? SubmitAt => _flight?.State.Report is { Is: ReportIs.MayBeSent, By: SaidBy.WayPoint, MayBeOut: true } report ? report.At : null;

    /// <summary>Nobody watches it any more: until the longest time of a press is over nobody can say that there is no report.</summary>
    private static bool MayGoOut(ReportKept reminder, DateTimeOffset now) => reminder.SubmitAt is { } at && Within(now - at, TrackerRules.TrackingWait);

    private string ReportTracker => On.Tracker ?? _takenForReport?.Tracker ?? "";

    /// <summary>A flight that stayed open was never asked about its report. It is the pilot's, unless it was seen sent, or gone from the tracker.</summary>
    private void LeaveHeldReport(StoredFlight flight)
    {
        if (On.Tracker is null || flight.State.Report is { Open: false }) return;
        Leave(flight.Id, Plan?.Picked?.Callsign ?? "", flight.State.Report?.Is != ReportIs.MayBeSent);
        KeepReport(letGo: true);
    }

    /// <summary>The small file says what is still to be remembered. One that can't be read or written is tried again on the tick.</summary>
    /// <param name="letGo">The flight still held is just being put away: it asks nothing more.</param>
    private void KeepReport(bool letGo = false)
    {
        if (_reports is null || _reportUnread) return;
        if (_reports.Unread) Remind(StillOpen(_reports.Load()));
        var open = letGo ? null : OpenReport();
        // A flight of an older flight file ends once more: its question takes the reminder's place.
        if (open is not null) _unsent.RemoveAll(r => r.FlightId == open.Value.FlightId);
        _reports.Save(open is { } its ? [new(its.FlightId, its.Callsign, false, At: _flight!.EndedAt) { Tracker = ReportTracker, SubmitAt = SubmitAt }, .. _unsent] : _unsent);
    }

    /// <summary>What was kept is older than what this run left.</summary>
    private void Remind(IEnumerable<ReportKept> kept) =>
        // One whose tracker is not here stays as it is: its question may still be asked once the tracker is back.
        _unsent.AddRange(kept.Where(k => Reminder(k.FlightId) is null).Select(k => k.Away ? k : k with { Left = true }).ToList());

    /// <summary>Without those answered already, where the small file could not be written after it.</summary>
    private List<ReportKept> StillOpen(IReadOnlyList<ReportKept> kept)
    {
        // Held after all, as its end never reached the flight file: its own ask speaks of the report.
        return [.. kept.Where(k => (k.Left || k.FlightId != _flight?.Id) && !Answered(k.FlightId))];

        bool Answered(string id)
        {
            try { return _recorder.Store.Load(id)?.State.Report is { Open: false }; }
            catch (StoreException) { return false; }
        }
    }

    /// <summary>After a start the newest completed flight comes back for its open report, for a step of its end that is left, or for its page alone once it is over.
    /// Of every other flight, and where it can't be read or ended too long ago, the reminder on Fly is what is left.</summary>
    private void TakeUpReport(DateTimeOffset now)
    {
        _reportUnread = _recorder.Store is ReopeningStore { IsOpen: false };
        if (_reportUnread) return;
        var all = _reports is null ? [] : StillOpen(_reports.Load());
        // Without its tracker there is no question to ask and nothing to press: Fly's line alone is true.
        // An aircraft that only stands in the sim is no flight yet.
        var newest = _flight is null or { Status: FlightStatus.Open, Active: false, Start: null } ? Newest() : null;
        var kept = newest is null || now - (newest.EndedAt ?? newest.LastSavedAt ?? newest.StartedAt) > ReportAskedFor ? null : all.Find(k => k is { Left: false, Away: false } && k.FlightId == newest.Id);
        var goesOn = newest is not null && all.All(k => k == kept || k.FlightId != newest.Id || (k.Left && newest.State.Ended is { OnStand: false })) && EndLeft(newest, now);
        var page = !goesOn && newest is not null && kept is null && IsOver(newest);
        if (newest is not { } flight || (kept is null && !goesOn && !page))
        {
            Remind(all);
            return;
        }
        Remind(all.Where(k => k != kept));
        var saved = flight.LastSavedAt ?? flight.EndedAt ?? flight.StartedAt;
        if (_flight is not null)
        {
            _recorder.Discard();
            LetGo();
        }
        _takenForReport = kept;
        (_goesOn, _standUnseen) = (goesOn ? (flight.Id, now) : null, goesOn || page);
        _recorder.Begin(flight, saved, stored: true);
        _flight = flight;
        if (page) _doneId = flight.Id;
        if (goesOn)
        {
            // Put away before: only what was closing goes on, and Fly stays as it is.
            if (flight.State.Ended is { OnStand: false } or { OverAt: not null }) _doneId = flight.Id;
            if (flight.State.Ended is { Apps: not null }) _loadedSinceEnd = true;
        }
        _detector = Stages.StageDetector.Restore(flight.State.Detector, _stageRules);
        RebuildFigures();
        RestorePlan(flight);
        JudgeOnStand(saved);
        // With its plan still unread, whether the ask stands is not known: the flight is held, and judged again once it is read.
        LeaveAnswered();
    }

    /// <summary>The flight taken up for its report goes when the report was answered, or seen as sent, just before the end.</summary>
    private bool LeaveAnswered()
    {
        if (!ReportOnly || OpenReport() is not null || (EndGoesOn && EndLeft(_flight!, _goesOn!.Value.At))) return false;
        _recorder.Release();
        LetGo();
        _takenForReport = null;
        return true;
    }

    /// <summary>The word of the pilot, or of the tracker's log, on the report of a flight that is put away.</summary>
    /// <returns>False when it could not be saved: it is still to be said.</returns>
    private bool KeepSaid(string id, ReportIs said, DateTimeOffset now, SaidBy by)
    {
        ForgetFlown();
        if (OvertakenBy(id) is not null) _overtaken = null;
        try
        {
            // The flight just finished is still held, and saved from here: what is written beside it would be lost.
            if (_flight is { } held && held.Id == id)
            {
                Say(held, said, by, now);
                return _recorder.Flush(now, stamp: false);
            }
            // What is still in memory of a flight that just ended would be written over it.
            if (!_recorder.Flush(now, stamp: false)) return false;
            if (_recorder.Store.Load(id) is not { } flight) return true;
            Put(flight, FlightReport.Next(flight.State.Report, said, by, now));
            _recorder.Store.Save(new(flight, [], [], []));
            if (_ended is { } ended && ended.FlightId == id) _ended = ended with { Report = flight.State.Report };
            return true;
        }
        catch (StoreException) { return false; }
    }

    /// <summary>What <see cref="Newest"/> read or why it could not, for the first look at the logbook after it.</summary>
    private (IReadOnlyList<StoredFlight> Flights, StoreException? Failed)? _readAtStart;

    private StoredFlight? Newest()
    {
        try
        {
            var few = _recorder.Store.LoadNewest(_source, Few);
            _readAtStart = (few, null);
            return few.FirstOrDefault(RecordingOver) ?? (few.Count < Few ? null : _recorder.Store.LoadNewest(_source, 1, completedOnly: true).FirstOrDefault());
        }
        catch (StoreException e)
        {
            _readAtStart ??= ([], e);
            return null;
        }
    }

    private const int Few = 10;

    private IReadOnlyList<StoredFlight> NewestFew()
    {
        var read = _readAtStart;
        _readAtStart = null;
        return read is not { } its ? _recorder.Store.LoadNewest(_source, Few) : its.Failed is { } why ? throw why : its.Flights;
    }
}
