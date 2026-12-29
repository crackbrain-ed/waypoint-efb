using System.Text.Json;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;

namespace WayPoint.Tests.Net;

/// <summary>What exists is found first.</summary>
internal static class Rule6
{
    public static IEnumerable<Break> Breaks(Evening evening)
    {
        foreach (var e in evening.Cores.Where(e => e.Act == Act.Press))
        {
            if (Exists(evening, e) is { } what) yield return evening.Broken(e, "6a", $"{what} already");
            if (Unread(evening, e) is { } unread) yield return evening.Broken(e, "6c", unread);
        }
        foreach (var e in evening.Cores.Where(e => e.Act is Act.Open or Act.Browser))
            if (MakesA(e) is { } makes && evening.Told(e) is { State.Flight: { } flight } told && There(evening, makes, flight, told.At) is { } there && !there.Any(n => Names(flight, n)))
                yield return new("6b", evening.Step(e.At), $"page {makes}", $"it opens to make what exists: {string.Join(", ", there)}");
        foreach (var core in evening.Moments.GroupBy(m => m.Core)) foreach (var found in Told(evening, core)) yield return found;
    }

    private static string? Exists(Evening evening, Entry e)
    {
        var since = evening.Dispatched(e);
        var words = evening.Between(since, e).ToList();
        switch (e.On, e.What)
        {
            case ("airline", "book"):
                // Whatever its route: the tracker takes the oldest one.
                return evening.Truth.Bookings.FirstOrDefault(b => evening.OpenAt(b, e.At)) is { } held ? $"the airline has booking {held.Number}" : null;
            case ("planner", "plan"):
                if (words.Any(w => Evening.Says(w, Words.MakeAgain))) return null;
                return evening.Truth.Plans.LastOrDefault(p => p.At < e.At && (p.At >= since?.At || evening.Truth.Bookings.Any(b => evening.OpenAt(b, e.At) && Of(p, b)))) is { } plan ? $"the planner has plan {plan.RequestId}" : null;
            case ("network", "file"):
                return Rule1.Filed(evening, e) && !words.Any(w => Evening.Says(w, Words.FileAgain)) ? "the network has the filing" : null;
            case ("pegasus", "Start"):
                return evening.Tracked(e.At) is { } t ? $"the tracker records booking {t.Booking}" : null;
            default: return null;
        }
    }

    /// <summary>What was not looked at before a press, or could not be read.</summary>
    private static string? Unread(Evening evening, Entry e)
    {
        if (e is { On: "pegasus" }) return evening.During(e.At, e.Who)?.Unread.Contains("window pegasus") == true && Rule1.Once(e) ? "the window could not be read, and wayPoint pressed" : null;
        if (!Rule1.Once(e) && e is not { On: "planner", What: "plan" }) return null;
        var looks = evening.Between(evening.Dispatched(e), e).Where(l => l.Who == e.Who && l.On == e.On && l.Act is Act.Ask or Act.Open or Act.Go).ToLookup(l => l.Act == Act.Ask ? "call" : "page");
        // The network's own list tells what is filed; elsewhere a page is enough.
        foreach (var kind in e.On == "network" || looks["call"].Any() ? new[] { "call", "page" } : ["page"])
        {
            if (looks[kind].LastOrDefault() is not { } look) return $"no {kind} was read before the press";
            if (kind == "page")
            {
                var read = evening.Between(look, e).LastOrDefault(l => l.Who == e.Who && l.On == e.On && l.Act == Act.Read);
                if (read is null) return "no page was read before the press";
                if (read.What != Ledger.Page) return "the last page could not be read, and wayPoint pressed";
            }
            else if (evening.During(look.At, e.Who)?.Unread.Contains($"{kind} {e.On}") == true) return $"the last {kind} could not be read, and wayPoint pressed";
        }
        return null;
    }

    /// <summary>What a page is opened to make. The airline's own window is also where wayPoint looks, so that one says nothing.</summary>
    private static AskId? MakesA(Entry e) => e switch
    {
        { Act: Act.Browser } when Uri.TryCreate(e.What, UriKind.Absolute, out var to) => to.Host == AirlineStand.Host || to.Host.EndsWith("simbrief.com", StringComparison.Ordinal) ? AskId.MakePlan
            : to.Host.EndsWith("vatsim.net", StringComparison.Ordinal) ? AskId.SubmitFiling : null,
        { Act: Act.Open, On: "planner" } => AskId.MakePlan,
        _ => null,
    };

    private static IEnumerable<Break> Told(Evening evening, IEnumerable<Moment> moments)
    {
        HashSet<string> told = [];
        HashSet<(Entry, string)> named = [];
        foreach (var m in moments)
        {
            if (m.State?.Flight is not { } flight || evening.Dispatched(m.At) is not { } begun) continue;
            foreach (var id in new[] { AskId.MakePlan, AskId.SubmitFiling, AskId.TrackerStart })
                if (flight.Asks.FirstOrDefault(a => a.Id == AskIds.Shown(id)) is { } ask && Asks(ask) && !told.Contains($"{begun.At} {id}")
                    && There(evening, id, flight, m.At) is { } there && !there.Any(n => Names(flight, n)))
                {
                    told.Add($"{begun.At} {id}");
                    yield return new("6b", m.Step, $"ask {ask.Id}", $"the pilot is to make what exists: {string.Join(", ", there)}");
                }
            var open = evening.Truth.Bookings.Where(b => evening.OpenAt(b, m.At)).ToList();
            foreach (var b in open.Where(b => Names(flight, b.Number) || (flight.Plan is { } plan && (plan.From, plan.To) == (b.From, b.To)))) named.Add((begun, b.Number));
            var count = open.Count(b => named.Contains((begun, b.Number)));
            // Not before wayPoint had a look at the airline, or asks the pilot to book.
            var knows = flight.Asks.Any(a => a.Id == AskIds.Shown(AskId.MakePlan) && Asks(a)) || count > 0
                || evening.Ledger.Any(l => l.Who == m.Core && l.On == "airline" && l.Act is Act.Open or Act.Go && l.At >= begun.At && l.At < m.At);
            if (open.Count > 1 && count < open.Count && knows && told.Add($"{begun.At} bookings")) yield return new("6d", m.Step, "booking", $"the airline has {open.Count} bookings open, and the state names {count}");
        }
    }

    /// <summary>The ask waits for the pilot to do it. While wayPoint works, or says that it may be done, it asks for nothing.</summary>
    private static bool Asks(AskView ask) => ask is { ClosedAt: null, MayBeBooked: false, MayBeFiled: false, Countdown: null } && ask.Window != "working" && ask.Activity?.At is not ("bookingOpen" or "alreadyBooked" or "otherFiling");

    /// <summary>The numbers of what was there when the flight was dispatched, and still is; null where there was nothing.</summary>
    private static IReadOnlyList<string>? There(Evening evening, AskId makes, FlightView flight, DateTimeOffset at)
    {
        if (evening.Dispatched(at) is not { } begun) return null;
        switch (makes)
        {
            case AskId.MakePlan:
                List<string> all = [];
                foreach (var b in evening.Truth.Bookings.Where(b => evening.OpenAt(b, begun.At) && evening.OpenAt(b, at) && Fits(b, flight.Start?.From, flight.Start?.To)))
                    all.AddRange([b.Number, .. evening.Truth.Plans.Where(p => p.At < begun.At && Of(p, b)).Select(p => p.RequestId)]);
                return all.Count > 0 ? all : null;
            case AskId.SubmitFiling: return Rule1.FiledAt(evening, begun.At) && Rule1.FiledAt(evening, at) ? [Rule1.Plan(evening, at)!.RequestId] : null;
            default: return evening.Tracked(begun.At) is { } t && evening.Tracked(at) == t ? [t.Booking] : null;
        }
    }

    private static bool Names(FlightView flight, string number) => JsonSerializer.Serialize(flight.Asks, Snapshot.Json).Contains(number, StringComparison.Ordinal)
        || flight.Plan?.RequestId == number;

    private static bool Fits(Booking b, string? from, string? to) => (from is null or "" || from == b.From) && (to is null or "" || to == b.To);
    private static bool Of(MadePlan plan, Booking b) => plan.StaticId.EndsWith($"-{b.Number}", StringComparison.Ordinal) || plan.RequestId == b.Plan;
}
