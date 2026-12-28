namespace WayPoint.Core.Insights;

/// <param name="Kind">good, try, or place: a fact that belongs to a goal and is no judgement.</param>
/// <param name="History">firstFlight, tonightOnly, lastFive, streak or allRecent; null for no history line.</param>
public sealed record NoteView(string Kind, string Topic, IReadOnlyDictionary<string, double> Values, string? History, int? Count, int? OfLast);

/// <summary>What an earlier flight on the type says, null where it can't be told.</summary>
/// <param name="InBand">False too for a landing that was firm or hard by its G.</param>
public sealed record HistoryEntry(bool? Stable1000, bool? StableBoth, bool? InBand);

/// <summary>At most one praise and one suggestion; neither is forced.</summary>
public static class CoachNotes
{
    /// <summary>Every note there is. A suggestion about the flaps is none of them.</summary>
    public static IReadOnlyList<string> Topics { get; } = ["goAround", "stableBoth", "inBand", "slowEarlier", "descentLate", "touchdownPlace"];

    /// <summary>
    /// What goes with a goal of the touchdown: where on the runway it was, so that a soft landing far down it is not all
    /// that is seen. It says whether that was before the threshold also where the feet are rounded to none. Null: the place can't
    /// be told.
    /// </summary>
    public static NoteView? Place(BookRow row) =>
        row.Flight.Metric(MetricKeys.LandingPoint) is { } raw && Usual.Value(row, Usual.Point, _ => true) is { } feet
            ? Note("place", "touchdownPlace", values: [("point", feet), ("before", raw < 0 ? 1 : 0), ("exact", row.Flight.Metric(MetricKeys.LandingExact) == 1 ? 1 : 0)]) : null;

    /// <param name="history">Earlier flights on the type, newest first, without tonight's.</param>
    /// <param name="muted">Topics that give no note; the next of the same kind is tried.</param>
    public static IReadOnlyList<NoteView> From(IReadOnlyList<Metric> metrics, IReadOnlyList<GateView> gates,
        IReadOnlyList<HistoryEntry> history, ScoreDraft draft, IReadOnlySet<string>? muted = null)
    {
        var values = metrics.ToDictionary(m => m.Key, m => m.Value);
        double? Value(string key) => values.GetValueOrDefault(key);
        var (high, low) = (gates.First(g => g.Feet == 1000), gates.First(g => g.Feet == 500));
        var notes = new List<NoteView>();
        bool Heard(string topic) => muted?.Contains(topic) != true;
        if (Good(Value, high, low, history, draft, Heard) is { } good) notes.Add(good);
        if (Try(Value, high, low, history, draft, Heard) is { } next) notes.Add(next);
        return notes;
    }

    private static NoteView Note(string kind, string topic, string? history = null, int? count = null, int? ofLast = null,
        params (string Key, double Value)[] values) =>
        new(kind, topic, values.ToDictionary(v => v.Key, v => v.Value), history, count, ofLast);

    private static NoteView? Good(Func<string, double?> value, GateView high, GateView low, IReadOnlyList<HistoryEntry> history, ScoreDraft draft,
        Func<string, bool> heard)
    {
        if (heard("goAround") && value(FlightMetrics.GoArounds) is > 0 and var around && high.Stable is { } stable)
            return Note("good", "goAround", values: [("goArounds", around), ("stable1000", stable ? 1 : 0)]);

        NoteView Streak(string topic, Func<HistoryEntry, bool?> of, params (string, double)[] values)
        {
            // A flight that can't be told ends a streak.
            var streak = 1 + history.Take(draft.LookBackFlights - 1).TakeWhile(h => of(h) == true).Count();
            var words = streak >= draft.LookBackFlights ? "allRecent" : streak >= draft.TrendFlights ? "streak" : null;
            return Note("good", topic, words, words is null ? null : streak, values: values);
        }

        if (heard("stableBoth") && high.Stable == true && low.Stable == true) return Streak("stableBoth", h => h.StableBoth);
        if (!heard("inBand") || value("landing.rate") is not { } rate || rate < draft.BandFromFpm || rate > draft.BandToFpm) return null;
        // The G comes first: a firm or hard landing gets no praise for its rate, and with a G the run in a row is the one by the G.
        return Touchdown.IsSoftOrGood(value("landing.g")) switch
        {
            false => null,
            true => Note("good", "inBand", values: ("rate", rate)),
            null => Streak("inBand", h => h.InBand, ("rate", rate)),
        };
    }

    private static NoteView? Try(Func<string, double?> value, GateView high, GateView low, IReadOnlyList<HistoryEntry> history, ScoreDraft draft,
        Func<string, bool> heard)
    {
        // What is said about 500 ft has to be so: the speed holding there, or still coming back. Where it can't be
        // told or it was rising, there is nothing to say.
        var steadyAt500 = low.Checks.First(c => c.Id == "speed").Ok == true;
        var saidAt500 = steadyAt500 || value("gate500.speedChange") < -draft.SpeedChangeKt;
        if (heard("slowEarlier") && saidAt500 && high.Stable == false && value("gate1000.speedChange") is { } change && change < -draft.SpeedChangeKt)
        {
            var steady = ("steady500", steadyAt500 ? 1d : 0);
            var recent = history.Take(draft.TrendFlights - 1).Select(h => h.Stable1000).Prepend(false).ToList();
            if (recent.Count < draft.TrendFlights || recent.Any(s => s is null))
                return Note("try", "slowEarlier", history.Count == 0 ? "firstFlight" : "tonightOnly", values: [steady]);
            var stable = recent.Count(s => s == true);
            // "0 of your last 5" would scold.
            return stable == 0 ? Note("try", "slowEarlier", values: [steady])
                : Note("try", "slowEarlier", "lastFive", stable, draft.TrendFlights, [steady]);
        }
        if (heard("descentLate") && value("flight.topOfDescent") is { } top && value("flight.topOfDescentPlan") is { } plan
            && Math.Floor(top - plan) >= draft.LateDescentMinutes)
            return Note("try", "descentLate", values: [("minutes", Math.Floor(top - plan))]);
        return null;
    }
}
