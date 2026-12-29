using WayPoint.Core.Outside;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests.Net;

/// <summary>Nothing outside is touched that the project's rules forbid.</summary>
internal static class Rule9
{
    private const string Plans = "/api/xml.fetcher.php", Feed = "/v3/vatsim-data.json";
    // A read waits for its turn and for the airline to make the plan. One long after its cause has none.
    private static readonly TimeSpan CauseCounts = TimeSpan.FromSeconds(30), FeedEvery = TimeSpan.FromSeconds(15);
    private static readonly IReadOnlyDictionary<string, string> Pages = new Dictionary<string, string> { ["airline"] = AirlineStand.Host, ["planner"] = "dispatch.simbrief.com", ["network"] = "my.vatsim.net" };

    /// <summary>"where what", as the plugins the program is built with declare it.</summary>
    public static IReadOnlySet<string> Declared { get; } = WayPoint.Plugins.BuiltIn.All.Select(p => p().Manifest).SelectMany(m => m.Capabilities.SelectMany(c => c switch
    {
        Capability.Book when m.Airline?.Books is not null => ["airline book"],
        Capability.Jumpseat when m.Airline?.Jumpseats is not null => ["airline jumpseat"],
        Capability.SwitchAirline when m.Airline?.SwitchScript is not null => ["airline switch"],
        Capability.MakePlan => ["planner plan"],
        Capability.File => ["network file"],
        Capability.Connect => ["client connect"],
        Capability.Disconnect => ["client disconnect"],
        Capability.WindowPress => m.Window!.Controls.SelectMany(o => o.For).Select(s => $"{m.Id} {s}"),
        _ => (IEnumerable<string>)[],
    })).ToHashSet();

    public static IEnumerable<Break> Breaks(Evening evening)
    {
        foreach (var e in evening.Cores)
            switch (e.Act)
            {
                case Act.Ask: foreach (var b in Asked(evening, e)) yield return b; break;
                case Act.Press:
                    if (!Declared.Contains($"{e.On} {e.What}")) yield return evening.Broken(e, "9c", "no plugin declares this press");
                    if (e is { On: "airline", What: "jumpseat" } && evening.Truth.Bookings.Any(b => evening.OpenAt(b, e.At))) yield return evening.Broken(e, "9d", "a jumpseat with a booking open");
                    if (e.On == "pegasus" && evening.Truth.Readings.LastOrDefault(r => r.At <= e.At) is { } r && Rule2.Up(r.Sample)) yield return evening.Broken(e, "9g", "the aircraft is in the air");
                    break;
                case Act.Never: yield return evening.Broken(e, "9d", "nobody but the pilot may press this"); break;
                case Act.Start:
                    if (evening.Before(e).LastOrDefault(w => Evening.Says(w, Words.Dispatch, Words.FlyAgain, Words.StartNow, Words.OpenTracker, Words.Resume, Words.StopDispatch, Words.EndFlight)) is not { } word
                        || word.What is Words.StopDispatch or Words.EndFlight) yield return evening.Broken(e, "9f", "started, and the pilot dispatched nothing");
                    break;
                case Act.Open or Act.Go: if (Loads(evening, e) is { } says) yield return evening.Broken(e with { What = "page" }, "9e", says); break;
            }
    }

    private static IEnumerable<Break> Asked(Evening evening, Entry e)
    {
        var (method, address) = (e.What.Split(' ')[0], e.What.Split(' ')[1]);
        var place = e with { What = address };
        if (method != "GET") yield return evening.Broken(place, "9a", $"{method} is not a read");
        if (OutsideLimits.Sites.Of(new Uri($"https://{address}")) is null) yield return evening.Broken(place, "9b", "no plugin declares this address");
        var before = evening.Before(e).LastOrDefault(b => b.Who == e.Who && b.Act == Act.Ask && b.What == e.What);
        if (address.EndsWith(Plans, StringComparison.Ordinal))
        {
            var cause = evening.Between(before, e).Any(w => w is { Who: Ledger.Pilot, On: Words.On } && e.At - w.At <= CauseCounts)
                || evening.Truth.Plans.Any(p => p.At <= e.At && !(p.At <= before?.At) && e.At - p.At <= CauseCounts);
            if (!cause) yield return evening.Broken(place, "9e", "the planner is read, and neither did the pilot press nor is there a new plan");
        }
        if (address.EndsWith(Feed, StringComparison.Ordinal))
        {
            if (e.At - before?.At < FeedEvery) yield return evening.Broken(place, "9e", "the feed is read again within 15 seconds");
            if (evening.Told(e) is not { State.Flight: not null } && evening.During(e.At, e.Who) is not { State.Flight: not null }) yield return evening.Broken(place, "9e", "the feed is read, and no flight is held");
        }
    }

    private static string? Loads(Evening evening, Entry e)
    {
        if (!Pages.TryGetValue(e.On, out var host) || OutsideLimits.Sites.OfPage(new Uri($"https://{host}"))?.Limit is not { } limit) return null;
        var before = evening.Before(e).Where(b => b.Who == e.Who && b.On == e.On && b.Act is Act.Open or Act.Go).ToList();
        if (before.Count > 0 && e.At - before[^1].At < limit.Gap) return $"two pages within {limit.Gap.TotalSeconds:0} s";
        if (before.Count(b => e.At - b.At < TimeSpan.FromHours(1)) >= limit.PerHour) return $"more than {limit.PerHour} pages in an hour";
        return before.Count(b => e.At - b.At < TimeSpan.FromDays(1)) >= limit.PerDay ? $"more than {limit.PerDay} pages in a day" : null;
    }
}
