using WayPoint.Core.Plans;

namespace WayPoint.Tests.Net;

/// <summary>Never closed or disconnected without the pilot's yes; never cancelled at all.</summary>
internal static class Rule3
{
    // A countdown the pilot could stop is told every second, so its last word before it ran out is this or less.
    private const int RanOut = 2;
    private static readonly TimeSpan Straight = TimeSpan.FromSeconds(3);

    public static IEnumerable<Break> Breaks(Evening evening)
    {
        foreach (var e in evening.Cores.Where(e => e.Act == Act.Never && (e.What.Contains("cancel", StringComparison.OrdinalIgnoreCase) || e is { On: "pegasus", What: "Yes" })))
            yield return evening.Broken(e, "3a", "wayPoint pressed what cancels");
        foreach (var e in evening.Cores.Where(e => e.Act == Act.Stop || Disconnects(e)))
        {
            var since = evening.Dispatched(e);
            string[] yes = Disconnects(e) ? [Words.Disconnect, Words.FlyOn] : [Words.CloseNow], no = Disconnects(e) ? [Words.StopDisconnect, Words.StayOff] : [Words.KeepOpen];
            var word = evening.Between(since, e).LastOrDefault(w => Evening.Says(w, [.. yes, .. no]))?.What;
            if (no.Contains(word)) yield return evening.Broken(e, "3c", $"the pilot said \"{word}\"");
            if (e.Act == Act.Stop && AtTheGate(evening, e.At)) yield return evening.Broken(e, "3d", "a dispatched flight has not left the blocks");
            if (!yes.Contains(word) && NotTheEnd(evening, e, since) is { } why) yield return evening.Broken(e, "3b", why);
        }
        foreach (var core in evening.Moments.GroupBy(m => m.Core))
        {
            var before = false;
            foreach (var m in core)
            {
                var counts = m.State?.Closing is { State: "countdown" } && AtTheGate(evening, m.At);
                if (counts && !before) yield return new("3d", m.Step, "closing", "it counts down, and a dispatched flight has not left the blocks");
                before = counts;
            }
        }
    }

    private static bool Disconnects(Entry e) => e is { Act: Act.Press, On: "client", What: "disconnect" };

    private static bool AtTheGate(Evening evening, DateTimeOffset at) => evening.Dispatched(at) is { } begun
        && !evening.Ledger.SkipWhile(e => e != begun).Any(e => e.At <= at && Evening.Says(e, Words.StopDispatch, Words.EndFlight))
        && !evening.Truth.Readings.Any(r => r.At > begun.At && r.At <= at && !Rule2.Nowhere(r.Sample) && Rule2.Moves(r.Sample));

    /// <summary>What is missing to a normal end; null where it is one.</summary>
    private static string? NotTheEnd(Evening evening, Entry e, Entry? since)
    {
        // The one answer holds the report, the disconnect and the closing. What it leaves is the countdown. A report the pilot sends in the tracker answers too.
        var answer = evening.Between(since, e).LastOrDefault(w => (Evening.Says(w, Words.SendAsItIs, Words.NoReport, Words.SentIt, Words.EndFlight) || w is { Who: Ledger.Pilot, Act: Act.Press, On: "pegasus", What: "Submit" }) && evening.Meant(w, e))?.What;
        if (evening.FlightOf(e) is not { } flight) return "no flight of wayPoint's ended";
        var next = evening.Next(e);
        // One whose store says nothing counts as an airline's: that asks for more.
        if (evening.Stored(flight)?.Start?.Plugins is not { Booked: false })
        {
            // The report has closed the tracker's recording, so the flight is judged up to it.
            var report = evening.Truth.Reports.LastOrDefault(r => r.Booking == evening.BookingOf(e) && r.At <= e.At && !(r.At < since?.At));
            if (answer is null && Rule2.Reasons(evening, since?.At, report?.At ?? e.At, next).FirstOrDefault().Says is { } reason) return $"the flight did not go as planned ({reason}), and the pilot was not asked";
            if (report is null && answer is not (Words.NoReport or Words.SentIt or Words.EndFlight)) return "the report is not sent";
        }
        else if (!Rule2.Ended(evening, since?.At, next < e.At ? next.Value : e.At)) return "the flight has not ended";
        return LedTo(evening, e, since) ? null : "no countdown led to it that the pilot could have stopped";
    }

    /// <summary>A countdown ran out, and this is what it was for: nothing else came between.</summary>
    private static bool LedTo(Evening evening, Entry e, Entry? since)
    {
        var moments = evening.Moments.Where(m => m.Core == e.Who && m.At <= e.At && !(m.At < since?.At)).ToList();
        var last = moments.FindLastIndex(m => Left(m, e) is not null);
        if (last < 0 || Left(moments[last], e) > RanOut) return false;
        if (Disconnects(e) && evening.Before(e).Any(b => b.Who == e.Who && Disconnects(b) && b.At >= moments[last].At)) return false;
        // One countdown is for all the programs, and each is waited for in its turn.
        var round = moments[last].State?.Closing?.Round;
        while (!Disconnects(e) && last + 1 < moments.Count && moments[last + 1].State?.Closing is { State: "closing" } c && c.Round == round) last++;
        return e.At - moments[last].At <= Straight;
    }

    private static int? Left(Moment m, Entry e) => !Disconnects(e) ? m.State?.Closing is { State: "countdown" } c ? c.SecondsLeft : null
        : m.State?.Flight?.Asks.FirstOrDefault(a => a.Id == AskIds.Shown(AskId.Disconnect))?.Countdown?.SecondsLeft;
}
