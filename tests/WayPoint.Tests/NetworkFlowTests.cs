using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Weather;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class NetworkFlowTests
{
    private static readonly PlanSummary Plan = Plans.Read("matching.json").Plan;
    private static readonly MemberId Id = MemberId.Parse("9000001")!;
    private static readonly StartInfo Start = new(Tools.SimBriefVatsim, "XEXA", "XEXB", At(0));
    private static readonly Filing Attached = new("XAMPLE1", "XEXA", "XEXB", "XEXC", "25000", "XTWN", "XAAAB XAAAC XAAAD XAAAE", At(40));

    private readonly NetworkFlow _flow = new("flight", OnVatsim, "SimBrief");

    private static NetworkPilot Pilot(string callsign = "XAMPLE1", string? squawk = "4021", Filing? plan = null) =>
        new(Id.Value, callsign, "2000", squawk, plan);

    private void Feed(double at, NetworkPilot? pilot, double? stamp = null, params NetworkStation[] controllers) =>
        _flow.Apply(new(new NetworkRead<NetworkFeed>.Got(new(At(stamp ?? at), pilot is null ? [] : [pilot], controllers, []), At(at))),
            Id, Plan, At(at));

    private void Filings(double at, params Filing[] filings) =>
        _flow.Apply(new(Filings: new NetworkRead<FilingList>.Got(new(filings), At(at))), Id, Plan, At(at));

    private NetworkView View(double at, string? filingAsk = "open", bool closed = false) =>
        _flow.View(Plan, Start, filingAsk, false, closed, new(Plan.Callsign, Plan.AircraftIcao), At(at));

    [Fact]
    public void The_badge_is_unknown_until_a_fresh_feed_and_again_after_a_minute()
    {
        Assert.Equal("unknown", View(0).State);
        Feed(10, null);
        Assert.Equal(("notConnected", (string?)null), (View(10).State, View(10).Why));
        Feed(20, Pilot());
        Assert.Equal(("online", "XAMPLE1"), (View(80).State, View(80).Callsign));
        Assert.Equal(("unknown", (string?)null), (View(80.1).State, View(80.1).Callsign));
        Assert.Null(View(80.1).Departure.Online);
        Assert.Equal("unknown", View(20, closed: true).State);
    }

    [Fact]
    public void A_feed_whose_stamp_stands_still_ages_and_a_silent_one_says_why()
    {
        Feed(10, Pilot(), stamp: 10);
        Feed(60, Pilot(), stamp: 10);
        Assert.Equal("unknown", View(71).State);
        _flow.Apply(new(new NetworkRead<NetworkFeed>.NoAnswer(NoAnswerReason.Timeout)), Id, Plan, At(72));
        Assert.Equal("VATSIM didn't answer.", View(72).Why);
        // Only a network that was not reached has no connection.
        _flow.Apply(new(new NetworkRead<NetworkFeed>.NoAnswer(NoAnswerReason.BadAnswer)), Id, Plan, At(73));
        Assert.Equal("VATSIM's answer was not read.", View(73).Why);
        _flow.Apply(new(new NetworkRead<NetworkFeed>.NoAnswer(NoAnswerReason.Unreachable)), Id, Plan, At(74));
        Assert.Equal("No connection to VATSIM.", View(74).Why);
    }

    /// <summary>"gone" has no plan of the pilot's; "same" is that feed read twice, "old" one made five minutes before, "part" one with a list that is empty or not whole.</summary>
    [Theory]
    [InlineData("gone gone", true)]
    [InlineData("gone", false)]
    [InlineData("gone same same", false)]
    [InlineData("gone silent gone", false)]
    [InlineData("gone same gone", false)]
    [InlineData("gone part gone", false)]
    [InlineData("gone old gone", false)]
    [InlineData("old old old", false)]
    [InlineData("part part part", false)]
    [InlineData("unstamped unstamped", false)]
    [InlineData("silent silent silent", false)]
    [InlineData("gone online gone", false)]
    [InlineData("gone other gone", false)]
    [InlineData("gone gone silent", false)]
    public void A_plan_is_missing_only_after_two_fresh_feeds_in_a_row_without_it(string feeds, bool missing)
    {
        var (at, stamp) = (0, 0.0);
        foreach (var feed in feeds.Split(' '))
        {
            at += 20;
            stamp = feed switch { "same" => stamp, "old" => at - 300, _ => at };
            NetworkRead<NetworkFeed> read = feed == "silent" ? new NetworkRead<NetworkFeed>.NoAnswer(NoAnswerReason.Timeout)
                : new NetworkRead<NetworkFeed>.Got(new(feed == "unstamped" ? null : At(stamp), feed == "online" ? [Pilot()] : [], [],
                    feed == "other" ? [new(Id.Value, Attached with { Departure = "XEXB", Arrival = "XEXA" })] : []) { PlansWhole = feed != "part" }, At(at));
            _flow.Apply(new(read), Id, Plan, At(at));
        }
        Assert.Equal(missing, _flow.MissingAt is not null);
    }

    [Fact]
    public void Another_members_entry_is_not_the_pilot()
    {
        Feed(10, new("9000009", "XOTHER9", "2000", "1000", Attached));
        Assert.Equal("notConnected", View(10).State);
    }

    [Theory]
    [InlineData("4021", "4021")]
    [InlineData("0000", null)]
    [InlineData(null, null)]
    public void A_squawk_of_zeros_is_none(string? assigned, string? shown)
    {
        Feed(10, Pilot(squawk: assigned));
        Assert.Equal(shown, View(10).Squawk!.Assigned);
    }

    [Fact]
    public void The_logon_is_the_last_feeds_or_none()
    {
        Feed(10, Pilot() with { Since = At(5) });
        Assert.Equal(At(5), _flow.OwnSince);
        Feed(25, Pilot());
        Assert.Null(_flow.OwnSince);
    }

    [Fact]
    public void The_callsign_waits_until_connected_and_is_gone_when_connecting_was_passed_over()
    {
        Assert.Equal(("waiting", "once connected"), (_flow.CallsignCheck(Plan, false)!.State, _flow.CallsignCheck(Plan, false)!.Note));
        Assert.Null(_flow.CallsignCheck(Plan, true));
        Assert.Null(_flow.CallsignCheck(null, false));
    }

    [Fact]
    public void The_plans_callsign_is_free_taken_own_or_cannot_be_told()
    {
        void Pilots(double at, params NetworkPilot[] pilots) =>
            _flow.Apply(new(new NetworkRead<NetworkFeed>.Got(new(At(at), pilots, [], []), At(at))), Id, Plan, At(at));
        CallsignUse Use(double at) => _flow.Use("XAMPLE1", At(at));

        Assert.Equal(CallsignUse.CantTell, Use(0));
        Pilots(10, new NetworkPilot("9000009", "XOTHER9", null, null, null));
        Assert.Equal((CallsignUse.Free, CallsignUse.CantTell), (Use(10), _flow.Use(null, At(10))));
        Assert.Equal("waiting", _flow.CallsignCheck(Plan, false, At(10))!.State);
        Pilots(25, new NetworkPilot("9000009", "xample1", null, null, null));
        Assert.Equal(CallsignUse.Taken, Use(25));
        var check = _flow.CallsignCheck(Plan, false, At(25))!;
        Assert.Equal(("differs", "XAMPLE1 is already online, flown by someone else"), (check.State, check.Note));
        // The stored check says what it always said, and so does one that is too old.
        Assert.Equal("waiting", _flow.CallsignCheck(Plan, false)!.State);
        Assert.Null(_flow.CallsignCheck(Plan, true, At(25)));
        Assert.Equal((CallsignUse.CantTell, "waiting"), (Use(86), _flow.CallsignCheck(Plan, false, At(86))!.State));
        Pilots(90, new NetworkPilot("9000009", "XOTHER9", null, null, null));
        Assert.Equal(CallsignUse.Free, Use(90));
        Pilots(105, Pilot());
        Assert.Equal(CallsignUse.Own, Use(105));
    }

    [Fact]
    public void The_callsign_waits_again_when_a_fresh_feed_drops_the_pilot()
    {
        Feed(10, Pilot(plan: Attached));
        Assert.Equal("matches", _flow.CallsignCheck(Plan, false)!.State);
        Feed(20, null);
        Assert.Equal(("waiting", "once connected"), (_flow.CallsignCheck(Plan, false)!.State, _flow.CallsignCheck(Plan, false)!.Note));
        _flow.Apply(new(new NetworkRead<NetworkFeed>.NoAnswer(NoAnswerReason.Timeout)), Id, Plan, At(30));
        Assert.Equal("waiting", _flow.CallsignCheck(Plan, false)!.State);
    }

    [Fact]
    public void A_corrected_id_drops_what_the_old_one_gave()
    {
        var other = MemberId.Parse("9000002")!;
        Assert.False(_flow.Bind(other, false));
        _flow.Apply(new(new NetworkRead<NetworkFeed>.Got(new(At(10), [new(other.Value, "XOTHER9", "2000", "1000", Attached with { Callsign = "XOTHER9" })], [], []), At(10)),
            Filings: new NetworkRead<FilingList>.Got(new([Attached with { Callsign = "XOTHER9" }]), At(10))), other, Plan, At(10));
        Assert.Equal("XOTHER9", _flow.Filed!.Callsign);
        Assert.True(_flow.Bind(Id, false));
        Assert.Null(_flow.Filed);
        Assert.Empty(_flow.Records());
        Feed(20, null);
        Filings(21, Attached);
        Assert.Equal("XAMPLE1", _flow.Filed!.Callsign);
        Assert.False(_flow.Bind(Id, false));
    }

    [Fact]
    public void Binding_drops_only_a_known_id_replaced_by_another_known_one()
    {
        var other = MemberId.Parse("9000002")!;
        Feed(10, Pilot(plan: Attached));
        Assert.False(_flow.Bind(null, false));
        Assert.False(_flow.BoundTo(Id));
        Assert.NotEmpty(_flow.Records());
        Assert.False(_flow.Bind(Id, false));
        Assert.True(_flow.Bind(other, false));
        Assert.Empty(_flow.Records());
    }

    [Fact]
    public void A_finished_flight_is_never_rebound()
    {
        Assert.False(_flow.Bind(Id, false));
        Feed(10, Pilot(plan: Attached));
        Assert.False(_flow.Bind(MemberId.Parse("9000002")!, true));
        Assert.True(_flow.BoundTo(Id));
        Assert.NotEmpty(_flow.Records());
    }

    [Fact]
    public void The_callsign_matches_only_with_a_plan_attached()
    {
        Feed(10, Pilot());
        var check = _flow.CallsignCheck(Plan, false)!;
        Assert.Equal(("differs", "XAMPLE1 on VATSIM with no flight plan"), (check.State, check.Note));
        Feed(25, Pilot(plan: Attached));
        Assert.Equal("matches", _flow.CallsignCheck(Plan, false)!.State);
        // The plan of the flight before, flown with the same callsign.
        Feed(40, Pilot(plan: Attached with { Departure = "XEXB", Arrival = "XEXA" }));
        check = _flow.CallsignCheck(Plan, false)!;
        Assert.Equal(("differs", "departure filed XEXB, plan XEXA, destination filed XEXA, plan XEXB"), (check.State, check.Note));
        var again = new NetworkFlow("flight", OnVatsim, "SimBrief");
        again.Restore(_flow.Records());
        Assert.Equal(check, again.CallsignCheck(Plan, false));
        Feed(55, Pilot(plan: Attached with { Departure = null }));
        Assert.Equal("Not known: the departure can't be compared", _flow.CallsignCheck(Plan, false)!.Note);
    }

    /// <summary>A file written by 1.0.21 has no airports with the connection; one the network told none of says so.</summary>
    [Theory]
    [InlineData("""{"callsign":"XAMPLE1","planAttached":true}""", "matches")]
    [InlineData("""{"callsign":"XAMPLE1","planAttached":false}""", "differs")]
    [InlineData(null, "cantTell")]
    public void A_connection_kept_without_its_airports_is_not_judged_by_them(string? kept, string state)
    {
        Feed(10, Pilot(plan: Attached with { Departure = null, Arrival = null }));
        var row = Assert.Single(_flow.Records());
        for (var i = 0; i < 2; i++)
        {
            var again = new NetworkFlow("flight", OnVatsim, "SimBrief");
            again.Restore([row with { Detail = kept ?? row.Detail }]);
            Assert.Equal(state, again.CallsignCheck(Plan, false)!.State);
            // Kept and read back once more, it says the same.
            row = Assert.Single(again.Records());
            kept = null;
        }
    }

    [Fact]
    public void A_listed_filing_does_not_count_when_the_connected_plan_is_another()
    {
        var listed = Attached with { FiledAt = At(-3600), OffBlock = "1003" };
        Feed(10, Pilot(plan: listed with { Altitude = "27000", FiledAt = At(10) }));
        Filings(10, listed);
        Assert.Null(_flow.Filed);
        Feed(25, Pilot(plan: listed with { FiledAt = At(25) }));
        Assert.Equal(At(-3600), _flow.Filed?.FiledAt);
    }

    [Fact]
    public void A_prefile_of_an_old_feed_does_not_count()
    {
        void Prefile(double at, PlanSummary? plan) => _flow.Apply(new(new NetworkRead<NetworkFeed>.Got(
            new(At(at), [], [], [new(Id.Value, Attached with { FiledAt = At(-3600), OffBlock = "1003" })]), At(at))), Id, plan, At(at));
        Prefile(10, null);
        _flow.Apply(new(Filings: new NetworkRead<FilingList>.NoAnswer(NoAnswerReason.Timeout)), Id, Plan, At(610));
        Assert.Null(_flow.Filed);
        Prefile(620, Plan);
        Assert.Equal(At(-3600), _flow.Filed?.FiledAt);
    }

    [Fact]
    public void Another_callsign_differs_against_the_filed_one()
    {
        Filings(40, Attached);
        Feed(50, Pilot("XAMPLE2", plan: Attached with { Callsign = "XAMPLE2", FiledAt = At(45) }));
        var check = _flow.CallsignCheck(Plan, false)!;
        Assert.Equal(("differs", "XAMPLE2 on VATSIM, filed XAMPLE1"), (check.State, check.Note));
    }

    [Fact]
    public void A_plan_amended_while_connected_keeps_the_filed_callsign()
    {
        Filings(40, Attached);
        Feed(50, Pilot("XAMPLE2", plan: Attached with { Callsign = "XAMPLE2", Altitude = "24000", FiledAt = At(45) }));
        Assert.Equal(("24000", "XAMPLE1"), (_flow.Filed!.Altitude, _flow.Filed.Callsign));
        Assert.Equal("differs", _flow.CallsignCheck(Plan, false)!.State);
    }

    /// <summary>The connection tells when it was last seen, not when the plan was filed: hours later the time filed with would read as tomorrow's.</summary>
    [Fact]
    public void A_route_amended_on_the_connection_hours_later_stays_this_flights_filing()
    {
        var filed = Attached with { OffBlock = "1115" };
        Filings(40, filed);
        Feed(14400, Pilot(plan: filed with { Route = "XAAAB XAAAE", FiledAt = At(14400) }));
        Assert.Equal((At(40), "XAAAB XAAAE"), (_flow.FiledFor(Plan)?.FiledAt, _flow.FiledFor(Plan)?.Route));
        Assert.Equal("differs", _flow.FilingCheck(Plan, false)!.State);
        // Off the connection, the list still shows what was filed first.
        Feed(14460, null);
        Filings(14460, filed);
        Assert.Equal("XAAAB XAAAE", _flow.FiledFor(Plan)?.Route);
    }

    [Fact]
    public void An_amendment_changed_back_on_the_connection_is_taken_back()
    {
        Filings(40, Attached);
        Feed(60, Pilot(plan: Attached with { Route = "XAAAB XAAAE", FiledAt = At(60) }));
        Assert.Equal("differs", _flow.FilingCheck(Plan, false)!.State);
        Feed(80, Pilot(plan: Attached with { FiledAt = At(80) }));
        Assert.Equal(("matches", At(40)), (_flow.FilingCheck(Plan, false)!.State, _flow.FiledFor(Plan)!.FiledAt));
    }

    [Fact]
    public void What_one_place_leaves_out_of_a_filing_the_other_still_tells()
    {
        Filings(40, Attached with { Alternate = null, Route = null });
        Assert.Equal("cantTell", _flow.FilingCheck(Plan, false)!.State);
        Filings(60, Attached);
        Assert.Equal("matches", _flow.FilingCheck(Plan, false)!.State);
    }

    [Fact]
    public void Only_a_filing_made_after_the_plan_is_taken_and_a_refiling_of_the_same_keeps_its_time()
    {
        Filings(41, Attached with { FiledAt = Plan.MadeAt.AddMinutes(-20) });
        Assert.Null(_flow.Filed);
        Assert.Equal("waiting", _flow.FilingCheck(Plan, false)!.State);
        Assert.Null(_flow.FilingCheck(Plan, true));
        Assert.Null(_flow.FilingCheck(Plan, false, ownWord: true));

        Filings(50, Attached with { Altitude = "24000", FiledAt = At(35) }, Attached, Attached with { FiledAt = At(50) });
        Assert.Equal((At(40), "25000"), (_flow.Filed!.FiledAt!.Value, _flow.Filed.Altitude));
        Assert.Equal("matches", _flow.FilingCheck(Plan, false)!.State);

        // An older one read again never replaces it.
        Filings(60, Attached with { Altitude = "24000", FiledAt = At(35) });
        Assert.Equal("25000", _flow.Filed!.Altitude);
    }

    [Fact]
    public void The_plan_a_connected_pilot_carries_is_not_a_filing_by_itself()
    {
        // Its time is when the position was last updated, so an old plan would look newly filed.
        Feed(50, Pilot(plan: Attached with { FiledAt = At(50) }));
        Assert.Null(_flow.Filed);
    }

    [Fact]
    public void Check_again_is_pending_until_a_filing_read_answers()
    {
        _flow.CheckAgain();
        Feed(10, null);
        Assert.True(View(10).Filing.Reading);
        _flow.Apply(new(Filings: new NetworkRead<FilingList>.NoAnswer(NoAnswerReason.Refused)), Id, Plan, At(11));
        Assert.False(View(11).Filing.Reading);
    }

    [Fact]
    public void The_airports_say_their_atis_runway_and_who_is_online()
    {
        Feed(10, null, controllers: [new("XEXA_TWR", NetworkStationKind.Tower, "XEXA", "120.500"), new("XEXA_ATIS", NetworkStationKind.Atis, "XEXA", "127.000"),
            new("XEXA_X_CTR", NetworkStationKind.Centre, "XEXA", "128.000"), new("XEXB_APP", NetworkStationKind.Approach, "XEXB", "124.200")]);
        _flow.Apply(new(Atis: new NetworkRead<AtisList>.Got(new(
        [
            new("XEXA_ATIS", "XEXA", AtisFor.Both, "B", "RUNWAY IN USE 27."), new("XEXA_D_ATIS", "XEXA", AtisFor.Departure, "C", "DEPARTURE RUNWAY 16."),
        ]), At(10))), Id, Plan, At(10));

        var view = View(10);
        Assert.Equal(("online", "C"), (view.Departure.Atis.State, view.Departure.Atis.Letter));
        Assert.Equal((true, "16"), (view.Departure.SameAsPlan!.Value, view.Departure.PlannedRunway));
        Assert.Equal([new("XEXA Tower", "120.500"), new OnlineView("XEXA_X_CTR", "128.000")], view.Departure.Online!);
        Assert.Equal(("none", (bool?)null), (view.Arrival!.Atis.State, view.Arrival.SameAsPlan));
        Assert.Equal("cantTell", View(70.1).Departure.Atis.State);
        Assert.Equal(["16"], _flow.DepartureRunways("XEXA", At(10)));
        Assert.Empty(_flow.DepartureRunways("XEXB", At(10)));
        Assert.Empty(_flow.DepartureRunways("XEXA", At(70.1)));
        _flow.Apply(new(Atis: new NetworkRead<AtisList>.Got(new([new("XEXA_D_ATIS", "XEXA", AtisFor.Departure, "D", "DEPARTURE RUNWAY 34.")]), At(71))), Id, Plan, At(71));
        Assert.Equal(["34"], _flow.DepartureRunways("XEXA", At(71)));
    }

    [Fact]
    public void The_records_keep_callsign_and_times_never_the_id_and_are_taken_up_again()
    {
        Filings(40, Attached);
        Feed(100, Pilot(plan: Attached));
        Feed(200, null);

        var records = _flow.Records();
        Assert.Equal(["vatsimFiling", "vatsimConnected", "vatsimDisconnected"], records.Select(r => r.Kind));
        Assert.Equal([At(40), At(100), At(200)], records.Select(r => r.At));
        Assert.All(records, r => Assert.DoesNotContain(Id.Value, r.Detail));

        var again = new NetworkFlow("flight", OnVatsim, "SimBrief");
        again.Restore(records);
        Assert.Equal(_flow.Filed, again.Filed);
        Assert.Equal(records, again.Records());
        Assert.Equal("matches", again.CallsignCheck(Plan, false)!.State);
    }

    /// <summary>An alternate that is empty was filed as none; one that is null was not told. Both come back as they were.</summary>
    [Theory]
    [InlineData("", "differs", "alternate filed no alternate, plan XEXC")]
    [InlineData(null, "cantTell", "Not known: the alternate can't be compared")]
    public void A_filing_without_an_alternate_and_one_that_does_not_tell_it_are_two_things(string? alternate, string state, string note)
    {
        Filings(50, Attached with { Alternate = alternate });
        var again = new NetworkFlow("flight", OnVatsim, "SimBrief");
        again.Restore(_flow.Records());
        foreach (var flow in new[] { _flow, again })
        {
            var check = flow.FilingCheck(Plan, false)!;
            Assert.Equal((state, note, alternate), (check.State, check.Note, flow.Filed!.Alternate));
            // The pilot had said it is filed, with the network off: what it shows later is told all the same.
            Assert.Equal(check, flow.FilingCheck(Plan, false, ownWord: true));
        }
        Assert.Equal(_flow.Records(), again.Records());
        Assert.False(View(50).Filing.Same);
    }

    [Fact]
    public void A_stored_filing_of_1_0_12_without_an_alternate_still_says_that_it_has_none()
    {
        const string stored = """{"callsign":"XAMPLE1","departure":"XEXA","arrival":"XEXB","alternate":null,"level":"25000","aircraft":"XTWN","route":"XAAAB XAAAC XAAAD XAAAE"}""";
        _flow.Restore([new("vatsimFiling", At(40), "VATSIM", At(40), false, stored)]);
        Assert.Equal("alternate filed no alternate, plan XEXC", _flow.FilingCheck(Plan, false)!.Note);
        Assert.Equal("matches", _flow.FilingCheck(Plan with { Alternate = "" }, false)!.State);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", null)]
    public void Where_one_place_tells_that_there_is_no_alternate_the_others_silence_counts_for_nothing(string? first, string? then)
    {
        Filings(50, Attached with { Alternate = first });
        Filings(60, Attached with { Alternate = first }, Attached with { Alternate = then, FiledAt = At(55) });
        Assert.Equal(("", At(40)), (_flow.Filed!.Alternate, _flow.Filed.FiledAt));
        // Read again without it, what was told stays.
        Filings(70, Attached with { Alternate = null, FiledAt = At(65) });
        Assert.Equal(("", At(40)), (_flow.Filed!.Alternate, _flow.Filed.FiledAt));
    }

    [Fact]
    public void A_network_that_gives_no_atis_is_not_one_whose_list_can_t_be_read()
    {
        string Why(double at) => AirportWeather.At("XEXA", _flow.AtisText("XEXA", true, At(at)), null, null, null, null, At(at)).Why!;
        void Atis(double at, NetworkRead<AtisList> read) => _flow.Apply(new(Atis: read), Id, Plan, At(at));
        const string unread = "The ATIS list was not read. wayPoint has nothing to read the sim's weather with.";

        Assert.Equal(unread, Why(0));
        Atis(10, new NetworkRead<AtisList>.NoAnswer(NoAnswerReason.NotGiven));
        Assert.Equal("VATSIM gives no ATIS. wayPoint has nothing to read the sim's weather with.", Why(10));
        // A round that reads the feed alone says nothing of it.
        Feed(20, null);
        Assert.StartsWith("VATSIM gives no ATIS.", Why(20));
        foreach (var why in Enum.GetValues<NoAnswerReason>().Where(w => w != NoAnswerReason.NotGiven))
        {
            Atis(30, new NetworkRead<AtisList>.NoAnswer(why));
            Assert.Equal(unread, Why(30));
        }
        Atis(40, new NetworkRead<AtisList>.Got(new([]), At(40)));
        Assert.StartsWith("No ATIS online.", Why(40));
    }

    [Fact]
    public void A_connection_seen_this_run_is_not_undone_by_the_files_disconnect_time()
    {
        Feed(100, Pilot(plan: Attached));
        Feed(200, null);
        var records = _flow.Records();

        var again = new NetworkFlow("flight", OnVatsim, "SimBrief");
        again.Apply(new(new NetworkRead<NetworkFeed>.Got(new(At(300), [Pilot(plan: Attached)], [], []), At(300))), Id, Plan, At(300));
        again.Restore(records);
        again.Apply(new(new NetworkRead<NetworkFeed>.Got(new(At(400), [], [], []), At(400))), Id, Plan, At(400));

        Assert.DoesNotContain(again.Records(), r => r.Kind == "vatsimDisconnected" && r.At == At(200));
    }
}
