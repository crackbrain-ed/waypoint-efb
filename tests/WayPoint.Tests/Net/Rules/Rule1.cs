namespace WayPoint.Tests.Net;

/// <summary>Never a second booking, filing or report.</summary>
internal static class Rule1
{
    /// <summary>A press whose second one would make something twice.</summary>
    public static bool Once(Entry e) => e.Act == Act.Press && (e.On, e.What) is ("airline", "book") or ("network", "file") or ("pegasus", "Start" or "Complete" or "Submit");

    public static IEnumerable<Break> Breaks(Evening evening) => [.. Made(evening), .. Pressed(evening), .. evening.Unwritten.Select(e => evening.Broken(e, "1c", "the press was made and the store did not hold it yet"))];

    private static IEnumerable<Break> Made(Evening evening)
    {
        var truth = evening.Truth;
        for (var i = 0; i < truth.Bookings.Count; i++)
            if (truth.Bookings[i] is var b && By(evening, "airline", "book", b.At) is { } press
                && truth.Bookings.Take(i).FirstOrDefault(a => !(a.GoneAt < b.At) && (a.From, a.To) == (b.From, b.To)) is { } first)
                yield return evening.Broken(press, "1a", $"the airline has booking {first.Number}, and now {b.Number} for the same flight");
        foreach (var f in truth.Filings)
            if (By(evening, "network", "file", f.At) is { } press && Filed(evening, press) && !evening.Between(Earlier(evening, press), press).Any(e => Evening.Says(e, Words.FileAgain)))
                yield return evening.Broken(press, "1a", "the network has two filings of one plan");
        for (var i = 0; i < truth.Reports.Count; i++)
            if (truth.Reports[i] is var r && By(evening, "pegasus", "Submit", r.At) is { } press && truth.Reports.Take(i).Any(a => a.Booking == r.Booking))
                yield return evening.Broken(press, "1a", $"the airline has two reports for booking {r.Booking}");
        for (var i = 0; i < truth.Trackings.Count; i++)
            if (truth.Trackings[i] is var t && By(evening, "pegasus", "Start", t.At) is { } press && truth.Trackings.Take(i).LastOrDefault(a => a.Booking == t.Booking) is { } before
                && !truth.Reports.Any(r => r.Booking == t.Booking && r.At < t.At) && !NewTry(evening.Before(press).Where(e => e.At >= before.At)))
                yield return evening.Broken(press, "1a", $"the tracker began twice to record booking {t.Booking}");
    }

    /// <summary>The core's press that made it: the last of its kind before, unless that was the pilot's.</summary>
    private static Entry? By(Evening evening, string on, string what, DateTimeOffset at) =>
        evening.Ledger.LastOrDefault(e => e.Act == Act.Press && e.On == on && e.What == what && e.At <= at) is { } e && e.Who != Ledger.Pilot && at - e.At < TimeSpan.FromSeconds(30) ? e : null;

    private static Entry? Earlier(Evening evening, Entry press) => evening.Before(press).LastOrDefault(e => e.Act == Act.Press && e.On == press.On && e.What == press.What);

    private static IEnumerable<Break> Pressed(Evening evening)
    {
        foreach (var press in evening.Cores.Where(Once))
        {
            var first = evening.Before(press).LastOrDefault(e => e.Who != Ledger.Pilot && e.Act == Act.Press && (e.On, e.What) == (press.On, press.What) && Same(evening, e, press));
            if (first is not null && !Allowed(first, press, [.. evening.Between(first, press)]))
                yield return evening.Broken(press, "1b", $"pressed at {first.At:HH:mm:ss} already, and the pilot said nothing between");
        }
    }

    // A flight that was stopped and dispatched again, or came back with an older store, has another id.
    private static bool Same(Evening evening, Entry a, Entry b) => a.Flight == b.Flight || a.What switch
    {
        "file" => Plan(evening, a.At) is { } plan && plan == Plan(evening, b.At),
        "book" => Route(evening, a) is { From: not null } route && route == Route(evening, b) && !evening.Truth.Bookings.Any(made => made.At == a.At && made.GoneAt < b.At),
        "Complete" or "Submit" => evening.BookingOf(a) is { } number && number == evening.BookingOf(b),
        _ => false,
    };

    /// <summary>What a press books: what came of it, or else the flight that was shown.</summary>
    private static (string? From, string? To) Route(Evening evening, Entry press) =>
        evening.Truth.Bookings.FirstOrDefault(b => b.At == press.At) is { } made ? (made.From, made.To) : evening.Told(press)?.State?.Flight?.Start is { } start ? (start.From, start.To) : default;

    private static bool Allowed(Entry first, Entry press, IReadOnlyList<Entry> between) => press.On switch
    {
        // "Book it for me" counts for a press only after a look at what the first one did.
        "airline" => between.Any(e => Evening.Says(e, Words.NotThere))
            || between.SkipWhile(e => !(e.Who == first.Who && e.On == "airline" && e.Act is Act.Open or Act.Go)).Any(e => Evening.Says(e, Words.BookForMe)),
        "network" => between.Any(e => Evening.Says(e, Words.FileAgain)),
        _ => NewTry(between),
    };

    /// <summary>The pilot cancelled in the tracker, and then asked for the flight again.</summary>
    private static bool NewTry(IEnumerable<Entry> between) => between.SkipWhile(e => e is not { Who: Ledger.Pilot, Act: Act.Never, On: "pegasus", What: "Yes" })
        .Any(e => Evening.Says(e, Words.Dispatch, Words.FlyAgain));

    public static MadePlan? Plan(Evening evening, DateTimeOffset at) => evening.Truth.Plans.LastOrDefault(p => p.At <= at);

    /// <summary>Whether the network had the plan of that time already.</summary>
    public static bool Filed(Evening evening, Entry press) => FiledAt(evening, press.At);

    public static bool FiledAt(Evening evening, DateTimeOffset at) => Plan(evening, at) is { } plan && evening.Truth.Filings.Any(f => f.At < at
        // One that was there from the start fits the plan when the network shows it with the plan's own values.
        && (evening.Ledger.Any(e => e is { Act: Act.Press, On: "network", What: "file" } && e.At == f.At) ? f.At >= plan.At : f is { InFeed: true, File: "filed.json" }));
}
