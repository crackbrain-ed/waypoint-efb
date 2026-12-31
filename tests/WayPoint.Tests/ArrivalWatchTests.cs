using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Weather;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>A new ATIS of the destination, told between take-off and landing. All of it is invented.</summary>
public sealed class ArrivalWatchTests
{
    private const string Old = "LANDING RUNWAY 06R. QNH 1013.", New = "LANDING RUNWAY 24L. QNH 1009.";
    private const string Station = "XEXA_ATIS";
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(60);
    private readonly FlightAlerts _alerts = new();
    private readonly ArrivalWatch _watch;
    private int _t;

    public ArrivalWatchTests() => _watch = new(_alerts);

    private IReadOnlyList<FlightAlert> Alerts => _alerts.View(false) ?? [];

    /// <summary>One read of the list 15 seconds after the one before, with what the weather reads from the same words.</summary>
    private string? Look(string? letter, string? text, S? stage = S.Cruise, bool quiet = false, string? station = Station, string? icao = "XEXA", int after = 15)
    {
        _t += after;
        var found = new AtisFound(true, letter, null, text, At(_t));
        var arrival = AirportWeather.At(icao ?? "XEXA", found, null, null, null, null, At(_t));
        _watch.Look(icao, text is null ? null : station, found, arrival.Source == "atis" ? arrival.Report : null, stage, quiet, Fresh, At(_t));
        return Alerts.FirstOrDefault()?.Body;
    }

    [Fact]
    public void Another_runway_and_QNH_are_told_once_and_quietly()
    {
        Assert.Null(Look("B", Old));
        Assert.Null(Look("B", Old));
        Assert.Equal("Information C: runway 24L, was 06R. QNH 1009, was 1013.", Look("C", New));
        var told = Assert.Single(Alerts);
        Assert.Equal(($"arrival:XEXA:C:{At(_t).ToUnixTimeMilliseconds()}", ToastKind.ArrivalChanged, "Arrival changed · XEXA", false), (told.Id, told.Kind, told.Title, told.Loud));
        Look("C", New);
        Assert.Equal(told, Assert.Single(Alerts));
    }

    [Theory]
    [InlineData("LANDING RUNWAY 06R. QNH 1009.", "Information C: QNH 1009, was 1013.")]
    [InlineData("LANDING RUNWAY 24L. QNH 1013.", "Information C: runway 24L, was 06R.")]
    [InlineData("LANDING RUNWAY 24L AND 24R. QNH 1013.", "Information C: runways 24L and 24R, was 06R.")]
    [InlineData("LANDING RUNWAY 06R. QNH 998.", "Information C: QNH 998, was 1013.")]
    [InlineData(Old, null)]
    // One side has none: nothing of it.
    [InlineData("QNH 1009.", "Information C: QNH 1009, was 1013.")]
    [InlineData("LANDING RUNWAY 24L.", "Information C: runway 24L, was 06R.")]
    [InlineData("WIND CALM.", null)]
    [InlineData("", null)]
    public void Only_what_changed_and_was_read_on_both_sides_is_told(string next, string? body)
    {
        Look("B", Old);
        Assert.Equal(body, Look("C", next));
    }

    [Fact]
    public void The_same_runways_in_another_order_are_no_change()
    {
        Look("B", "LANDING RUNWAY 24L AND 24R.");
        Assert.Null(Look("C", "LANDING RUNWAY 24R AND 24L."));
    }

    [Fact]
    public void Inches_are_compared_with_inches()
    {
        Look("B", "ALTIMETER 3001.");
        Assert.Equal("Information C: QNH 29.92, was 30.01.", Look("C", "ALTIMETER 2992."));
        Assert.Equal("Information C: QNH 29.92, was 30.01.", Look("D", "ALTIMETER 2992."));
    }

    [Fact]
    public void Words_changed_under_the_same_letter_are_not_told()
    {
        Look("B", Old);
        Assert.Null(Look("B", New));
        // The runway is compared with the last one read, the QNH with the first one known.
        Assert.Equal("Information C: QNH 1009, was 1013.", Look("C", New));
    }

    [Theory]
    [InlineData("QNH 1013.", "QNH 1012.", null)]
    [InlineData("QNH 1013.", "QNH 1014.", null)]
    [InlineData("QNH 1013.", "QNH 1011.", "Information C: QNH 1011, was 1013.")]
    [InlineData("QNH 1013.", "QNH 1015.", "Information C: QNH 1015, was 1013.")]
    public void A_QNH_is_told_from_2_hPa_on(string was, string now, string? body)
    {
        Look("B", was);
        Assert.Equal(body, Look("C", now));
    }

    /// <summary>Every value an altimeter has: no rounding makes a step of 5 hundredths into 6, or of 6 into 5.</summary>
    [Fact]
    public void In_inches_a_QNH_is_told_from_6_hundredths_on()
    {
        static string Inches(int hundredths) => $"{hundredths / 100}.{hundredths % 100:00}";
        for (var value = 2810; value <= 3090; value++)
            foreach (var by in new[] { -6, -5, 5, 6 })
            {
                _t += 600;
                Look("B", $"ALTIMETER {value}.", S.TaxiOut);
                _alerts.Clear();
                Assert.Equal(Math.Abs(by) < 6 ? null : $"Information C: QNH {Inches(value + by)}, was {Inches(value)}.", Look("C", $"ALTIMETER {value + by}."));
            }
    }

    [Fact]
    public void A_slow_drift_is_told_when_it_is_a_step_from_what_was_told_last()
    {
        Look("B", "QNH 1013.");
        Assert.Null(Look("C", "QNH 1012."));
        Assert.Equal("Information D: QNH 1011, was 1013.", Look("D", "QNH 1011."));
        Assert.StartsWith("Information D: ", Look("E", "QNH 1010."), StringComparison.Ordinal);
        Assert.Equal("Information F: QNH 1009, was 1011.", Look("F", "QNH 1009."));
    }

    [Fact]
    public void A_drift_that_comes_back_is_not_told()
    {
        Look("B", "QNH 1013.");
        foreach (var (letter, qnh) in new[] { ("C", 1012), ("D", 1013), ("E", 1014), ("F", 1013), ("G", 1012) }) Assert.Null(Look(letter, $"QNH {qnh}."));
        Assert.Equal("Information H: QNH 1011, was 1013.", Look("H", "QNH 1011."));
    }

    [Fact]
    public void With_another_runway_a_QNH_that_is_a_little_different_is_said_and_not_called_changed()
    {
        Look("B", Old);
        Assert.Equal("Information C: runway 24L, was 06R. QNH 1012.", Look("C", "LANDING RUNWAY 24L. QNH 1012."));
        Assert.Equal("Information D: runway 06R, was 24L. QNH still 1012.", Look("D", "LANDING RUNWAY 06R. QNH 1012."));
        // Said is told: the next step is from there.
        Assert.StartsWith("Information D: ", Look("E", "LANDING RUNWAY 06R. QNH 1011."), StringComparison.Ordinal);
        Assert.Equal("Information F: runway still 06R. QNH 1010, was 1012.", Look("F", "LANDING RUNWAY 06R. QNH 1010."));
    }

    [Theory]
    [InlineData(S.Prepare)]
    [InlineData(S.TaxiOut)]
    public void Before_the_take_off_nothing_is_told_nor_made_up_for(S stage)
    {
        Look("B", Old, stage);
        Assert.Null(Look("C", New, stage));
        Assert.Null(Look("C", New, S.Climb));
        Assert.Equal("Information D: runway 06R, was 24L. QNH 1013, was 1009.", Look("D", Old, S.Climb));
    }

    [Fact]
    public void At_the_landing_it_goes_and_nothing_more_is_told()
    {
        Look("B", Old);
        Assert.NotNull(Look("C", New, S.Descent));
        Assert.NotNull(Look("C", New, S.Approach, quiet: true));
        Assert.Null(Look("C", New, S.TaxiIn, quiet: true));
        Assert.Null(Look("D", Old, S.TaxiIn));
        Assert.Null(Look("E", New, S.OnStand));
    }

    [Theory]
    [InlineData(S.Descent)]
    [InlineData(S.Approach)]
    public void On_the_way_down_a_critical_phase_leaves_it_to_the_page_at_once(S stage)
    {
        Look("B", Old, S.Descent);
        Assert.Equal("Information C: runway 24L, was 06R. QNH 1009, was 1013.", Look("C", New, stage, quiet: true));
        Assert.True(Assert.Single(_alerts.View(quiet: true)!).OnPage);
    }

    [Fact]
    public void In_a_critical_phase_it_waits_and_is_then_told_whole()
    {
        Look("B", Old, S.TaxiOut);
        Assert.Null(Look("C", "LANDING RUNWAY 24L. QNH 1013.", S.Climb, quiet: true));
        for (var i = 0; i < 6; i++) Assert.Null(Look("D", New, S.Climb, quiet: true));
        Assert.Equal("Information D: runway 24L, was 06R. QNH 1009, was 1013.", Look("D", New, S.Climb));
        Assert.Single(Alerts);
    }

    [Fact]
    public void There_is_one_alert_and_it_takes_over_what_still_holds_of_the_one_before()
    {
        Look("B", Old);
        Look("C", New);
        Assert.Equal("Information D: runway still 24L. QNH 1001, was 1009.", Look("D", "LANDING RUNWAY 24L. QNH 1001."));
        Assert.Single(Alerts);
        // The runway can't be read here: nothing is said of it.
        Assert.Equal("Information E: QNH 998, was 1001.", Look("E", "QNH 998."));
        Assert.Single(Alerts);
        Assert.Equal("Information F: runway 06R, was 24L. QNH still 998.", Look("F", "LANDING RUNWAY 06R. QNH 998."));
        Assert.Equal("Information G: runway 24L, was 06R. QNH 1000, was 998.", Look("G", "LANDING RUNWAY 24L. QNH 1000."));
        Assert.Equal("Information H: runway 06R, was 24L. QNH still 1000.", Look("H", "LANDING RUNWAY 06R. QNH 1000."));
        Assert.Equal("Information I: runway still 06R. QNH 1003, was 1000.", Look("I", "LANDING RUNWAY 06R. QNH 1003."));
        // Nothing changes: no alert of its own.
        Assert.StartsWith("Information I: ", Look("J", "LANDING RUNWAY 06R. QNH 1003."), StringComparison.Ordinal);
        Assert.Single(Alerts);
    }

    [Fact]
    public void A_letter_without_a_text_that_can_be_read_does_not_hide_the_change()
    {
        Look("B", Old);
        for (var i = 0; i < 8; i++) Assert.Null(Look("C", i % 2 == 0 ? "" : "WIND CALM"));
        Assert.Equal("Information C: runway 24L, was 06R. QNH 1009, was 1013.", Look("C", New));
    }

    [Fact]
    public void What_one_letter_leaves_out_is_compared_with_the_last_that_was_read()
    {
        Look("B", Old);
        Assert.Equal("Information C: QNH 1009, was 1013.", Look("C", "QNH 1009."));
        // The runway comes with the next read of the same letter.
        Assert.Equal("Information C: runway 24L, was 06R. QNH still 1009.", Look("C", New));
        Assert.Single(Alerts);
        // For minutes it can't be read: it stays the last one that was.
        for (var i = 0; i < 12; i++) Look("D", "LANDING RUNWAY 24L AND RIGHT. QNH 1009.");
        Assert.Equal("Information E: runway 06R, was 24L. QNH still 1009.", Look("E", "LANDING RUNWAY 06R. QNH 1009."));
        Assert.Single(Alerts);
    }

    [Fact]
    public void A_runway_first_read_without_its_side_is_replaced_by_the_whole_one()
    {
        Look("B", "LANDING RUNWAY 24.");
        Assert.Null(Look("C", "LANDING RUNWAY 24L."));
        Assert.Equal("Information D: runway 06R, was 24L.", Look("D", "LANDING RUNWAY 06R."));
    }

    [Theory]
    [InlineData("24", "24L", null)]
    [InlineData("24", "06L", "Information C: runway 06L, was 24.")]
    [InlineData("24 AND 27", "24L AND 09", "Information C: runways 24L and 09, was 24 and 27.")]
    [InlineData("24L", "24L AND 24R", "Information C: runways 24L and 24R, was 24L.")]
    [InlineData("06R", "06L AND 06R", "Information C: runways 06L and 06R, was 06R.")]
    [InlineData("24L AND 24R", "24L", "Information C: runway 24L, was 24L and 24R.")]
    [InlineData("24 AND 25L", "24L AND 25R", "Information C: runways 24L and 25R, was 24 and 25L.")]
    public void Only_a_side_that_was_added_is_no_change(string was, string now, string? body)
    {
        Look("B", $"LANDING RUNWAY {was}.");
        Assert.Equal(body, Look("C", $"LANDING RUNWAY {now}."));
    }

    /// <summary>Held back, as in a critical phase that begins with it, it was not shown: the next one still says what it was.</summary>
    [Fact]
    public void A_part_that_was_never_shown_keeps_what_it_was()
    {
        Hidden("B", Old);
        Hidden("C", "LANDING RUNWAY 24L. QNH 1013.");
        Assert.Null(_alerts.View(quiet: true));
        Hidden("D", New);
        Assert.Equal("Information D: runway 24L, was 06R. QNH 1009, was 1013.", Alerts[0].Body);
        Assert.Equal("Information E: runway still 24L. QNH 1007, was 1009.", Look("E", "LANDING RUNWAY 24L. QNH 1007."));
    }

    private void Hidden(string letter, string text, bool quiet = false, int after = 15)
    {
        _t += after;
        var found = new AtisFound(true, letter, null, text, At(_t));
        var arrival = AirportWeather.At("XEXA", found, null, null, null, null, At(_t));
        _watch.Look("XEXA", Station, found, arrival.Source == "atis" ? arrival.Report : null, S.Cruise, quiet, Fresh, At(_t));
    }

    /// <summary>Against a plain model: the last value of each part, and what the alert held says of it.</summary>
    [Fact]
    public void In_random_order_every_change_is_told_and_none_that_was_not()
    {
        var random = new Random(116);
        var changes = 0;
        for (var run = 0; run < 200; run++)
        {
            var alerts = new FlightAlerts();
            var watch = new ArrivalWatch(alerts);
            var last = new Dictionary<string, (string Value, char Letter)>();
            var told = new Dictionary<string, (string? Was, string Now, bool Shown)>();
            string? body = null;
            var letter = 'B';
            string[] runways = ["24L", "24L AND 24R", "06R", "06L AND 06R"];
            static string Named(string part, string value) => $"{part}{(value.Contains(" AND ", StringComparison.Ordinal) ? "s" : "")}";
            for (var step = 0; step < 40; step++)
            {
                var gap = random.Next(25) == 0;
                _t += gap ? 75 : 15;
                if (random.Next(3) == 0) letter = (char)('A' + random.Next(26));
                var quiet = random.Next(6) == 0;
                var read = new Dictionary<string, string>();
                if (random.Next(4) > 0) read["runway"] = runways[random.Next(runways.Length)];
                if (random.Next(4) > 0) read["QNH"] = $"{1009 + random.Next(5)}";
                var text = $"{(read.TryGetValue("runway", out var r) ? $"LANDING RUNWAY {r}." : "LANDING RUNWAY 24L AND RIGHT.")} {(read.TryGetValue("QNH", out var q) ? $"QNH {q}." : "")}";
                var found = new AtisFound(true, letter.ToString(), null, text, At(_t));
                watch.Look("XEXA", Station, found, WeatherReader.Read(text), S.Cruise, quiet, Fresh, At(_t));

                if (gap) last.Clear();
                var now = new Dictionary<string, (string? Was, string Now, bool Shown)>();
                if (read.TryGetValue("runway", out var runway) && (!last.TryGetValue("runway", out var ran) || !quiet || ran.Letter == letter))
                {
                    if (ran.Value is not null && ran.Letter != letter && ran.Value != runway) now["runway"] = (ran.Value, runway, false);
                    last["runway"] = (runway, letter);
                }
                if (read.TryGetValue("QNH", out var qnh) && !(last.TryGetValue("QNH", out var known) && quiet))
                {
                    var by = known.Value is null ? 0 : Math.Abs(int.Parse(qnh) - int.Parse(known.Value));
                    var turned = now.ContainsKey("runway");
                    if (by >= 2 && (turned || known.Letter != letter)) now["QNH"] = (known.Value, qnh, false);
                    else if (by > 0 && turned) now["QNH"] = (null, qnh, false);
                    last["QNH"] = (now.ContainsKey("QNH") || known.Value is null ? qnh : known.Value, letter);
                }
                if (now.Count > 0)
                {
                    changes++;
                    foreach (var (part, value) in read)
                        if (told.TryGetValue(part, out var before) && before.Now == value) now.TryAdd(part, before);
                    told = now;
                    body = $"Information {letter}: {string.Join(". ", new[] { "runway", "QNH" }.Where(told.ContainsKey).Select(p =>
                        told[p].Shown ? $"{Named(p, told[p].Now)} still {told[p].Now}" : $"{Named(p, told[p].Now)} {told[p].Now}{(told[p].Was is { } was ? $", was {was}" : "")}"))}.".Replace(" AND ", " and ", StringComparison.Ordinal);
                }
                if (random.Next(3) == 0) continue;
                Assert.Equal(body, alerts.View(false)?.Single().Body);
                foreach (var part in told.Keys.ToList()) told[part] = told[part] with { Shown = true };
            }
        }
        Assert.InRange(changes, 500, 8000);
    }

    [Theory]
    [InlineData("LANDING RUNWAY 24L, 24R, AND 25L.")]
    [InlineData("LANDING RUNWAY 24 LEFT.")]
    [InlineData("LANDING RUNWAY 24L AND RIGHT.")]
    [InlineData("LANDING RUNWAY 24\u200FL.")]
    [InlineData("LANDING RUNWAY 24\u200F.")]
    [InlineData("LANDING RUNWAY 24L/24R.")]
    [InlineData("LANDING RUNWAY 24L OR 25L.")]
    [InlineData("LANDING RUNWAY 24L - 25L.")]
    [InlineData("LANDING RUNWAY 24L RUNWAY 25L.")]
    [InlineData("LANDING RUNWAY 24L. RUNWAY TWO FIVE LEFT IN USE.")]
    [InlineData("LANDING RUNWAY 24L. ARRIVALS 25L.")]
    [InlineData("LANDING RUNWAY 24L AND TWO FIVE LEFT.")]
    // A side left out: 24 is the other end of 06.
    [InlineData("LANDING RUNWAY 24.")]
    [InlineData("LANDING RUNWAY 06.")]
    public void Runways_read_by_half_are_not_told(string half)
    {
        Look("B", Old);
        Assert.Null(Look("C", half + " QNH 1013."));
    }

    [Theory]
    [InlineData("LANDING RUNWAY 24L. DEPARTURE RUNWAY 25R. HOLD SHORT OF ALL RUNWAYS.")]
    [InlineData("LANDING RUNWAY 24L, WIND 250 DEGREES 8 KNOTS.")]
    [InlineData("RUNWAY IN USE 24L. TRANSITION LEVEL 70.")]
    [InlineData("LANDING RWY 24L 25008KT 9999.")]
    [InlineData("LANDING RUNWAY 24L. ILS RWY 24L.")]
    public void Runways_read_whole_among_other_words_are_told(string whole)
    {
        Look("B", Old);
        Assert.Equal("Information C: runway 24L, was 06R.", Look("C", whole));
    }

    [Theory]
    [InlineData("06L, 06R", "24L, 24R, 25L, 25R", "Information C: runways 24L, 24R, 25L and 25R, was 06L and 06R. QNH 1009, was 1013.")]
    [InlineData("06L, 06R, 07L, 07R", "24L, 24R, 25L, 25R", "Information C: runways 24L, 24R, 25L and 25R, was 4 runways. QNH 1009, was 1013.")]
    [InlineData("06L, 06R, 07L, 07R", "24L, 24R, 25L, 25R, 26L, 26R, 27L", "Information C: 7 runways, was 4 runways. QNH 1009, was 1013.")]
    public void Many_runways_are_counted_before_the_QNH_would_be_cut(string was, string now, string body)
    {
        Look("B", $"LANDING RUNWAYS {was}. QNH 1013.");
        Assert.Equal(body, Look("C", $"LANDING RUNWAYS {now}. QNH 1009."));
        Assert.InRange(body.Length, 1, ToastRules.BodyLength);
    }

    [Fact]
    public void After_a_gap_longer_than_the_list_is_fresh_it_starts_anew()
    {
        Look("B", Old);
        Assert.Null(Look("C", New, after: 61));
        // Off the list for a while, and too long.
        Look(null, null);
        Assert.NotNull(Look("D", Old));
        for (var i = 0; i < 4; i++) Look(null, null);
        Look("E", New);
        Assert.StartsWith("Information D: ", Assert.Single(Alerts).Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_destination_starts_anew_and_takes_the_alert_of_the_old_one_away()
    {
        Look("B", Old);
        Assert.NotNull(Look("C", New));
        Assert.Null(Look("D", Old, icao: "XEXB"));
        Assert.Null(Look("E", New, icao: null));
        Assert.Null(Look("F", Old));
    }

    [Theory]
    [InlineData("<b>")]
    [InlineData("<")]
    [InlineData("CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC")]
    [InlineData("C\n")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData(null)]
    public void Risk_1_a_letter_that_is_none_gives_no_alert(string? letter)
    {
        Look("B", Old);
        Assert.Null(Look(letter, New));
    }

    [Fact]
    public void Risk_1_the_words_of_an_ATIS_never_reach_the_alert()
    {
        const string words = " CONTROLLER XPERSON SAYS HELLO. <img src=x onerror=alert(1)> <b>CALL ME</b>. ";
        Look("B", words + Old + words);
        Assert.Equal("Information C: runway 24L, was 06R. QNH 1009, was 1013.", Look("C", words + New + words));
        Assert.Equal("Arrival changed · XEXA", Assert.Single(Alerts).Title);
        Assert.DoesNotContain("XPERSON", string.Join(' ', Alerts), StringComparison.Ordinal);
    }

    /// <summary>A digit of another script is one to the reader of the runways.</summary>
    [Fact]
    public void Risk_1_a_runway_or_an_airport_of_another_form_is_left_out()
    {
        Look("B", Old);
        Assert.Equal("Information C: QNH 1009, was 1013.", Look("C", "LANDING RUNWAY 2\u0664L. QNH 1009."));
        Look("D", Old, icao: "<b>X");
        Assert.Null(Look("E", New, icao: "<b>X"));
    }

    [Fact]
    public void Risk_2_runways_named_two_ways_are_not_told()
    {
        const string two = "LANDING RUNWAY 24L. LANDING RUNWAY 24R. QNH 1013.";
        Look("B", Old);
        Assert.Null(Look("C", two));
        // What was read before them is still there.
        Assert.Equal("Information D: runway 24L, was 06R.", Look("D", "LANDING RUNWAY 24L. QNH 1013."));
    }

    [Fact]
    public void Risk_2_a_QNH_in_another_unit_is_not_compared()
    {
        Look("B", "QNH 1013.");
        Assert.Null(Look("C", "ALTIMETER 2970."));
        Assert.Null(Look("D", "QNH 1013."));
    }

    [Fact]
    public void Risk_3_two_stations_that_alternate_tell_nothing()
    {
        for (var i = 0; i < 6; i++)
        {
            Assert.Null(Look("B", Old, station: "XEXA_A_ATIS"));
            Assert.Null(Look("C", New));
        }
    }
}
