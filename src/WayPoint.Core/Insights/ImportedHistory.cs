using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <param name="Method">"imported 1".</param>
/// <param name="BroughtInAt">The newest of the sessions' own times.</param>
/// <param name="Sessions">Those counted here: not also recorded by wayPoint.</param>
/// <param name="Airports">Codes that only filings name.</param>
/// <param name="Rows">Newest first.</param>
public sealed record ImportedView(
    string Method, string Source, DateTimeOffset BroughtInAt, int Sessions, int AlsoRecorded, int WithRoute, int NoRoute,
    double OnlineMinutes, DateOnly? Since, int Airports, OnlineShare Online, IReadOnlyList<ImportedRow> Rows);
/// <summary>Recorded flights online by scenario or matched, and the imported sessions; of both together.</summary>
public sealed record OnlineShare(int Online, int Of);
/// <summary>No callsign and no id: neither is shown.</summary>
public sealed record ImportedRow(DateOnly Date, string? From, string? To, double OnlineMinutes);

/// <summary>An imported session that counts, with the local time it began.</summary>
public sealed record CountedSession(ImportedSession Imported, DateTime Local)
{
    public DateOnly Date => DateOnly.FromDateTime(Local);
    public double Minutes => (Imported.Session.End - Imported.Session.Start).TotalMinutes;
    public string? From => Imported.Session.From;
    public string? To => Imported.Session.To;
    public IEnumerable<string> Codes => new[] { From, To }.OfType<string>().Distinct();
}

/// <summary>
/// Which imported sessions are flights wayPoint recorded, worked out for each view: a flight recorded later, or a
/// removal, then needs no repair.
/// </summary>
public static class ImportedHistory
{
    public const string Method = "imported 1";

    /// <summary>The sessions no recorded flight stands for, oldest first.</summary>
    public static IReadOnlyList<CountedSession> Counted(
        IReadOnlyList<ImportedSession> imported, IReadOnlyList<BookRow> rows, TimeZoneInfo zone) => imported
        .Where(i => !rows.Any(r => Matches(i, r)))
        .OrderBy(i => i.Session.Start)
        .Select(i => new CountedSession(i, TimeZoneInfo.ConvertTime(i.Session.Start, zone).DateTime))
        .ToList();

    /// <summary>
    /// They overlap by half of the flight or of the session (a reconnect in mid-flight), and the callsign or the whole
    /// route agrees, or nothing that can be compared differs.
    /// </summary>
    public static bool Matches(ImportedSession imported, BookRow row)
    {
        var (session, flight) = (imported.Session, row.Flight);
        var from = flight.OffBlocks ?? flight.FirstSampleAt;
        if ((flight.OnBlocks ?? flight.Landed) is not { } to || to <= from) return false;
        var overlap = (session.End < to ? session.End : to) - (session.Start > from ? session.Start : from);
        if (overlap <= TimeSpan.Zero || (overlap < (to - from) / 2 && overlap < (session.End - session.Start) / 2)) return false;

        var callsigns = new[] { flight.NetworkCallsign, flight.Callsign }
            .Select(c => c?.Trim()).Where(c => !string.IsNullOrEmpty(c)).ToList();
        var callsign = session.Callsign?.Trim();
        bool? sameCallsign = string.IsNullOrEmpty(callsign) || callsigns.Count == 0
            ? null : callsigns.Contains(callsign, StringComparer.OrdinalIgnoreCase);
        bool? sameFrom = session.From is null || flight.Departure is null ? null : session.From == flight.Departure;
        bool? sameTo = session.To is null || (flight.Destination is null && row.To is null)
            ? null : session.To == flight.Destination || session.To == row.To;
        if (sameCallsign == true || (sameFrom == true && sameTo == true)) return true;
        // Unclear is not matched.
        return sameCallsign != false && sameFrom != false && sameTo != false;
    }

    public static ImportedView? View(IReadOnlyList<ImportedSession> imported, IReadOnlyList<CountedSession> counted,
        IReadOnlyList<BookRow> rows, IReadOnlySet<string> recordedCodes)
    {
        if (imported.Count == 0) return null;
        var online = rows.Count(r => (r.Flight.Scenario is { } s && Setup.Tools.Online(s)) || imported.Any(i => Matches(i, r)));
        var routed = counted.Count(c => c.From is not null || c.To is not null);
        return new(Method, imported[0].Source, imported.Max(i => i.ImportedAt), counted.Count, imported.Count - counted.Count,
            routed, counted.Count - routed, counted.Sum(c => c.Minutes), counted.Count == 0 ? null : counted[0].Date,
            counted.SelectMany(c => c.Codes).Distinct().Count(code => !recordedCodes.Contains(code)),
            new(online + counted.Count, rows.Count + counted.Count),
            counted.Reverse().Select(c => new ImportedRow(c.Date, c.From, c.To, c.Minutes)).ToList());
    }
}
