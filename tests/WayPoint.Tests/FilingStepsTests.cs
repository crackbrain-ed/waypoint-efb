using System.Collections.Immutable;
using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Tests.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

public sealed class FilingStepsTests
{
    private static readonly Uri Start = new("https://my.vatsim.net/pilots/flightplan?raw=x");
    private static readonly DateTimeOffset T0 = DateTimeOffset.Parse("2026-01-10T10:00:00Z");
    private static readonly FilingText Text = new("XAMPLE1", "XTWN", "XEXA", "1003", "F250", "XAAAB DCT XAAAC", "XEXB", "XEXC");

    private readonly FilingSteps _steps = new(Start, Text, signInHosts: VatsimForm.SignInHosts);
    private DateTimeOffset _now = T0;

    private static Dictionary<string, string?> Values() => new()
    {
        ["callsign"] = "XAMPLE1", ["type"] = "XTWN", ["departure"] = "XEXA", ["destination"] = "XEXB",
        ["alternate"] = "XEXC", ["level"] = "F250", ["offBlock"] = "1003", ["route"] = "XAAAB DCT XAAAC",
    };

    private static FilingLook Page(Dictionary<string, string?>? fields = null, double origin = 1, int errors = 0, int buttons = 1,
        int usable = 1, bool signIn = false) => new(true, signIn, false, origin, errors, buttons, usable, (fields ?? Values()).ToImmutableDictionary());

    private int _expired;

    private FilingNext Look(FilingLook? look, double seconds = 0, Uri? address = null)
    {
        _now = _now.AddSeconds(seconds);
        return _steps.Look(look, address ?? Start, 7, _now, expired: _expired);
    }

    private FilingNext Settle(FilingLook? look, double seconds = 11)
    {
        Look(look);
        return Look(look, seconds);
    }

    [Fact]
    public void An_equal_settled_form_with_one_usable_button_is_pressed_but_not_before_three_seconds()
    {
        Assert.IsType<FilingNext.Nothing>(Look(Page()));
        Assert.IsType<FilingNext.Nothing>(Look(Page(), 2.5));
        var press = Assert.IsType<FilingNext.Press>(Look(Page(), 0.5));
        Assert.Equal((1d, 7), (press.Origin, press.Document));
        Assert.Equal(Values()!, press.Values!);
    }

    [Theory]
    [InlineData("callsign", "XAMPLE2", "callsign")]
    [InlineData("type", "XONE", "aircraft type")]
    [InlineData("departure", "XEXD", "departure")]
    [InlineData("destination", "XEXD", "destination")]
    [InlineData("alternate", "", "alternate")]
    [InlineData("level", "FL250", "level")]
    [InlineData("offBlock", "1004", "off block")]
    [InlineData("route", "XAAAC", "route")]
    public void Each_field_that_differs_stops_and_names_both(string field, string shown, string name)
    {
        var values = Values();
        values[field] = shown;
        Assert.IsType<FilingNext.Nothing>(Settle(Page(values)));
        Assert.Equal((FilingAt.Differs, name, shown), (_steps.Step.At, _steps.Step.Label, _steps.Step.Shown));
        Assert.NotEqual(shown, _steps.Step.Sent);
    }

    [Theory]
    [InlineData("25000", true)]
    [InlineData("F250", true)]
    [InlineData("2500", false)]
    [InlineData("35000", false)]
    public void The_forms_feet_are_the_plans_level(string shown, bool same)
    {
        var values = Values();
        values["level"] = shown;
        var next = Settle(Page(values), same ? 3 : 11);
        Assert.Equal(same, next is FilingNext.Press);
        Assert.Equal(same, _steps.Step.At != FilingAt.Differs);
    }

    [Fact]
    public void Spacing_and_case_are_ignored_and_no_alternate_wants_an_empty_field()
    {
        var values = Values();
        values["route"] = "  xaaab   dct\nXAAAC ";
        Assert.IsType<FilingNext.Press>(Settle(Page(values), 3));

        var none = new FilingSteps(Start, Text with { Alternate = null });
        values["alternate"] = "";
        none.Look(Page(values), Start, 1, T0);
        Assert.IsType<FilingNext.Press>(none.Look(Page(values), Start, 1, T0.AddSeconds(3)));
    }

    [Fact]
    public void A_missing_field_an_error_and_a_changed_page_stop()
    {
        var values = Values();
        values["route"] = null;
        Settle(Page(values));
        Assert.Equal((FilingAt.Missing, "route"), (_steps.Step.At, _steps.Step.Label));

        Assert.Equal(FilingAt.PageError, After(Page(errors: 1)));
        Assert.Equal(FilingAt.PageChanged, After(Page(new())));

        static FilingAt After(FilingLook look)
        {
            var steps = new FilingSteps(Start, Text);
            steps.Look(look, Start, 1, T0);
            steps.Look(look, Start, 1, T0.AddSeconds(11));
            return steps.Step.At;
        }
    }

    [Theory]
    [InlineData(0, 0, FilingAt.NoButton)]
    [InlineData(2, 2, FilingAt.NoButton)]
    [InlineData(1, 0, FilingAt.ButtonOff)]
    public void The_button_missing_twice_or_disabled_stops(int buttons, int usable, FilingAt at)
    {
        Assert.IsType<FilingNext.Nothing>(Settle(Page(buttons: buttons, usable: usable)));
        Assert.Equal(at, _steps.Step.At);
    }

    [Fact]
    public void After_a_stop_on_the_form_nothing_is_pressed_when_the_pilot_corrects_it_nor_on_a_form_opened_again()
    {
        var values = Values();
        values["level"] = "F350";
        Settle(Page(values));
        Assert.IsType<FilingNext.Nothing>(Settle(Page()));
        Assert.Equal(FilingAt.Differs, _steps.Step.At);
        // The pilot may have sent it, and an error opened the form again.
        Assert.IsType<FilingNext.Nothing>(Settle(Page(origin: 2)));
        Assert.Equal((FilingAt.Differs, false), (_steps.Step.At, _steps.MayPress));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_form_the_pilot_could_send_and_that_is_gone_is_never_followed_by_a_press(bool shown)
    {
        void At(FilingLook look, int seconds)
        {
            for (var i = 0; i < seconds; i++) _steps.Look(look, Start, 7, _now = _now.AddSeconds(1), shown);
        }
        At(Page(), 2);
        // An error page, and the form again.
        At(Page(new(), origin: 2, buttons: 0), 2);
        At(Page(origin: 3), 2);
        Assert.Equal(shown ? FilingAt.CantTell : FilingAt.Working, _steps.Step.At);
        var next = _steps.Look(Page(origin: 3), Start, 7, _now.AddSeconds(3), shown);
        Assert.Equal(!shown, next is FilingNext.Press);
    }

    [Fact]
    public void A_sign_in_page_that_failed_before_any_form_was_there_still_ends_in_the_press()
    {
        Look(Page(new(), signIn: true));
        Look(Page(new(), origin: 2, buttons: 0), 1);
        Assert.IsType<FilingNext.Press>(Settle(Page(origin: 3), 3));
    }

    [Fact]
    public void An_empty_form_after_the_sign_in_is_left_for_the_filled_one_which_is_pressed()
    {
        var empty = Values().ToDictionary(v => v.Key, _ => (string?)"");
        Look(Page(new(), signIn: true));
        Look(Page(empty, origin: 2));
        Assert.IsType<FilingNext.Reopen>(Look(Page(empty, origin: 2), 5));
        // Still there while the other one is on its way.
        Look(Page(empty, origin: 2), 1);
        Assert.IsType<FilingNext.Press>(Settle(Page(origin: 3), 3));
    }

    [Fact]
    public void Signed_out_then_in_goes_on_and_lost_values_reopen_the_link_once()
    {
        Look(Page(signIn: true));
        Assert.Equal(FilingAt.SignedOut, _steps.Step.At);
        var empty = Values().ToDictionary(v => v.Key, _ => (string?)"");
        Assert.IsType<FilingNext.Nothing>(Look(Page(empty)));
        Assert.IsType<FilingNext.Reopen>(Look(Page(empty), 5));
        Assert.Equal(FilingAt.Working, _steps.Step.At);
        Assert.IsType<FilingNext.Nothing>(Settle(Page(empty, origin: 2)));
        Assert.Equal(FilingAt.Differs, _steps.Step.At);
    }

    [Fact]
    public void The_sign_in_host_means_signed_out_and_a_robot_check_waits()
    {
        Look(Page(new()), address: new Uri("https://auth.vatsim.net/login"));
        Assert.Equal(FilingAt.SignedOut, _steps.Step.At);
        var robot = Page() with { Robot = true };
        var steps = new FilingSteps(Start, Text);
        steps.Look(robot, Start, 1, T0);
        steps.Look(robot, Start, 1, T0.AddSeconds(19));
        Assert.Equal(FilingAt.Working, steps.Step.At);
        steps.Look(robot, Start, 1, T0.AddSeconds(20));
        Assert.Equal(FilingAt.RobotCheck, steps.Step.At);
    }

    [Fact]
    public void A_page_that_does_not_answer_stops_after_a_minute()
    {
        Look(null);
        Look(null, 60);
        Assert.Equal(FilingAt.NoAnswer, _steps.Step.At);
    }

    /// <summary>The wait says that wayPoint says so here when the filing does not show: past its limit the same ask does.</summary>
    [Fact]
    public void B5_R1_A_filing_that_does_not_show_is_said_where_the_wait_promised_it()
    {
        var flow = new PlanFlow("f1", new(Tools.SimBriefVatsim, "XEXA", "XEXB", T0), [], plugins: Support.BuiltIns());
        flow.Read(Plans.Read("matching.json", SimBriefAddress.StaticId("f1")), T0.AddSeconds(40));
        string Line()
        {
            (flow.Filing, flow.FilingPressed) = (_steps.Step, true);
            return flow.Asks().Single(a => a.Id == "submitFiling").Line;
        }
        Settle(Page(), 3);
        _steps.PressMade(_now);
        Look(Page(), 179);
        Assert.Equal("Sent. If your plan doesn't show, wayPoint says so here.", Line());
        Look(Page(), 1);
        Assert.Equal("wayPoint doesn't know if the plan was filed. Look on myVATSIM first.", Line());
    }

    /// <summary>What wayPoint did, did not or may have done stands whole at every stop, and beside each is a button for what is left to do.</summary>
    [Fact]
    public void Every_stop_says_what_was_not_filed_and_offers_the_way_on()
    {
        const string form = "Look at the form", site = "Look at myVATSIM", myself = "File it myself", did = "wayPoint did not file: ", onForm = " File it on the form.", over = " Look over the form, then file it there.";
        static string Once(string field) => $" Correct the {field} on the form if it is wrong, then file it there.";
        const string unknown = "wayPoint doesn't know if the plan was filed. Look on myVATSIM first.", notRecorded = "wayPoint can't save the flight, so it did not press. File your plan on myVATSIM yourself.";
        var flow = new PlanFlow("f1", new(Tools.SimBriefVatsim, "XEXA", "XEXB", T0), [], plugins: Support.BuiltIns());
        flow.Read(Plans.Read("matching.json", SimBriefAddress.StaticId("f1")), T0.AddSeconds(40));
        (FilingStep Step, string Line, string? Open)[] stops =
        [
            (new(FilingAt.OtherFiling), "VATSIM already shows a plan of yours for these airports, so wayPoint filed nothing. To replace it with this flight's plan, file on the form.", form),
            (new(FilingAt.ChecksDiffer), did + "the plan's checks don't all pass. If it is the right plan, file it on the form.", form),
            (new(FilingAt.ChecksDiffer, "from", "XEXA", "XEXC"), did + "the plan has departure XEXA, the booking XEXC." + Once("departure"), form),
            (new(FilingAt.NoText), did + "the plan has no filing text it can read." + onForm, form),
            (new(FilingAt.TextDiffers, "level", "FL250", "FL240"), did + "the link has level FL240, the plan FL250." + Once("level"), form),
            (new(FilingAt.TextDiffers, "?level", "FL250", "FL240"), did + "it can't compare the level, FL240 in the link and FL250 in the plan." + Once("level"), form),
            (new(FilingAt.Unread), did + "VATSIM's data was not read." + onForm, form),
            (new(FilingAt.StillConnected, "XAMPLE2"), "You are still connected as XAMPLE2. Disconnect in vPilot: wayPoint files after that.", null),
            (new(FilingAt.Differs, "level", "FL250", "FL240"), did + "the form shows level FL240, not FL250." + Once("level"), form),
            (new(FilingAt.Missing, "level"), did + "it can't find the level on the page." + over, form),
            (new(FilingAt.PageError), did + "the page shows an error." + over, form),
            (new(FilingAt.NoButton), did + "it can't find the File Plan button." + onForm, form),
            (new(FilingAt.ButtonOff), did + "the File Plan button can't be pressed." + onForm, form),
            (new(FilingAt.PageChanged), did + "the page is not the form it knows." + over, form),
            (new(FilingAt.NoAnswer), did + "myVATSIM didn't answer." + onForm, form),
            (new(FilingAt.NoLongerFits), did + "the flight or its plan changed. Look on myVATSIM first. File your plan on the form only if none is there.", form),
            (new(FilingAt.Moved), did + "the aircraft moved, or wayPoint lost sight of it." + onForm, form),
            (new(FilingAt.Closed), did + "myVATSIM's page was closed." + onForm, form),
            (new(FilingAt.NotRecorded), notRecorded, site),
            (new(FilingAt.NoRuntime), "wayPoint can't open its own window on this PC. myVATSIM opens filled in from your plan. Press File Plan there.", myself),
            (new(FilingAt.CantTell), unknown, site),
        ];
        AskView Ask(FilingStep step, bool pressed)
        {
            (flow.Filing, flow.FilingPressed) = (step, pressed);
            return flow.Asks().Single(a => a.Id == "submitFiling");
        }
        foreach (var (step, line, open) in stops)
        {
            var ask = Ask(step, false);
            Assert.Equal((line, open, step.At == FilingAt.CantTell), (ask.Line, ask.Open, ask.MayBeFiled));
            // With the press used no stop tells the pilot to file.
            var after = Ask(step, true);
            Assert.Equal(step.At == FilingAt.NotRecorded ? (notRecorded, site, false) : (unknown, step.At == FilingAt.StillConnected ? null : site, true), (after.Line, after.Open, after.MayBeFiled));
        }
        var signIn = Ask(new(FilingAt.SignedOut), true);
        Assert.Equal(("You're signed out of VATSIM, and your plan may already be filed. Sign in, then look on myVATSIM before you file it.", "Sign in to VATSIM", true), (signIn.Line, signIn.Open, signIn.MayBeFiled));
        // The value that differs is named, and both sides where it is the plan or the booking.
        Assert.Equal("wayPoint doesn't know if your plan or your booking is right. Correct the departure on the form if it is wrong, then file it there.", Ask(new(FilingAt.ChecksDiffer, "from", "XEXA", "XEXC"), false).Differs!.Then);
        Assert.Equal("wayPoint doesn't know which is right. Correct the level on the form if it is wrong, then file it there.", Ask(new(FilingAt.Differs, "level", "FL250", "FL240"), false).Differs!.Then);
        Assert.Equal(Enum.GetValues<FilingAt>().Except([FilingAt.Checking, FilingAt.Working, FilingAt.Pressed, FilingAt.SignedOut, FilingAt.RobotCheck, FilingAt.Limited]).Order(), stops.Select(s => s.Step.At).Distinct().Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void No_proof_in_three_minutes_is_cant_tell_and_never_a_second_press(bool pageAnswers)
    {
        Settle(Page(), 3);
        _steps.PressMade(_now);
        var page = pageAnswers ? Page() : null;
        Assert.IsType<FilingNext.Nothing>(Look(page, 179));
        Assert.Equal(FilingAt.Pressed, _steps.Step.At);
        Assert.IsType<FilingNext.Nothing>(Look(page, 1));
        Assert.Equal(FilingAt.CantTell, _steps.Step.At);
        Assert.IsType<FilingNext.Nothing>(Settle(Page(origin: 9)));
    }

    [Fact]
    public void A_page_that_expired_after_the_press_is_opened_again_once_and_its_form_is_never_pressed()
    {
        Settle(Page(), 3);
        _steps.PressMade(_now);
        _expired = 1;
        Assert.IsType<FilingNext.Reopen>(Look(Page(new(), buttons: 0), 0.5));
        // Signed in, the filled form there: no question to sign in, and the network has its time to show the filing.
        Assert.IsType<FilingNext.Nothing>(Settle(Page(origin: 2)));
        Assert.Equal(FilingAt.Pressed, _steps.Step.At);
        _expired = 2;
        Assert.IsType<FilingNext.Nothing>(Look(Page(new(), origin: 3, buttons: 0), 0.5));
        Assert.Equal(FilingAt.CantTell, _steps.Step.At);
        Assert.IsType<FilingNext.Nothing>(Settle(Page(origin: 4)));
        Assert.Equal(FilingAt.CantTell, _steps.Step.At);
    }

    [Theory]
    [InlineData(1, "/pilots/flightplan", FilingAt.Pressed)]
    [InlineData(200, "/pilots/flightplan", FilingAt.CantTell)]
    [InlineData(1, "/", FilingAt.CantTell)]
    [InlineData(1, "/dashboard", FilingAt.CantTell)]
    public void A_sign_in_after_the_press_is_waited_for_until_it_is_done_and_ends_in_no_press(double seconds, string lands, FilingAt then)
    {
        Settle(Page(), 3);
        _steps.PressMade(_now);
        Look(Page(new(), signIn: true), 0.5);
        Assert.Equal(FilingAt.SignedOut, _steps.Step.At);
        Look(null, seconds);
        var (code, landed) = (new Uri("https://my.vatsim.net/two-factor-challenge"), new Uri(Start, lands));
        Look(Page(new(), origin: 2, buttons: 0), 0.5, code);
        Look(Page(new(), origin: 2, buttons: 0), 60, code);
        Assert.Equal(FilingAt.SignedOut, _steps.Step.At);
        var page = landed.AbsolutePath == Start.AbsolutePath ? Page(origin: 3) : Page(new(), origin: 3, buttons: 0);
        Look(page, 0.5, landed);
        Assert.IsType<FilingNext.Nothing>(Look(page, 5, landed));
        Assert.Equal(then, _steps.Step.At);
        Assert.IsType<FilingNext.Nothing>(Look(page, 1, landed));
        Assert.Equal(then, _steps.Step.At);
    }

    [Fact]
    public void A_refused_press_is_never_asked_again()
    {
        Settle(Page(), 3);
        _steps.Refused();
        Assert.False(_steps.Step.Works);
        Assert.IsType<FilingNext.Nothing>(Settle(Page(origin: 2)));
    }

    [Fact]
    public void The_button_being_there_means_signed_in_also_when_disabled()
    {
        Assert.Equal(SessionState.SignedIn, FilingSteps.Session(Page(new(), usable: 0), Start, Start));
        Assert.Equal(SessionState.SignedOut, FilingSteps.Session(Page(signIn: true), Start, Start));
        Assert.Null(FilingSteps.Session(Page(buttons: 0), Start, Start));
    }

    private static readonly FiledValues Filed = new(new Dictionary<string, string?>
    {
        ["equipment"] = "SDE2FGIRWY", ["transponder"] = "S", ["speed"] = "N0420", ["eet"] = "0035", ["endurance"] = null,
        ["pob"] = "120", ["remarks"] = "PBN/A1B1 RMK/INVENTED",
    });

    private static Dictionary<string, string?> WithMore(string? field = null, string? value = null)
    {
        var values = Values();
        foreach (var (name, _) in FilingFields.More) values[name] = Filed.Fields[name];
        // A page without an endurance field, and one value the plan does not carry: neither is demanded.
        values["endurance"] = "0400";
        values.Remove("pob");
        if (field is not null) values[field] = value;
        return values;
    }

    [Fact]
    public void The_further_fields_the_page_has_are_pressed_when_they_hold_the_plans_values()
    {
        var steps = new FilingSteps(Start, Text, filed: Filed);
        steps.Look(Page(WithMore()), Start, 7, T0);
        var press = Assert.IsType<FilingNext.Press>(steps.Look(Page(WithMore()), Start, 7, T0.AddSeconds(3)));
        Assert.Equal(("N0420", "PBN/A1B1 RMK/INVENTED"), (press.Values["speed"], press.Values["remarks"]));
        Assert.False(press.Values.ContainsKey("pob"));
    }

    [Theory]
    [InlineData("equipment", "Y", "equipment")]
    [InlineData("transponder", "C", "transponder")]
    [InlineData("speed", "N0100", "cruise speed")]
    [InlineData("eet", "2359", "time enroute")]
    [InlineData("remarks", "RMK/OTHER", "remarks")]
    public void A_further_field_that_differs_from_the_plan_stops(string field, string shown, string name)
    {
        var steps = new FilingSteps(Start, Text, filed: Filed);
        steps.Look(Page(WithMore(field, shown)), Start, 7, T0);
        Assert.IsType<FilingNext.Nothing>(steps.Look(Page(WithMore(field, shown)), Start, 7, T0.AddSeconds(11)));
        Assert.Equal((FilingAt.Differs, name, shown), (steps.Step.At, steps.Step.Label, steps.Step.Shown));
        Assert.Equal(Filed.Fields[field], steps.Step.Sent);
    }

    [Fact]
    public void Without_the_plans_values_the_further_fields_are_not_compared()
    {
        var steps = new FilingSteps(Start, Text);
        steps.Look(Page(WithMore("remarks", "RMK/OTHER")), Start, 7, T0);
        Assert.IsType<FilingNext.Press>(steps.Look(Page(WithMore("remarks", "RMK/OTHER")), Start, 7, T0.AddSeconds(3)));
    }
}
