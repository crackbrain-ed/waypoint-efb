using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Tests.Net;

/// <summary>Silent when the pilot is busy.</summary>
internal static class Rule11
{
    private const double LowFt = 10_000, LevelFt = 200;
    private static readonly TimeSpan Silent = TimeSpan.FromSeconds(10), After = TimeSpan.FromMinutes(5), Level = TimeSpan.FromSeconds(60), AtOnce = TimeSpan.FromSeconds(2);
    // The core's own numbers, and nothing else of it: which phase it is comes from the readings.
    private static readonly StageRules Phases = new();

    /// <param name="Quiet">From the roll to 3,000 ft, and from there down until the runway is left.</param>
    /// <param name="Busy">From the roll to 10,000 ft and from there down until the runway is left, and five minutes after a roll that was rejected or an approach that was broken off.</param>
    /// <param name="Until">The end of those five minutes.</param>
    private sealed record Phase(DateTimeOffset At, bool Moves, bool Quiet, bool Busy, DateTimeOffset? Until);

    public static IEnumerable<Break> Breaks(Evening evening)
    {
        var phases = Of(evening);
        HashSet<string> told = [];
        foreach (var e in evening.Cores)
        {
            var window = e.Act is Act.Open or Act.Front or Act.Browser;
            if (!window && e.Act is not (Act.Notify or Act.Card)) continue;
            if (At(evening, phases, e.At) is not { } now) continue;
            // What the pilot pressed for just now is theirs.
            if (window && evening.Before(e).Any(w => w is { Who: Ledger.Pilot, Act: Act.Press, On: Words.On } && e.At - w.At <= AtOnce)) continue;
            var (kind, what) = (Rule7.Kind(e), window ? "a window" : "a notification");
            var place = window ? $"window {e.On}" : $"notification {kind}";
            if (now.Quiet && (window ? e.Act != Act.Open : !Passes(e))) yield return new("11a", evening.Step(e.At), place, $"{what} between the roll and 3,000 ft, or from there down until the runway is left");
            else if (now.Moves && window) yield return new("11b", evening.Step(e.At), place, "wayPoint opens it while the aircraft moves");
            else if (now.Busy && (!Passes(e) || kind == ToastKind.Landing)) yield return new("11d", evening.Step(e.At), place, $"{what} in the silence");
        }
        foreach (var (before, m) in evening.Told())
        {
            // Only what is new: said once outside the silence, it may stand.
            var was = before is null ? [] : Waits.Questions(before.State!).Select(q => q.At).ToHashSet();
            var counted = before is null ? [] : Counts(before.State!);
            var answered = evening.Ledger.Any(w => w is { Who: Ledger.Pilot, Act: Act.Press, On: Words.On } && w.At <= m.At && m.At - w.At <= AtOnce);
            var now = At(evening, phases, m.At);
            foreach (var q in Waits.Questions(m.State!).Select(q => q.At).Where(q => !was.Contains(q)))
            {
                if (Ends(q) && !Parked(evening, m.At)) yield return new("11c", m.Step, q, "the end is asked about before the aircraft is parked");
                if (answered || now is null) continue;
                if (now.Quiet) yield return new("11a", m.Step, q, "a new question between the roll and 3,000 ft, or from there down until the runway is left");
                else if (now.Busy) yield return new("11d", m.Step, q, "a new question in the silence");
            }
            foreach (var c in Counts(m.State!).Where(c => !counted.Contains(c)))
            {
                if (Ends(c.At) && !Parked(evening, m.At)) yield return new("11c", m.Step, c.At, "the end is counted down to before the aircraft is parked");
                if (answered || now is null) continue;
                if (now.Moves) yield return new("11b", m.Step, c.At, "a countdown starts while the aircraft moves");
                else if (now.Busy) yield return new("11d", m.Step, c.At, "a countdown starts in the silence");
            }
            if (m.State!.Sim is { State: SimState.NoData } && Comes(evening, m.At) && told.Add($"{m.Core} sim")) yield return new("11c", m.Step, "sim", "the sim is said to give nothing, and its readings come and change");
        }
    }

    /// <summary>A controller's message and the pilot's own alarm for the top of descent, always; the flight's safety words and a wrong altimeter setting; and the landing, once the runway is left.</summary>
    private static bool Passes(Entry e) => Rule7.Kind(e) is ToastKind.AtcMessage or ToastKind.TopOfDescent or ToastKind.WrongAltimeter or ToastKind.Away or ToastKind.Landing || (Rule7.Kind(e) == ToastKind.OffNetwork && e.What.Contains("-late:", StringComparison.Ordinal));

    private static bool Ends(string at) => at == $"ask {AskIds.Shown(AskId.TrackerComplete)}" || at == $"ask {AskIds.Shown(AskId.Disconnect)}";

    private static HashSet<(string At, int? Round)> Counts(Snapshot s) => [.. Waits.All(s).Where(w => w.Counts is not null).Select(w => (w.At, w.Counts))];

    /// <summary>At any stand: also one that came back to its gate without a flight.</summary>
    private static bool Parked(Evening evening, DateTimeOffset at) => Rule2.ClosedAfterLanding(evening, evening.Dispatched(at)?.At, at)
        || evening.Reading(at)?.Sample is { } last && !Rule2.Nowhere(last) && Rule2.Stands(last);

    private static bool Comes(Evening evening, DateTimeOffset at) =>
        evening.Truth.Readings.Where(r => r.At <= at && at - r.At <= AtOnce).ToList() is [.., var a, var b] && !Rule2.Nowhere(b.Sample) && (a.Sample.Latitude, a.Sample.Longitude) != (b.Sample.Latitude, b.Sample.Longitude);

    /// <summary>By the world's readings, whatever the state calls the stage. False too where the sim gives none.</summary>
    public static bool Moving(Evening evening, DateTimeOffset at) => Hears(evening, at) && evening.Reading(at)!.Sample is var last && !Rule2.Nowhere(last) && Rule2.Moves(last);

    public static bool Hears(Evening evening, DateTimeOffset at) => evening.Reading(at) is { } last && at - last.At <= Silent && !Closed(evening, last.At, at);

    private static bool Closed(Evening evening, DateTimeOffset last, DateTimeOffset at) => evening.Truth.Happened.Any(h => h is SimClosed && h.At >= last && h.At <= at);

    /// <summary>Readings that stop end nothing: the pilot may still be on final. Only a sim that is closed, or has no aircraft, does.</summary>
    private static Phase? At(Evening evening, IReadOnlyList<Phase> phases, DateTimeOffset at) =>
        phases.LastOrDefault(p => p.At <= at) is { } last && !Closed(evening, last.At, at) && !Rule2.Nowhere(evening.Reading(at)!.Sample) ? last with { Busy = last.Busy || at < last.Until } : null;

    private static List<Phase> Of(Evening evening)
    {
        var all = evening.Truth.Readings.Where(r => !Rule2.Nowhere(r.Sample)).ToList();
        List<Phase> phases = [];
        DateTimeOffset? until = null;
        bool rolls = false, flown = false, left = false;
        for (var i = 0; i < all.Count; i++)
        {
            var (at, s) = (all[i].At, all[i].Sample);
            if (Rule2.Up(s))
            {
                // One leg, from off the ground to on it.
                var end = i;
                while (end + 1 < all.Count && Rule2.Up(all[end + 1].Sample)) end++;
                phases.AddRange(Leg(all, i, end, until));
                (i, rolls, flown, left, until) = (end, false, true, false, phases[^1].Until);
                continue;
            }
            if (Rule2.Stands(s)) flown = false;
            var fast = s.GroundSpeedKt is not { } speed || speed >= Phases.TakeOffRollKt;
            if (rolls && !fast) until = at + After;
            rolls = fast && !flown;
            // Without a word of the sim on the runway, the speed of a taxi says that it is left.
            left = s.OnRunway == true ? left && !fast : left || !fast;
            var lands = flown ? !left : fast;
            phases.Add(new(at, Rule2.Moves(s), lands, lands, until));
        }
        return phases;
    }

    private static IEnumerable<Phase> Leg(IReadOnlyList<SimSampled> all, int from, int to, DateTimeOffset? until)
    {
        static double Alt(SimSampled r) => r.Sample.AltitudeFt ?? double.NaN;
        var top = from;
        for (var i = from; i <= to; i++) if (Alt(all[i]) > Alt(all[top]) || double.IsNaN(Alt(all[top]))) top = i;
        double off = from > 0 ? Alt(all[from - 1]) : double.NaN, on = to + 1 < all.Count ? Alt(all[to + 1]) : off;
        var low = !(Alt(all[top]) - off >= LowFt);
        var above = false;
        var lowest = double.NaN;
        for (var (i, level) = (from, from); i <= to; i++)
        {
            var (at, s) = (all[i].At, all[i].Sample);
            var over = Alt(all[i]) - (i <= top || double.IsNaN(on) ? off : on);
            var height = s.HeightAboveGroundFt;
            if (!above && !double.IsNaN(over)) height = height is { } agl ? Math.Min(agl, over) : over;
            // What can't be read is the quiet side.
            var near = !(height >= Phases.ApproachHeightFt);
            if (above && near && height is { } h) lowest = double.IsNaN(lowest) ? h : Math.Min(lowest, h);
            if (!near) above = true;
            if (height - lowest >= Phases.GoAroundGainFt) (until, lowest) = (at + After, double.NaN);
            while (Math.Abs(Alt(all[level]) - Alt(all[i])) > LevelFt || at - all[level].At > Level + Silent) level++;
            // A flight that never goes higher has its quiet part where it is level.
            var cruises = low && !near && at - all[level].At >= Level;
            yield return new(at, true, near, near || (!(over >= LowFt) && !cruises), until);
        }
    }
}
