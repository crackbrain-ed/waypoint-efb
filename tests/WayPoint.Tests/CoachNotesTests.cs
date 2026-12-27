using WayPoint.Core.Insights;

namespace WayPoint.Tests;

public class CoachNotesTests
{
    private static readonly HistoryEntry Good = new(true, true, true), Bad = new(false, false, false), Unknown = new(null, null, null);

    private static IReadOnlyList<NoteView> Notes(List<Metric> metrics, params HistoryEntry[] history) =>
        CoachNotes.From(metrics, FlightScores.Gates(metrics, ScoreDraft.Current), history, ScoreDraft.Current);

    private static List<Metric> Stable(params (string, double?)[] changes) => Made.Metrics([("gate1000.speedChange", -1), .. changes]);

    private static NoteView? Kind(IReadOnlyList<NoteView> notes, string kind) => notes.SingleOrDefault(n => n.Kind == kind);

    [Fact]
    public void A_muted_topic_gives_no_note_and_the_next_of_its_kind_is_tried()
    {
        var metrics = Made.Metrics(("flight.topOfDescent", 110));
        IReadOnlyList<string> Topics(params string[] muted) =>
            CoachNotes.From(metrics, FlightScores.Gates(metrics, ScoreDraft.Current), [], ScoreDraft.Current, muted.ToHashSet())
                .Select(n => n.Topic).ToList();
        Assert.Equal(["inBand", "slowEarlier"], Topics());
        Assert.Equal(["inBand", "descentLate"], Topics("slowEarlier"));
        Assert.Equal(["inBand"], Topics("slowEarlier", "descentLate"));
    }

    [Fact]
    public void Tonights_approach_that_was_fast_until_500_ft_gets_one_suggestion_and_one_praise()
    {
        var notes = Notes(Made.Metrics());
        Assert.Equal(["good", "try"], notes.Select(n => n.Kind));
        Assert.Equal(("inBand", 150d), (notes[0].Topic, notes[0].Values["rate"]));
        Assert.Equal(("slowEarlier", 1d, "firstFlight"), (notes[1].Topic, notes[1].Values["steady500"], notes[1].History));
        var later = Notes(Made.Metrics(("gate500.speedChange", -12)), Good);
        Assert.Equal((0d, "tonightOnly"), (Kind(later, "try")!.Values["steady500"], Kind(later, "try")!.History));
    }

    [Theory]
    // The 500 ft speed can't be told, or it was rising there.
    [InlineData("gate500.speedChange", null)]
    [InlineData("gate500.speedChange", 12d)]
    [InlineData("gate500.speedSpread", null)]
    [InlineData("gate500.speedSpread", 14d)]
    public void Nothing_untrue_is_said_about_the_speed_at_500_ft(string key, double? value)
    {
        // With the change at 500 ft told and small, only a speed check that holds says "fast until".
        var metrics = Made.Metrics((key, value));
        Assert.Null(Kind(Notes(metrics), "try"));
        // The next suggestion that fits still comes.
        Assert.Equal("descentLate", Kind(Notes(Made.Metrics((key, value), ("flight.topOfDescent", 110))), "try")!.Topic);
    }

    [Fact]
    public void A_go_around_comes_first_and_is_a_good_decision()
    {
        var note = Kind(Notes(Stable(("approach.goArounds", 1))), "good")!;
        Assert.Equal(("goAround", 1d, 1d), (note.Topic, note.Values["stable1000"], note.Values["goArounds"]));
        Assert.Equal(0, Kind(Notes(Made.Metrics(("approach.goArounds", 2))), "good")!.Values["stable1000"]);
        // Not told at 1,000 ft: the next note that fits.
        Assert.Equal("inBand", Kind(Notes(Made.Metrics(("approach.goArounds", 1), ("gate1000.sink", null))), "good")!.Topic);
    }

    [Fact]
    public void Stable_at_both_gates_beats_the_landing_band()
    {
        var note = Kind(Notes(Stable()), "good")!;
        Assert.Equal(("stableBoth", (string?)null), (note.Topic, note.History));
        Assert.Null(Kind(Notes(Stable()), "try"));
    }

    [Theory]
    [InlineData(3, null)]
    [InlineData(4, "streak")]
    [InlineData(9, "allRecent")]
    public void Trend_words_need_five_flights_with_tonights(int earlier, string? history)
    {
        var note = Kind(Notes(Stable(), Enumerable.Repeat(Good, earlier).ToArray()), "good")!;
        Assert.Equal(history, note.History);
        Assert.Equal(history is null ? null : earlier + 1, note.Count);
        var landing = Kind(Notes(Made.Metrics(("landing.g", null)), Enumerable.Repeat(Good, earlier).ToArray()), "good")!;
        Assert.Equal(("inBand", history), (landing.Topic, landing.History));
    }

    [Theory]
    [InlineData(1.05, true)]
    [InlineData(1.5, true)]
    [InlineData(1.51, false)]
    [InlineData(1.62, false)]
    [InlineData(2.4, false)]
    public void With_a_g_a_firm_or_hard_landing_is_not_praised_for_its_rate_and_no_band_run_is_told(double g, bool praised)
    {
        var note = Kind(Notes(Made.Metrics(("landing.g", g)), Enumerable.Repeat(Good, 9).ToArray()), "good");
        Assert.Equal(praised ? "inBand" : null, note?.Topic);
        Assert.Equal((null, null), (note?.History, note?.Count));
    }

    [Fact]
    public void A_flight_that_cant_be_told_ends_a_streak()
    {
        var note = Kind(Notes(Stable(), Good, Good, Unknown, Good, Good), "good")!;
        Assert.Null(note.History);
    }

    [Fact]
    public void The_history_line_needs_five_told_approaches_and_never_says_none()
    {
        var note = Kind(Notes(Made.Metrics(), Good, Good, Bad, Good), "try")!;
        Assert.Equal(("lastFive", (int?)3, (int?)5), (note.History, note.Count, note.OfLast));
        note = Kind(Notes(Made.Metrics(), Good, Unknown, Good, Good), "try")!;
        Assert.Equal(("tonightOnly", null), (note.History, note.Count));
        note = Kind(Notes(Made.Metrics(), Bad, Bad, Bad, Bad), "try")!;
        Assert.Null(note.History);
    }

    [Theory]
    [InlineData(102.9, null)]
    [InlineData(103, "descentLate")]
    public void A_late_top_of_descent_is_noted_from_three_whole_minutes(double top, string? topic)
    {
        var note = Kind(Notes(Stable(("flight.topOfDescent", top))), "try");
        Assert.Equal(topic, note?.Topic);
        if (note is not null) Assert.Equal(3, note.Values["minutes"]);
    }

    [Fact]
    public void The_speed_comes_before_the_descent_and_there_is_at_most_one_of_each()
    {
        var notes = Notes(Made.Metrics(("flight.topOfDescent", 110)));
        Assert.Equal(["inBand", "slowEarlier"], notes.Select(n => n.Topic));
    }

    [Fact]
    public void Nothing_to_say_gives_no_note_and_an_untold_phase_none()
    {
        Assert.Empty(Notes(Made.Metrics(("landing.rate", 500), ("gate1000.speedChange", 8))));
        var spoiled = Made.Metrics().Select(m => new Metric(m.Key, null, m.Unit, Confidence.CantTell, Reasons.Gap, m.Method, m.Sources)).ToList();
        Assert.Empty(Notes(spoiled));
    }

    [Fact]
    public void Risk_3_the_list_of_notes_is_closed_and_none_is_about_the_flaps()
    {
        Assert.Equal(["goAround", "stableBoth", "inBand", "slowEarlier", "descentLate", "touchdownPlace"], CoachNotes.Topics);
        HashSet<string> heard = [];
        var random = new Random(1164);
        for (var i = 0; i < 3000; i++)
        {
            double? Of(double from, double to) => random.Next(6) == 0 ? null : from + random.NextDouble() * (to - from);
            var metrics = Made.Metrics(("approach.goArounds", random.Next(3) / 2), ("gate1000.speedChange", Of(-20, 10)), ("gate500.speedChange", Of(-20, 10)),
                ("landing.rate", Of(50, 400)), ("landing.g", Of(1, 2)), ("flight.topOfDescent", Of(95, 115)));
            heard.UnionWith(Notes(metrics, Enumerable.Repeat(random.Next(2) == 0 ? Good : Bad, random.Next(10)).ToArray()).Select(n => n.Topic));
        }
        heard.Add(CoachNotes.Place(new(Books.Row(0).Flight with { Metrics = [Books.Told("landing.point", 1400)] }))!.Topic);
        // Each is given at some time, and no other.
        Assert.Equal(CoachNotes.Topics.Order(), heard.Order());
        Assert.DoesNotContain(CoachNotes.Topics, t => t.Contains("flap", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Fuel_is_in_no_note() =>
        Assert.Equal(Notes(Made.Metrics()).Select(n => n.Topic), Notes(Made.Metrics(("flight.fuelBurn", 1e6))).Select(n => n.Topic));
}
