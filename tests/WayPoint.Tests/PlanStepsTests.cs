using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Tests.Plugins;

namespace WayPoint.Tests;

public class PlanStepsTests
{
    private static readonly Uri Start = new("https://dispatch.simbrief.com/options/custom?orig=XEXA");
    private static readonly Uri Briefing = new("https://dispatch.simbrief.com/briefing/latest");
    private static readonly Uri SignIn = new("https://identity.api.navigraph.com/login");
    private static readonly PlanField[] Fields = [new("orig", "From", "XEXA", PlanningValue.From), new("dest", "To", "XEXB", PlanningValue.To)];

    private sealed class Run(bool pressed = false)
    {
        public readonly PlanSteps Steps = new(Start, Fields, pressed, "/briefing", [SignIn.Host]);
        public bool Shown = true;
        private DateTimeOffset _now = Support.T0;

        /// <summary>Looks once a second; the first thing that is to be done ends it.</summary>
        public (PlanNext Next, int After) For(int seconds, PageLook? look, Uri? address = null, int document = 1)
        {
            for (var t = 0; t < seconds; t++)
            {
                var next = Steps.Look(look, address ?? Start, document, _now, Shown);
                _now = _now.AddSeconds(1);
                if (next is not PlanNext.Nothing) return (next, t);
            }
            return (new PlanNext.Nothing(), seconds);
        }

        public void Pressed(bool clicked = true) => Steps.PressMade(_now, clicked);
        public MakingAt At => Steps.Step.At;
    }

    private static PageLook Look(string? orig = "XEXA", string? dest = "XEXB", int buttons = 1, double origin = 1, bool signIn = false, bool ready = true) =>
        new(ready, signIn, buttons, origin, new Dictionary<string, string?> { ["orig"] = orig, ["dest"] = dest });

    private static readonly PageLook NoFields = new(true, false, 0, 9, new Dictionary<string, string?> { ["orig"] = null, ["dest"] = null });

    [Fact]
    public void Equal_and_settled_is_pressed_after_3_s_and_the_briefing_finishes()
    {
        var run = new Run();
        var (next, after) = run.For(20, Look());
        var press = Assert.IsType<PlanNext.Press>(next);
        Assert.Equal((3, 1d, 1, "XEXB"), (after, press.Origin, press.Document, press.Values["dest"]));
        run.Pressed();
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look()).Next);
        Assert.Equal(MakingAt.Pressed, run.At);
        Assert.IsType<PlanNext.Finished>(run.For(5, Look(origin: 2), Briefing).Next);
    }

    [Fact]
    public void A_briefing_with_no_planning_page_before_it_does_not_finish() =>
        Assert.IsType<PlanNext.Nothing>(new Run().For(5, Look(), Briefing).Next);

    [Fact]
    public void A_reload_after_the_press_is_not_pressed_again()
    {
        var run = new Run();
        run.For(20, Look());
        run.Pressed();
        Assert.IsType<PlanNext.Nothing>(run.For(120, Look(origin: 2), document: 2).Next);
        Assert.Equal(MakingAt.NoAnswer, run.At);
    }

    /// <summary>The wait says what to do when no plan comes: past its limit the same ask says that none did, for a press of this run and one of before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void B5_R1_A_plan_that_does_not_come_is_said_where_it_was_waited_for(bool pressedBefore)
    {
        var run = new Run(pressedBefore);
        var flow = new PlanFlow("f1", new(Tools.SimBriefOffline, "XEXA", "XEXB", Support.T0), [], plugins: SimBriefPlugged.Quiet) { OpensWindow = true };
        flow.Press(Support.T0);
        string Line()
        {
            flow.Making = run.Steps.Step;
            return flow.Asks().Single(a => a.Id == "makePlan").Line;
        }
        if (!pressedBefore)
        {
            Assert.IsType<PlanNext.Press>(run.For(20, Look()).Next);
            run.Pressed();
        }
        run.For(5, Look());
        Assert.Equal("Waiting for SimBrief's plan. If none comes, press Generate Flight in SimBrief.", Line());
        run.For(120, Look());
        Assert.Equal("SimBrief didn't answer. If the plan is missing there, generate it, then press I've generated it. wayPoint does not press Generate Flight again for this Dispatch.", Line());
        // Switched off meanwhile, wayPoint has nothing more to say of the plan: the line promises nothing of its own.
        (run, flow.PlannerOff) = (new Run(pressed: true), true);
        Assert.Equal("Waiting for SimBrief's plan. If none comes, press Generate Flight in SimBrief.", Line());
    }

    [Fact]
    public void A_job_pressed_before_never_presses_and_says_so_after_10_s()
    {
        var run = new Run(pressed: true);
        Assert.IsType<PlanNext.Nothing>(run.For(8, Look()).Next);
        Assert.Equal(MakingAt.Pressed, run.At);
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look()).Next);
        Assert.Equal(MakingAt.NoAnswer, run.At);
    }

    [Fact]
    public void A_differing_field_is_said_after_10_s_and_that_document_is_never_pressed()
    {
        var run = new Run();
        run.For(9, Look(dest: "XEXD"));
        Assert.Equal(MakingAt.Working, run.At);
        run.For(3, Look(dest: "XEXD"));
        Assert.Equal(new MakingStep(MakingAt.Differs, "To", "XEXB", "XEXD"), run.Steps.Step);
        // Corrected by the pilot: the pilot presses.
        Assert.IsType<PlanNext.Nothing>(run.For(60, Look()).Next);
        // Also in a form opened again: the pilot may have sent the one before.
        Assert.IsType<PlanNext.Nothing>(run.For(60, Look(origin: 2), document: 2).Next);
        Assert.Equal(MakingAt.Yours, run.At);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_form_the_pilot_could_send_and_that_is_gone_is_never_followed_by_a_press(bool shown)
    {
        var run = new Run { Shown = shown };
        run.For(2, Look());
        run.For(2, NoFields, document: 2);
        Assert.Equal(!shown, run.For(20, Look(origin: 3), document: 3).Next is PlanNext.Press);
        Assert.Equal(shown ? MakingAt.Yours : MakingAt.Working, run.At);
    }

    [Theory]
    [InlineData(null, 1, MakingAt.Missing)]
    [InlineData("XEXB", 0, MakingAt.NoButton)]
    [InlineData("XEXB", 2, MakingAt.NoButton)]
    public void A_missing_field_or_no_single_button(string? dest, int buttons, MakingAt at)
    {
        var run = new Run();
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look(dest: dest, buttons: buttons)).Next);
        Assert.Equal(at, run.At);
        if (at == MakingAt.Missing) Assert.Equal("To", run.Steps.Step.Label);
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look()).Next);
    }

    [Fact]
    public void An_unknown_page_or_a_page_without_fields_is_said_after_10_s()
    {
        var other = new Run();
        other.For(15, NoFields, new Uri("https://www.simbrief.com/home"));
        Assert.Equal(MakingAt.PageChanged, other.At);
        var bare = new Run();
        bare.For(15, NoFields);
        Assert.Equal(MakingAt.PageChanged, bare.At);
    }

    [Fact]
    public void Signed_out_waits_without_limit_and_is_checked_again()
    {
        var run = new Run();
        run.For(600, NoFields with { SignIn = true }, SignIn);
        Assert.Equal(MakingAt.SignedOut, run.At);
        Assert.IsType<PlanNext.Press>(run.For(10, Look(origin: 2), document: 2).Next);
    }

    [Fact]
    public void Values_lost_on_the_way_open_the_start_again_once()
    {
        var run = new Run();
        run.For(5, NoFields with { SignIn = true }, SignIn);
        var (next, after) = run.For(20, NoFields, new Uri("https://www.simbrief.com/home"), 2);
        Assert.IsType<PlanNext.Reopen>(next);
        Assert.Equal(5, after);
        Assert.IsType<PlanNext.Press>(run.For(10, Look(origin: 3), document: 3).Next);

        var again = new Run();
        again.For(5, NoFields with { SignIn = true }, SignIn);
        again.For(20, NoFields, document: 2);
        Assert.IsType<PlanNext.Nothing>(again.For(30, NoFields, document: 3).Next);
        Assert.Equal(MakingAt.PageChanged, again.At);
    }

    [Fact]
    public void A_page_that_fills_itself_late_is_pressed_once_and_never_differs()
    {
        var run = new Run();
        Assert.IsType<PlanNext.Nothing>(run.For(8, Look(orig: "", dest: "")).Next);
        Assert.Equal(MakingAt.Working, run.At);
        Assert.IsType<PlanNext.Press>(run.For(10, Look()).Next);
    }

    [Fact]
    public void No_answer_in_time_before_and_after_the_press_and_a_late_briefing_still_finishes()
    {
        var loading = new Run();
        loading.For(59, null);
        Assert.Equal(MakingAt.Working, loading.At);
        loading.For(3, null);
        Assert.Equal(MakingAt.NoAnswer, loading.At);
        Assert.IsType<PlanNext.Press>(loading.For(10, Look()).Next);

        var run = new Run();
        run.For(10, Look());
        run.Pressed();
        run.For(89, Look());
        Assert.Equal(MakingAt.Pressed, run.At);
        run.For(3, Look());
        Assert.Equal(MakingAt.NoAnswer, run.At);
        Assert.IsType<PlanNext.Finished>(run.For(5, Look(origin: 2), Briefing).Next);
    }

    [Fact]
    public void A_click_that_did_not_happen_counts_the_press_as_used()
    {
        var run = new Run();
        run.For(10, Look());
        run.Pressed(clicked: false);
        Assert.Equal(MakingAt.NoAnswer, run.At);
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look(origin: 2), document: 2).Next);
    }

    [Fact]
    public void A_refused_press_is_not_asked_for_again_in_that_document_or_another()
    {
        var run = new Run();
        run.For(10, Look());
        run.Steps.Refused(1);
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look()).Next);
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look(origin: 2), document: 2).Next);
    }

    [Fact]
    public void A_held_page_says_its_stop_again_after_a_sign_in_on_it()
    {
        var run = new Run();
        run.For(20, Look() with { Buttons = 0 });
        Assert.Equal(MakingAt.NoButton, run.At);
        run.For(2, Look() with { SignIn = true });
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look()).Next);
        Assert.Equal(MakingAt.NoButton, run.At);
    }

    [Fact]
    public void A_robot_check_is_said_after_5_s_and_the_press_comes_once_it_is_gone()
    {
        var run = new Run();
        Assert.IsType<PlanNext.Nothing>(run.For(5, Look() with { Robot = true }).Next);
        Assert.Equal(MakingAt.Working, run.At);
        Assert.IsType<PlanNext.Nothing>(run.For(30, Look() with { Robot = true }).Next);
        Assert.Equal(MakingAt.RobotCheck, run.At);
        var (next, _) = run.For(10, Look(origin: 2), document: 2);
        Assert.IsType<PlanNext.Press>(next);
        Assert.Equal(MakingAt.Working, run.At);
    }

    [Fact]
    public void A_robot_check_after_a_sign_in_that_lost_the_values_still_opens_the_start_page_again()
    {
        var run = new Run();
        run.For(2, Look(signIn: true), SignIn);
        Assert.IsType<PlanNext.Reopen>(run.For(20, NoFields).Next);
        run.For(8, Look(origin: 2), document: 2);
        run.Pressed(false);
        var again = new Run();
        again.For(2, Look(signIn: true), SignIn);
        again.For(20, NoFields);
        again.For(2, Look(origin: 2), document: 2);
        again.For(8, Look(origin: 3) with { Robot = true }, document: 3);
        Assert.Equal(MakingAt.RobotCheck, again.At);
        Assert.IsType<PlanNext.Reopen>(again.For(20, NoFields, document: 4).Next);
    }

    [Fact]
    public void A_robot_check_after_the_press_is_said_and_then_waited_on_afresh_with_no_second_press()
    {
        var run = new Run();
        run.For(20, Look());
        run.Pressed();
        Assert.IsType<PlanNext.Nothing>(run.For(120, Look() with { Robot = true }).Next);
        Assert.Equal(MakingAt.RobotCheck, run.At);
        Assert.IsType<PlanNext.Nothing>(run.For(60, Look()).Next);
        Assert.Equal(MakingAt.Pressed, run.At);
        Assert.IsType<PlanNext.Nothing>(run.For(40, Look()).Next);
        Assert.Equal(MakingAt.NoAnswer, run.At);
    }

    [Fact]
    public void Signed_in_again_says_it_is_working_at_once_or_that_it_pressed()
    {
        var run = new Run();
        run.For(2, Look(signIn: true), SignIn);
        run.For(1, Look(origin: 2), document: 2);
        Assert.Equal(MakingAt.Working, run.At);

        var pressed = new Run(pressed: true);
        pressed.For(2, Look(signIn: true), SignIn);
        pressed.For(1, Look(origin: 2), document: 2);
        Assert.Equal(MakingAt.Pressed, pressed.At);

        var lost = new Run();
        lost.For(2, Look(signIn: true), SignIn);
        Assert.IsType<PlanNext.Reopen>(lost.For(20, NoFields).Next);
        Assert.Equal(MakingAt.Working, lost.At);
    }

    [Theory]
    [InlineData("sign-in host", SessionState.SignedOut)]
    [InlineData("password", SessionState.SignedOut)]
    [InlineData("planning", SessionState.SignedIn)]
    [InlineData("no button", null)]
    [InlineData("two buttons", null)]
    [InlineData("elsewhere", null)]
    [InlineData("loading", null)]
    public void What_a_look_says_about_the_session(string page, SessionState? session)
    {
        var (look, address) = page switch
        {
            "sign-in host" => (Look(), SignIn),
            "password" => (Look(signIn: true), Start),
            "no button" => (Look(buttons: 0), Start),
            "two buttons" => (Look(buttons: 2), Start),
            "elsewhere" => (Look(), Briefing),
            "loading" => (Look(ready: false), Start),
            _ => (Look(), Start),
        };
        Assert.Equal(session, PlanPageScript.Session(look, address, Start));
    }

    [Fact]
    public void Which_steps_wait_and_which_work()
    {
        Assert.Equal([MakingAt.Yours, MakingAt.SignedOut, MakingAt.RobotCheck], Enum.GetValues<MakingAt>().Where(a => new MakingStep(a).Waits));
        Assert.Equal([MakingAt.Working, MakingAt.Pressed, MakingAt.Reading], Enum.GetValues<MakingAt>().Where(a => new MakingStep(a).Works));
    }
}
