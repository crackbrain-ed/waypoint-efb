using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What is told and kept of an airport is that airport's, whichever way the one flown to changes.</summary>
public sealed partial class GoingTests
{
    private void Sky(params string[] airports)
    {
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)true));
        _session.SkyRead(new(At(_t), airports.ToDictionary(a => a, a => $"{a} 100950Z 22012KT 9999 07/04 Q1001")), At(_t));
    }

    private string BriefNow => System.Text.Json.JsonSerializer.Serialize(Flight(_t).Brief);
    private BriefingRecord KeptNow => _store.LoadBriefing(_session.FlightId!)!;

    private RealWeatherRead Told(string airport) => new([new(airport, null, [new("main", At(0), At(0).AddHours(12), ["TS"], null)])], [], true, At(_t));

    /// <summary>In the descent with the booked airport's report in the box and in what is kept.</summary>
    private GoingAskView AskedWithReport(bool forecast)
    {
        var ask = AskedBack();
        if (forecast && _session.RealWeatherRequest(At(_t)) is { } due) _session.ApplyRealWeather(due, Told("XEXB"), At(_t));
        Sky("XEXB");
        Fly(0.1, 270, -300);
        foreach (var word in new[] { "tailwind", "09:50" }) Assert.Contains(word, BriefNow, StringComparison.OrdinalIgnoreCase);
        Assert.Equal((null, true), (KeptNow.Airport, KeptNow.Report is not null));
        return ask;
    }

    /// <summary>Without the forecast none was ever asked for, as with its source kept out.</summary>
    [Theory]
    [InlineData("undo", true)]
    [InlineData("undo", false)]
    [InlineData("flown on", false)]
    [InlineData("restart", false)]
    public void An_airport_without_a_report_gets_none_of_the_one_before(string back, bool forecast)
    {
        if (back == "restart") OnTheProgramsFile();
        var ask = AskedWithReport(forecast);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXA", ask.At));
        NothingOfTheOther();
        Fly(0.2, 270, -300);
        NothingOfTheOther();
        Assert.Equal(("XEXA", null, null, null), (KeptNow.Airport, KeptNow.Report, KeptNow.Storms, KeptNow.AtLanding));
        if (back == "restart")
        {
            var id = _session.FlightId!;
            Reopen();
            Connect(_t);
            Fly(0.2, 270);
            if (Flight(_t).Status == FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
            Fly(0.2, 270, -300);
            Assert.Equal("XEXA", Going!.Airport);
            Assert.Equal(("XEXA", null), (KeptNow.Airport, KeptNow.Report));
            return;
        }
        // Now the other way round: the departure has a report and the booked one has none.
        Sky("XEXA");
        Fly(0.1, 270, -300);
        Assert.Contains("09:50", BriefNow, StringComparison.Ordinal);
        Assert.Equal(("XEXA", true), (KeptNow.Airport, KeptNow.Report is not null));
        if (back == "undo") Assert.Equal(CommandResult.Ok, Press(GoingPress.Undo, "XEXA"));
        else Fly(4, 90, -100);
        Assert.Null(Going);
        NothingOfTheOther(ownOld: true);
        Fly(0.2, 90, -100);
        NothingOfTheOther(ownOld: true);
        Assert.Equal((null, null), (KeptNow.Airport, KeptNow.Report));

        // The booked airport's own last report is there again, as an old one: nothing is told from it.
        void NothingOfTheOther(bool ownOld = false)
        {
            var arrival = Flight(_t).Weather!.Arrival!;
            if (!ownOld) Assert.Null(arrival.Report);
            Assert.Equal((ownOld, ownOld ? "XEXB" : null), (arrival.Old, arrival.Text?[..4]));
            foreach (var word in new[] { "wind", "09:50" }) Assert.DoesNotContain(word, BriefNow, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Going_to_and_fro_asks_for_each_airport_once_also_while_an_answer_is_on_its_way()
    {
        Begin();
        UpTo(30000);
        List<string> asked = [];
        void Read()
        {
            if (_session.RealWeatherRequest(At(_t)) is not { } due) return;
            asked.AddRange(due.Airports);
            _session.ApplyRealWeather(due, Told(due.Airports[0]), At(_t));
        }
        Read();
        Press(GoingPress.Other, "XEXC");
        var late = _session.RealWeatherRequest(At(_t))!;
        Press(GoingPress.Undo, "XEXC");
        _session.ApplyRealWeather(late, Told("XEXC"), At(_t));
        for (var i = 0; i < 5; i++)
        {
            Press(GoingPress.Other, "XEXC");
            Read();
            Assert.NotNull(Flight(_t).Weather!.Arrival!.AtLanding);
            Press(GoingPress.Undo, "XEXC");
            Read();
        }
        Assert.Equal(["XEXB"], asked);
    }

    [Fact]
    public void Storms_kept_for_another_airport_are_told_with_its_name_and_never_as_the_booked_ones()
    {
        var kept = new BriefingRecord { Storms = new(At(0), At(9000)), Report = new("atis", At(0), null, false, null) };
        var words = new WordsView(null, null, null, null);
        Assert.Equal("No thunderstorms in the last ATIS.", FlightWords.Summary(words, true, kept, null)!.Lines.Single().Text);
        var other = FlightWords.Summary(words, true, kept with { Airport = "XEXC" }, null)!;
        Assert.Equal("XEXC: no thunderstorms in the last ATIS.", other.Lines.Single().Text);
        Assert.Equal("Thunderstorms at XEXC", other.Rows.Single().Name);
    }

    private static Station Centre(string callsign, double west, double east) =>
        new(callsign, "134.350", StationKind.Centre, "Example Control", null, [new Outline("X", [[[west, -36, east, -36, east, -34, west, -34]]])], callsign.Split('_')[0], []);

    [Fact]
    public void With_the_press_the_ATC_ahead_the_time_to_be_back_and_the_local_time_are_the_new_airports()
    {
        _change = p => Booked(p);
        Online();
        Run(_t, 10, t => Ground(10, true, lon: -25 + t * 1e-5));
        _t += 10;
        UpTo(35000);
        Fly(6, 90);
        Hear();
        Fly(0.6, 90);
        Assert.Equal(("XEXC_CTR XEXB_CTR", -120), (Next(), Flight(_t).Weather!.Arrival!.Zone));
        _plugin = Connected;
        Turn();
        Assert.Equal(CommandResult.Ok, _session.PressAway(_session.FlightId!, AwayPress.Leave, At(_t)));
        Turn();
        _plugin = Off;
        Fly(0.1, 90);
        Turn();
        var before = Flight(_t).Away!.BackBy!;
        Hear();
        // No second goes by between the press and the look.
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXC"));
        Assert.Equal(("XEXC_CTR", 180), (Next(), Flight(_t).Weather!.Arrival!.Zone));
        Assert.True(Flight(_t).Atc!.Next.Single().AtArrival);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXA"));
        Assert.Equal(("XEXA_CTR", -120), (Next(), Flight(_t).Weather!.Arrival!.Zone));
        Assert.InRange(Flight(_t).Away!.BackBy!.Nm, 1, before.Nm - 100);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Undo, "XEXA"));
        Assert.Equal(("XEXC_CTR XEXB_CTR", -120), (Next(), Flight(_t).Weather!.Arrival!.Zone));
        Assert.InRange(Flight(_t).Away!.BackBy!.Nm, before.Nm - 20, before.Nm + 20);

        void Hear() => _session.ApplyNetwork(_session.NetworkRequest()!, new(new NetworkRead<NetworkFeed>.Got(
            new(At(_t), [Pilot()], [], []) { Atc = [Centre("XEXA_CTR", -25.2, -24.8), Centre("XEXC_CTR", -16.2, -15.9), Centre("XEXB_CTR", -9, -7)], Areas = [] }, At(_t))), At(_t));
        string Next() => string.Join(' ', Flight(_t).Atc!.Next.Select(n => n.Callsign));
    }

    [Fact]
    public void Along_a_way_that_is_not_the_plans_no_wind_and_no_warning_of_the_plan_is_told()
    {
        Begin();
        UpTo(35000);
        Fly(5, 90);
        Read("XEXB");
        Assert.Equal(FlightStage.Cruise, At_(_t).Stage.Id);
        Assert.NotNull(Flight(_t).Sector);
        Assert.NotNull(Flight(_t).Warning);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXC"));
        Read("XEXC");
        Assert.Equal((null, null), (Flight(_t).Sector, Flight(_t).Warning));

        void Read(string airport) => _session.ApplyRealWeather(_session.RealWeatherRequest(At(_t))!, Told(airport) with
        {
            Warnings = [new("turbulence", 20000, 40000, At(0), At(0).AddHours(12), [(-36, -23), (-36, -12), (-34, -12), (-34, -23)])],
        }, At(_t));
    }

    /// <summary>After a go-around it is high again within the five minutes that stay quiet.</summary>
    [Fact]
    public void The_question_is_hidden_in_the_quiet_after_a_go_around_and_back_after_it()
    {
        AskedBack();
        Fly(4.7, 270, -5000);
        Assert.Equal(FlightStage.Approach, At_(_t).Stage.Id);
        Fly(2.2, 270, 6000);
        Assert.True(Flight(_t).Quiet && _feet > 12000);
        Assert.Null(Ask);
        Assert.NotNull(_session.OpenGoing);
        Fly(3.5, 270);
        Assert.False(Flight(_t).Quiet);
        Assert.NotNull(Ask);
    }

    [Fact]
    public void Low_a_question_from_an_old_screen_is_over_and_the_pilots_own_word_is_taken()
    {
        var ask = AskedBack();
        Fly(3.6, 270, -4000);
        Assert.Null(Ask);
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.Yes, "XEXA", ask.At));
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.No, "XEXA", ask.At));
        Assert.Null(Going);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Other, "XEXA"));
        Assert.Equal((GoingKind.Back, ask.At), (Going!.Kind, Going.SeenAt!.Value));
    }
}
