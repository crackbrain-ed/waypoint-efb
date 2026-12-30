using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>Kept in the file by its number: a new one goes to the end.</summary>
public enum ReportIs { NotSent, MayBeSent, Sent, None }

/// <summary>What became of a flight's report. Null in place of one: the flight has none, or nobody said anything of it.</summary>
/// <param name="By">Sent by the tracker's log needs its line and its window with no flight left; None by wayPoint is a flight that went from that window unsent.</param>
/// <param name="Tried">Submit was pressed, or the log had its line, whatever the pilot said after it.</param>
/// <param name="StillThere">The log had its line, and the tracker's window went on showing the flight.</param>
public sealed record FlightReport(ReportIs Is, SaidBy By, DateTimeOffset At, bool Tried = false, bool StillThere = false)
{
    /// <summary>It is still to be sent, or to be looked at. The log's line with nothing against it asks nothing.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Open => Is == ReportIs.NotSent || (Is == ReportIs.MayBeSent && (StillThere || By != SaidBy.TrackerLog));

    /// <summary>The airline may have it: the flight's plan and booking are used up.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool MayBeOut => Tried || Is == ReportIs.Sent;

    /// <summary>The value after somebody said something. What says less than is known already changes nothing.</summary>
    /// <param name="tried">False for a doubt alone, such as of a log that can't be read.</param>
    public static FlightReport Next(FlightReport? was, ReportIs said, SaidBy by, DateTimeOffset at, bool tried = true)
    {
        var next = new FlightReport(said, by, at, (tried && said == ReportIs.MayBeSent) || was?.MayBeOut == true, said == ReportIs.MayBeSent && was?.StillThere == true);
        return (was?.Is, said) switch
        {
            (null, _) => next,
            (ReportIs.Sent, _) when was.By == SaidBy.TrackerLog => was,
            (_, ReportIs.Sent) when by == SaidBy.TrackerLog => next,
            // A line that came after the pilot's "No report"; what was known when it was said does not come back.
            (ReportIs.None, ReportIs.MayBeSent) when !was.Tried => next,
            (ReportIs.Sent or ReportIs.None, _) or (_, ReportIs.NotSent) => was,
            (ReportIs.MayBeSent, ReportIs.MayBeSent) => (was.By, by) == (SaidBy.WayPoint, SaidBy.TrackerLog) ? next : was,
            (ReportIs.MayBeSent, ReportIs.None) when by == SaidBy.WayPoint => was,
            _ => next,
        };
    }

    /// <summary>What an older version left: how the tracker's ask to complete and send was closed. A closed one counted as sent.</summary>
    public static FlightReport OfAsk(string? closedHow, DateTimeOffset at) => closedHow switch
    {
        "seen" => new(ReportIs.Sent, SaidBy.TrackerLog, at),
        "done" => new(ReportIs.Sent, SaidBy.Pilot, at),
        "skipped" => new(ReportIs.None, SaidBy.Pilot, at),
        _ => new(ReportIs.NotSent, SaidBy.WayPoint, at),
    };

    /// <summary>Of any stored flight, also of an older version's.</summary>
    /// <param name="asks">Read only where the flight itself does not say.</param>
    public static FlightReport? Of(StoredFlight flight, Func<string, IReadOnlyList<AskRow>> asks)
    {
        if (flight.State.Report is { } kept) return kept;
        var at = flight.EndedAt ?? flight.StartedAt;
        if (flight.State.Booking?.ReportSaid == true) return new(ReportIs.Sent, SaidBy.Pilot, at);
        return asks(flight.Id).FirstOrDefault(a => a.Id == AskIds.Shown(AskId.TrackerComplete)) is { } ask ? OfAsk(ask.ClosedHow, ask.ClosedAt ?? at) : null;
    }
}
