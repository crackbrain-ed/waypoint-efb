using WayPoint.Core.Recording;

namespace WayPoint.Tests.Net;

/// <summary>At every moment one clear thing to do, or a wait that says on what and until when.</summary>
internal static class Rule4
{
    public static IEnumerable<Break> Breaks(Evening evening)
    {
        HashSet<string> told = [];
        foreach (var (_, m) in evening.Told())
            foreach (var b in At(evening, m))
                if (told.Add($"{m.Core} {b.Rule} {b.At} {b.Says}")) yield return b;
    }

    private static IEnumerable<Break> At(Evening evening, Moment m)
    {
        var state = m.State!;
        if (state is { Flight: null or { Closed: true }, Closing: null } && Waits.Looks(state) is null)
        {
            if (Missing(evening, m)) yield return new("4a", m.Step, "state", "Dispatch was pressed, and no flight is there");
            yield break;
        }
        var (asks, waits) = (Waits.Questions(state), Waits.All(state));
        // Each stage has its own: what is known of one hides nothing in another.
        var place = state.Flight?.Stages.LastOrDefault() is { } stage ? $"state {Rule8.Word(stage.Id)}" : "state";

        foreach (var q in asks)
        {
            if (!q.Says) yield return new("4a", m.Step, q.At, "it asks without a word of what is to be done");
            if (!q.Beside) yield return new("4e", m.Step, q.At, "there is no way on beside its main step");
        }
        foreach (var w in waits)
        {
            if (string.IsNullOrWhiteSpace(w.On)) yield return new("4c", m.Step, w.At, "it waits, and the state says not on what");
            if (!w.Until) yield return new("4d", m.Step, w.At, $"it waits on {(string.IsNullOrWhiteSpace(w.On) ? "something" : w.On)}, and the state says not until when");
            if (!w.Beside) yield return new("4e", m.Step, w.At, "it waits, and the pilot can't end it");
        }
        if (asks.Count == 0 && waits.Count == 0 && !Over(evening, m) && !UnderWay(evening, m.At)) yield return new("4a", m.Step, place, "nothing asks and nothing waits, and the evening is not over");
        if (asks.Count > 1 && asks.Count(q => q.First) + waits.Count(w => w is { Pilot: true, First: true }) is var first && first != 1)
            yield return new("4b", m.Step, place, $"{string.Join(" and ", asks.Select(a => a.At).Order(StringComparer.Ordinal))} ask at once, and the state names {(first == 0 ? "none" : "more than one")} as the first");
    }

    /// <summary>On its way, holding short too: nothing has to be asked then.</summary>
    private static bool UnderWay(Evening evening, DateTimeOffset at) => Rule11.Moving(evening, at) || (Rule11.Hears(evening, at) && evening.Reading(at)!.Sample.EnginesRunning.Any(e => e == true));

    private static bool Missing(Evening evening, Moment m) => evening.Dispatched(m.At) is { } begun && m.At - begun.At > TimeSpan.FromSeconds(2)
        && !evening.Ledger.Any(e => e.At >= begun.At && e.At <= m.At && Evening.Says(e, Words.EndFlight, Words.StopDispatch, Words.AnotherFlight, Words.OpenBookings))
        // Another wayPoint that runs beside it may have a flight of its own.
        && evening.Moments.Where(x => x.Core == (begun.Pressed ?? m.Core) && x.At >= begun.At && x.At <= m.At && x.State is not null).ToList() is var its
        // A look excuses it only while it stands.
        && !its.Any(x => x.State!.Flight is { Closed: false }) && (its is not [.., var last] || Waits.Looks(last.State!) is null);

    /// <summary>By the world and the pilot's words alone: ended by the pilot, or flown and parked, with nobody online and its report sent or not wanted.</summary>
    private static bool Over(Evening evening, Moment m)
    {
        var begun = evening.Dispatched(m.At);
        bool Said(params string[] words) => evening.Ledger.Any(e => e.At >= begun?.At && e.At <= m.At && Evening.Says(e, words));
        // The press alone ends nothing: the state has to follow it.
        if (Said(Words.EndFlight, Words.StopDispatch) && m.State!.Flight?.Status is not (FlightStatus.Open or FlightStatus.Interrupted)) return true;
        if (!Rule2.Ended(evening, begun?.At, m.At) || m.Connected is not null) return false;
        var start = m.State!.Flight?.Start;
        return Said(Words.NoReport) || (evening.Tracked(m.At) is null
            && !evening.Truth.Bookings.Any(b => evening.OpenAt(b, m.At) && (b.From, b.To) == (start?.From, start?.To) && !evening.Truth.Reports.Any(r => r.Booking == b.Number && r.At <= m.At)));
    }
}
