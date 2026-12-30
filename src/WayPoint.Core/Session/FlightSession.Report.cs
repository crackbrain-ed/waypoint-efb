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
    /// <summary>The flight finished without its report seen as sent, until the next Start or "It's sent".</summary>
    private (string FlightId, string Callsign, bool Elsewhere)? _unsentReport;
    /// <summary>The tracker of that flight.</summary>
    private string? _unsentTo;
    /// <summary>The tracker of the reminder's flight, while it can be opened: here and in use. No other is given for it.</summary>
    private PluginEntry? UnsentTracker =>
        _unsentReport is not null && _plugins?.Filler<IFlightTracker>(_unsentTo)?.Plugin is { Usable: true } its ? its : null;

    /// <summary>
    /// The tracker that a press of this flight may open: the reminder's own, else the one of the flight held. A flight that was put away
    /// has none, but for its reminder. Known false: the flight is neither.
    /// </summary>
    public (bool Known, string? Tracker, string Called) TrackerToOpen(string id) => _unsentReport?.FlightId == id
        ? (true, UnsentTracker?.Id, UnsentTracker?.Called ?? "your tracker") : (HoldsFlight(id) && id != _doneId, TrackerId, TrackerName);

    /// <summary>This flight is the reminder's, and its tracker can be opened.</summary>
    public bool ReminderOpens(string id) => _unsentReport?.FlightId == id && UnsentTracker is not null;

    /// <summary>The finished flight taken up from the file: for its report and for nothing else.</summary>
    private ReportKept? _takenForReport;
    private ReportKept? _reportWritten;
    /// <summary>The flight file was not open yet, so what the small file names was not looked for: it is not written over.</summary>
    private bool _reportUnread;

    /// <summary>A flight that ended longer ago than this comes back as Fly's reminder only, not with its question.</summary>
    private static readonly TimeSpan ReportAskedFor = TimeSpan.FromDays(7);

    /// <summary>The flight held was finished before this run. Nothing of it goes on but its report.</summary>
    private bool ReportOnly => _takenForReport is { } kept && kept.FlightId == _flight?.Id;

    /// <summary>The report of the finished flight on screen while it is not seen as sent; null otherwise.</summary>
    private (string FlightId, string Callsign)? OpenReport()
    {
        if (_flight is not { Status: FlightStatus.Completed } flight || flight.Id == _doneId) return null;
        var ask = _rowsUnread ? null : Plan?.StateOf(AskIds.Of(TrackerStep.Complete));
        // Taken up from the file it is open until something says otherwise: its rows may not be readable yet.
        return ask == "open" || (ask is null && ReportOnly)
            ? (flight.Id, Plan?.Picked?.Callsign ?? (ReportOnly ? _takenForReport!.Callsign : "")) : null;
    }

    private ReportView? ReportViewOf(DateTimeOffset now)
    {
        if (OpenReport() is null) return null;
        var handling = Handled();
        var maybe = _rowsUnread || Plan is not { Log.Readable: true } || (handling?.ReportMayBeSent ?? ReportOnly);
        return new(MaySendReport(now), maybe, ReportOnly,
            _rowsUnread || Plan is not { } plan ? null : handling?.ReportHeld(Facts(plan, now, false, null, null, null), maybe));
    }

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

    /// <summary>"It's sent", on Fly's reminder.</summary>
    public CommandResult ReportSent(string id)
    {
        if (_unsentReport?.FlightId != id) return CommandResult.AskClosed;
        if (!KeepSaidSent(id)) return CommandResult.StoreUnavailable;
        _unsentReport = null;
        // The pilot's own word: the one thing that ends a reminder whose tracker is not here, and only the one of this flight.
        if (_reports is { Away: true } && _reportWritten?.FlightId == id && _reports.Save(null)) _reportWritten = null;
        else KeepReport();
        return CommandResult.Ok;
    }

    /// <summary>The flight is put away: its open report becomes Fly's reminder.</summary>
    private void LeaveReport()
    {
        if (OpenReport() is { } open) (_unsentReport, _unsentTo) = ((open.FlightId, open.Callsign, false), On.Tracker);
    }

    /// <summary>A flight that stayed open was never asked about its report. It is the pilot's, unless the tracker's log has it as sent.</summary>
    private void LeaveHeldReport(StoredFlight flight)
    {
        if (On.Tracker is not { } tracker || Plan is { ReportSending: true }) return;
        (_unsentReport, _unsentTo) = ((flight.Id, Plan?.Picked?.Callsign ?? "", true), tracker);
        KeepReport();
    }

    /// <summary>The small file says what is still to be remembered. One that can't be written is tried again on the tick.</summary>
    private void KeepReport()
    {
        if (_reports is null or { Away: true } || _reportUnread) return;
        var kept = OpenReport() is { } open ? new ReportKept(open.FlightId, open.Callsign, false)
            : _unsentReport is { } left ? new ReportKept(left.FlightId, left.Callsign, true, left.Elsewhere) : null;
        if (kept != _reportWritten && _reports.Save(kept, kept is { Left: false } ? On.Tracker : _unsentTo)) _reportWritten = kept;
    }

    /// <summary>
    /// After a start: the newest completed flight comes back when its report was left open, for the report only. When
    /// another flight is held, or it can't be read or ended too long ago, the reminder on Fly is what is left.
    /// </summary>
    private void TakeUpReport(DateTimeOffset now)
    {
        _reportUnread = _recorder.Store is ReopeningStore { IsOpen: false };
        if (_reports is null || _reportUnread) return;
        if (_reports.Load() is not { } kept) return;
        (_reportWritten, _unsentTo) = (kept, _reports.Tracker);
        // Held after all, as its end never reached the flight file: its own ask speaks of the report.
        if (kept.FlightId == _flight?.Id) return;
        if (_reports.Away)
        {
            // Without its tracker there is no question to ask and nothing to press: Fly's line alone is true.
            _unsentReport ??= (kept.FlightId, kept.Callsign, kept.Elsewhere);
            return;
        }
        // An aircraft that only stands in the sim is no flight yet.
        if (kept.Left || _flight is not (null or { Status: FlightStatus.Open, Active: false, Start: null }) || Newest(kept.FlightId) is not { } flight
            || now - (flight.EndedAt ?? flight.LastSavedAt ?? flight.StartedAt) > ReportAskedFor)
        {
            _unsentReport ??= (kept.FlightId, kept.Callsign, kept.Elsewhere);
            return;
        }
        var saved = flight.LastSavedAt ?? flight.EndedAt ?? flight.StartedAt;
        if (_flight is not null)
        {
            _recorder.Discard();
            LetGo();
        }
        _takenForReport = kept;
        _recorder.Begin(flight, saved, stored: true);
        _flight = flight;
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
        if (!ReportOnly || OpenReport() is not null) return false;
        _recorder.Release();
        LetGo();
        _takenForReport = null;
        return true;
    }

    private StoredFlight? Newest(string id)
    {
        try { return _recorder.Store.LoadNewest(_source, 1, completedOnly: true) is [{ } newest] && newest.Id == id ? newest : null; }
        catch (StoreException) { return null; }
    }
}
