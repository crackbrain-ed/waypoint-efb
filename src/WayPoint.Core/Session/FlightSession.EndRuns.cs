using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>How the flight ended and what became of its report, for whoever acts on it. None of them reads the stored status.</summary>
public sealed partial class FlightSession
{
    private static bool RecordingOver(StoredFlight flight) => flight.Status == FlightStatus.Completed;

    private bool Finished => _flight is { } flight && RecordingOver(flight);

    /// <summary>Finished, and the pilot has not put it away: its asks can be answered.</summary>
    private bool OnStand(StoredFlight flight) => RecordingOver(flight) && flight.Id != _doneId;

    /// <summary>What wayPoint does by itself at the end may run: the flight ended as planned, or the pilot said what became of its report.</summary>
    private bool EndRuns(StoredFlight flight) => OnStand(flight)
        && (flight.State.End is null or { Final: true } || (!EndJudge.StaysOpen(flight.State.End) && flight.State.Report is { Open: false, By: SaidBy.Pilot }));

    /// <summary>The flight is over or parked, and the pilot still has its report to answer, or the flight to end. No program is closed before that.</summary>
    public bool EndWaits => _flight is { } flight
        && (StaysOpen(flight) || (OnStand(flight) && (!EndRuns(flight) || (OpenReport() is not null && !(_handling?.FlightId == flight.Id && _handling.Sends)))));

    /// <summary>The flight the pilot ended last, while no other began.</summary>
    private (string FlightId, string Tracker, FlightReport? Report)? _ended;

    /// <summary>The report of the flight that ended last, once nothing more comes of it, with its tracker. Null: that is not so, or not known.</summary>
    public (string Tracker, FlightReport Report)? ReportSettled
    {
        get
        {
            // An aircraft that only stands in the sim is no flight yet.
            var (tracker, report) = _flight is null or { Start: null, Active: false } ? (_ended?.Tracker, _ended?.Report)
                : Finished ? (On.Tracker, _flight.State.Report) : default;
            // What the log says of a flight still held is proven by its own counts.
            if (_flight is { } held && RecordingOver(held) && report is { By: SaidBy.TrackerLog }) return null;
            return tracker is not null && report is { Is: ReportIs.Sent or ReportIs.None } ? (tracker, report) : null;
        }
    }
}
