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
        Assert.Equal(("arrival:XEXA:C", ToastKind.ArrivalChanged, "Arrival changed · XEXA", false), (told.Id, told.Kind, told.Title, told.Loud));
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
    public void Words_changed_under_the_same_letter_are_not_told_and_are_what_the_next_is_compared_with()
    {
        Look("B", Old);
        Assert.Null(Look("B", New));
        Assert.Null(Look("C", New));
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
    public void A_newer_one_takes_the_place_of_those_it_tells_all_of()
    {
        Look("B", Old);
        Look("C", New);
        Look("D", "LANDING RUNWAY 24L. QNH 1008.");
        // The runway is told by C alone.
        Assert.Equal(["arrival:XEXA:D", "arrival:XEXA:C"], Alerts.Select(a => a.Id));
        Look("E", "LANDING RUNWAY 24L. QNH 1007.");
        Assert.Equal(["arrival:XEXA:E", "arrival:XEXA:C"], Alerts.Select(a => a.Id));
        Look("F", Old);
        Assert.Equal("arrival:XEXA:F", Assert.Single(Alerts).Id);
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
        Assert.Equal("arrival:XEXA:D", Assert.Single(Alerts).Id);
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
        Assert.Null(Look("D", New.Replace("1009", "1013")));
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
