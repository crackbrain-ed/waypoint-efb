using WayPoint.Core.Aircraft;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>"This is not right": the pilot corrects how a finished flight ended.</summary>
public sealed partial class FlightSession
{
    /// <summary>The question at its end is open: its answers are the way.</summary>
    private bool AsksAtEnd(StoredFlight flight) => _flight?.Id == flight.Id && EndHeld() is not null;

    /// <summary>Null while the question at its end is open.</summary>
    private EndTold? EndToldOf(StoredFlight flight, PlanSummary? plan)
    {
        if (AsksAtEnd(flight)) return null;
        var seen = flight.State.End;
        // Its own answers are the way while the report is still open.
        var open = OpenReport()?.FlightId == flight.Id || Reminder(flight.Id) is not null;
        var report = FlightReport.Of(flight, id => _recorder.Store.LoadNetwork(id).Asks);
        return new(new(seen is null ? EndKind.NotKnown : EndJudge.Of(flight, false), seen?.Airport, report?.Is, report?.By),
            Code(plan?.Destination.Icao) ?? Code(flight.Start?.To), Scenarios.Of(flight.Start).Tracker is not null && !open) { Said = flight.State.Corrected };

        static string? Code(string? code) => KnownAirports.IsCode(code) ? code : null;
    }

    /// <summary>Writes down what the pilot says, or takes it back. It sends, presses, closes and disconnects nothing.</summary>
    /// <param name="typed">Null: as it was seen.</param>
    public CommandResult CorrectEnd(string id, EndTyped? typed, DateTimeOffset now)
    {
        try
        {
            var held = _flight?.Id == id ? _flight : null;
            if ((held ?? _recorder.Store.Load(id)) is not { } flight) return CommandResult.NoFlight;
            if (AsksAtEnd(flight)) return CommandResult.AnswerFirst;
            if (!EndJudge.InLogbook(flight)) return CommandResult.NotCompleted;
            if (held is not null && _rowsUnread) return CommandResult.StoreUnavailable;
            var plan = PlanOf(flight, held?.Plan ?? _recorder.Store.LoadPlan(id)).Plan;
            if (EndToldOf(flight, plan) is not { } told || (typed?.Report is not null && !told.ReportToo)) return CommandResult.AnswerFirst;
            var was = flight.State.Corrected;
            if (Corrected(flight, plan?.Origin.Icao ?? flight.Start?.From, told, typed, now, out var next) is { } no) return no;
            if (next == (was is null || next is null ? was : was with { At = next.At })) return CommandResult.Ok;
            flight.State.Corrected = next;
            if (held is null) _recorder.Store.Save(new(flight, [], [], []));
            else
            {
                _recorder.Touch();
                if (!_recorder.Flush(now, stamp: false))
                {
                    flight.State.Corrected = was;
                    _recorder.Touch();
                    return CommandResult.StoreUnavailable;
                }
            }
        }
        catch (StoreException) { return CommandResult.StoreUnavailable; }
        if (_book.ContainsKey(id))
        {
            Reread(id);
            _bookVersion++;
        }
        LogbookChanged();
        return CommandResult.Ok;
    }

    /// <param name="next">Null: nothing differs from what was seen.</param>
    /// <returns>Why it is refused.</returns>
    private static CommandResult? Corrected(StoredFlight flight, string? from, EndTold told, EndTyped? typed, DateTimeOffset now, out EndCorrection? next)
    {
        next = null;
        if (typed is null) return null;
        if (typed.Airport is not null && !KnownAirports.IsCode(typed.Airport)) return CommandResult.BadCode;
        var (seen, to) = (told.Seen, told.To);
        var at = typed.Airport ?? seen.Airport;
        (EndKind Kind, string? Airport)? end = typed.End switch
        {
            EndAs.Arrived => to is null ? (EndKind.EndedAt, at) : (EndKind.Arrived, to),
            EndAs.Returned => (EndKind.Returned, KnownAirports.IsCode(from) ? from : at),
            // The airport decides, as where wayPoint judges it.
            EndAs.Diverted when typed.Airport is null && seen.Kind != EndKind.Diverted => null,
            EndAs.Diverted => at == to ? (EndKind.Arrived, at) : at == from ? (EndKind.Returned, at) : (EndKind.Diverted, at),
            EndAs.Stopped => (at is null && FlightFigures.Times(flight.Stages) is { Landed: null, OnBlocks: null } ? EndKind.StoppedInFlight : EndKind.StoppedAfterLanding, at),
            _ => (seen.Kind, seen.Airport),
        };
        if (end is not { } its || its is (EndKind.EndedAt, null)) return CommandResult.BadCode;
        var same = its == (seen.Kind, seen.Airport);
        var report = typed.Report == seen.Report ? null : typed.Report;
        if (!same || report is not null) next = new(same ? null : its.Kind, same ? null : its.Airport, report, now);
        return null;
    }
}
