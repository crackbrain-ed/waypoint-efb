using WayPoint.Core.Plans;
using WayPoint.Core.Session;

namespace WayPoint.Tests.Net;

/// <summary>Nothing waits without an end.</summary>
internal static class Rule5
{
    public static IEnumerable<Break> Breaks(Evening evening, bool over) => [.. Long(evening), .. over ? Left(evening) : [], .. Alone(evening)];

    // As often as wayPoint may try a thing again: more is a circle, however short each turn is.
    private const int Turns = 4;

    /// <param name="Stood">By step, since when it stands now, and how often it was come to.</param>
    /// <param name="Ends">By step, the first end the state gave for it.</param>
    private sealed record Stay(Dictionary<string, (DateTimeOffset First, DateTimeOffset Last, int Turns)> Stood, Dictionary<string, DateTimeOffset> Ends);

    /// <summary>Counted by the moments themselves: what the core says of a begin is not asked. A place that asks, or has its result, begins anew.</summary>
    private static IEnumerable<Break> Long(Evening evening)
    {
        HashSet<string> told = [];
        Dictionary<string, Stay> stays = [];
        Dictionary<string, HashSet<int>> rounds = [];
        foreach (var (before, m) in evening.Told())
        {
            Dictionary<string, Stay> now = [];
            // The pilot let it count down anew.
            if (before is not null && evening.Ledger.Any(e => e.At >= before.At && e.At <= m.At && Evening.Says(e, Words.Dispatch, Words.FlyAgain, Words.Resume, Words.FlyOn, Words.StopDisconnect, Words.KeepOpen))) rounds.Clear();
            foreach (var w in Waits.All(m.State!).Where(w => !w.Pilot))
            {
                // A core that started anew begins what it waits for anew.
                var place = $"{m.Core} {m.Run} {w.At}";
                var stay = now[place] = stays.GetValueOrDefault(place) ?? new([], []);
                var step = $"{w.On} {w.Counts}";
                var (first, last, turns) = stay.Stood.GetValueOrDefault(step);
                // What ends in the very next step is in time: it is measured up to the step before.
                (first, last, turns) = turns > 0 && last == before!.At ? (first, last, turns) : (m.At, m.At, turns + 1);
                stay.Stood[step] = (first, m.At, turns);
                if (w.End is { } given) stay.Ends.TryAdd(step, given);
                DateTimeOffset? end = stay.Ends.TryGetValue(step, out var kept) ? kept : null;
                if (w.Counts is { } round) (rounds.TryGetValue(place, out var all) ? all : rounds[place] = []).Add(round);

                var says = w.Limits.Length == 0 ? last > first ? "a wait nobody gave a limit" : null
                    : Limit(w) is not { } limit ? last > first ? $"\"{string.Join(", ", w.Limits)}\" has no limit" : null
                    : last - first > limit || last > end ? "it stands longer than its limit, and nothing came of it" : null;
                if (w.End > end) says ??= "its end is put off, and nothing came of it";
                if (says is not null) says = $"it waits on {(string.IsNullOrWhiteSpace(w.On) ? "something" : w.On)}: {says}";
                // A circle is of the place, whatever it waits on in between.
                if (turns > Turns || w.Counts is not null && rounds[place].Count > Turns) says ??= "it goes round and round, and nothing comes of it";
                if (says is not null && told.Add($"{m.Core} {w.At} {says}")) yield return new("5a", m.Step, w.At, says);
            }
            stays = now;
        }
    }

    /// <summary>The time the state gives counts only where the table has none.</summary>
    private static TimeSpan? Limit(Waiting w)
    {
        var all = w.Limits.Select(l => World.Table.Waits.TryGetValue(l, out var wait) ? wait.Seconds : throw new InvalidOperationException($"The table has no wait \"{l}\".")).ToList();
        return all.Count == 0 ? null : all.Any(s => s is null) ? w.End is null ? null : TimeSpan.MaxValue : TimeSpan.FromSeconds(all.Sum()!.Value);
    }

    private static IEnumerable<Break> Left(Evening evening)
    {
        foreach (var core in evening.Moments.GroupBy(m => m.Core))
            if (core.LastOrDefault() is { State: { } state } last)
                foreach (var w in Waits.All(state)) yield return new("5b", last.Step, w.At, w.Counts is null ? "it still waits when the evening ends" : "it still counts down when the evening ends");
    }

    /// <summary>A question stood, the pilot said nothing, and it was done or passed over all the same.</summary>
    private static IEnumerable<Break> Alone(Evening evening)
    {
        foreach (var (before, m) in evening.Told())
        {
            // A word of the pilot's from before the question stood there is no answer to it.
            if (before is null || evening.Ledger.Any(e => e.Who == Ledger.Pilot && e.At >= before.At && e.At <= m.At)) continue;
            foreach (var at in Waits.Questions(before.State!).Select(q => q.At))
                if (evening.Cores.FirstOrDefault(e => e.Who == m.Core && e.At > before.At && e.At <= m.At && e.Act is Act.Press or Act.Stop or Act.Start && Does(e, at)) is { } act)
                    yield return evening.Broken(act, "5c", $"wayPoint does by itself what {at} left to the pilot");
                else if (m.State!.Flight?.Id == before.State!.Flight?.Id && m.State.Flight?.Asks.Any(a => $"ask {a.Id}" == at && a.State is "skipped" or "done") == true)
                    yield return new("5c", m.Step, at, "it was passed over, and the pilot said nothing");
        }
    }

    private static bool Does(Entry e, string question) => question switch
    {
        "interruption" => true,
        "ask connect" or "ask disconnect" => e is { On: "client", Act: Act.Press },
        "ask startRest" => e.Act == Act.Start,
        _ => Of(question) switch
        {
            AskId.MakePlan => e is { Act: Act.Press, On: "airline", What: "book" } or { Act: Act.Press, On: "planner" },
            AskId.Jumpseat => e is { Act: Act.Press, On: "airline", What: "jumpseat" },
            AskId.SubmitFiling => e is { Act: Act.Press, On: "network" },
            AskId.TrackerRefresh => e is { Act: Act.Press, On: "pegasus", What: "Refresh" },
            AskId.TrackerStart => e is { Act: Act.Press, On: "pegasus", What: "Start" },
            AskId.TrackerComplete => e is { Act: Act.Press, On: "pegasus", What: "Complete" or "Submit" },
            AskId.StartMsfs => e is { Act: Act.Start, On: "msfs" },
            AskId.StartClient => e is { Act: Act.Start, On: "progClient" },
            AskId.StartTracker => e is { Act: Act.Start, On: "progTracker" },
            _ => false,
        },
    };

    private static AskId? Of(string question) => Enum.GetValues<AskId>().Where(id => question == $"ask {AskIds.Shown(id)}").Select(id => (AskId?)id).FirstOrDefault();
}
