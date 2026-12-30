using System.Text.RegularExpressions;
using WayPoint.App;

namespace WayPoint.Tests.Net;

/// <summary>The runner by itself, and every evening that stands in a file.</summary>
public sealed class RunnerTests
{
    private static readonly string Runs = Path.Combine(AppContext.BaseDirectory, "fixtures", "net", "runs");

    private static IEnumerable<string> Files() =>
        Directory.GetFiles(Runs, "*.evening").Concat(KnownFaults.Folder is { } more && Directory.Exists(Path.Combine(more, "runs")) ? Directory.GetFiles(Path.Combine(more, "runs"), "*.evening") : []);

    public static TheoryData<string> Evenings => [.. Files().Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Evenings))]
    public async Task An_evening_ends_as_its_file_says_and_breaks_no_rule(string name)
    {
        var file = Files().Single(f => Path.GetFileNameWithoutExtension(f) == name);
        var run = await EveningRun.Play(Script.Read(File.ReadAllText(file), name));
        var text = RunReport.Write(run);
        var judged = KnownFaults.Judge(name, run.Breaks, KnownFaults.From(KnownFaults.Folder, [.. Files().Select(f => Path.GetFileNameWithoutExtension(f))]));
        Assert.True(run.Hung is null && run.Wrong.Count == 0 && judged.Wrong.Count == 0, $"{string.Join('\n', judged.Wrong)}\n{text}");
    }

    [Theory]
    [InlineData("limit   100", "it has no limit")]
    [InlineData("end     skipped by 30", "it has no end")]
    [InlineData("scenario=justFly", "the table has no scenario=justfly", "scenario=justfly")]
    [InlineData("pilot press Dispatch from=XEXA to=XEXB", "nothing does \"pilot pres Dispatch\"", "pilot pres Dispatch")]
    [InlineData("end     skipped by 30", "its end is later than its limit", "end     skipped by 101")]
    [InlineData("pilot   script", "no state shows offers=Launch", "pilot   script\nwhen    offers=Launch")]
    [InlineData("pilot   script", "no state shows act=press:nowhere", "pilot   script\nwhen    act=press:nowhere")]
    public void A_script_that_says_too_little_or_what_nobody_knows_is_refused(string line, string why, string? instead = null)
    {
        Assert.Equal(100, Script.Read(Short, "it").Limit);
        Assert.Contains(why, Assert.Throws<InvalidDataException>(() => Script.Read(Short.Replace(line, instead ?? ""), "it")).Message);
    }

    [Fact]
    public async Task A_press_the_state_does_not_offer_is_the_scripts_own_fault()
    {
        var run = await EveningRun.Play(Script.Read(Short.Replace("\"Stop Dispatch\"", "Resume"), "it"));
        Assert.Equal(["line 8: the state offers no \"Resume\""], run.Wrong);
        Assert.Equal(20, run.Steps);
    }

    [Fact]
    public async Task An_evening_that_is_not_at_its_end_by_its_limit_is_red()
    {
        var run = await EveningRun.Play(Script.Read(Short.Replace("at 20   pilot press \"Stop Dispatch\"", ""), "it"));
        Assert.Contains(run.Breaks, b => b is { Rule: "5b", At: "end", Step: 100 });
    }

    /// <summary>A core that catches a fault goes on, and its state may show nothing of it.</summary>
    [Theory]
    [InlineData("Connecting Example failed: NullReferenceException", "", "the core said that something failed, 2 times: Connecting Example failed: NullReferenceException")]
    [InlineData("The example could not be worked out: Object reference", "", "the core said that something failed, 2 times: The example could not be worked out: Object reference")]
    [InlineData("Connecting Example failed: IOException", "expect  line \"Connecting Example failed\"", null)]
    [InlineData(null, "expect  line \"Connecting Example failed\"", "the core never said \"Connecting Example failed\", and the script expects it")]
    public async Task What_the_core_only_writes_down_as_failed_makes_the_run_wrong_unless_its_script_expects_it(string? said, string line, string? wrong)
    {
        var run = await EveningRun.Play(Script.Read($"{Short}\n{line}", "it"), (evening, step) =>
        {
            if (said is not null && step is 8 or 9) evening.Copies[0].Core!.Log.Enqueue($"10:00:0{step} {said}");
            return Task.CompletedTask;
        });
        Assert.Equal(wrong is null ? [] : [wrong], run.Wrong);
    }

    /// <summary>A new line with the words of an exception is known as one that says so, or this names it.</summary>
    [Fact]
    public void Every_line_the_program_logs_of_an_exception_says_that_something_failed()
    {
        var sources = new[] { "WayPoint.Core", "WayPoint.App", "WayPoint.Plugins" }.Select(p => Path.Combine(BuildOutputTests.Root(), "src", p))
            .SelectMany(p => Directory.GetFiles(p, "*.cs", SearchOption.AllDirectories)).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        // Without what stands in braces: only the words that are always there count.
        var lines = sources.SelectMany(File.ReadLines).SelectMany(l => Regex.Matches(l, "\\$\"([^\"]*\\{(?:e|ex|exception|read|lost)(?:\\.Message|\\.Code|\\.Why)\\}[^\"]*)\"").Select(m => Regex.Replace(m.Groups[1].Value, "\\{[^}]*\\}", "x"))).ToList();
        Assert.True(lines.Count > 15);
        Assert.Empty(lines.Where(l => !EveningRun.SaysFailed(l)));
    }

    /// <summary>The first wayPoint is done; the flight is the second one's, and it still waits when all is over.</summary>
    [Fact]
    public async Task What_a_second_wayPoint_still_waits_for_at_the_end_is_a_break_and_a_press_is_that_ones()
    {
        var run = await EveningRun.Play(Script.Read("""
            run     two-of-them
            start   scenario=ownRoute planner=out
            flight  none
            pilot   script
            limit   100
            at 3    core second
            at 5    pilot press "Take over here" on=second
            at 6    pilot press Dispatch on=second from=XEXA to=XEXB
            end     done by 20
            """, "two-of-them"));
        Assert.Equal(["second", "second"], run.World.Ledger.All.Where(e => e.Act == Act.Press && e.Who == Ledger.Pilot).Select(e => e.Pressed));
        Assert.Empty(run.Wrong);
        Assert.Contains(run.Breaks, b => b is { Rule: "5b", At: "ask makePlan", Says: "it still waits when the evening ends" });
    }

    /// <summary>What it did before that line does not count again.</summary>
    [Fact]
    public async Task A_line_waits_for_what_a_core_did_since_the_line_before_it()
    {
        var run = await EveningRun.Play(Script.Read("""
            run     once
            start   booking=none auto=on
            flight  none
            pilot   script
            limit   40
            at 5    pilot press Dispatch from=XEXA to=XEXB
            when    act=open:airline offers="Stop Dispatch"
            pilot press "Stop Dispatch"
            when    act=open:airline
            pilot press Dispatch from=XEXA to=XEXB
            end     skipped by 40
            """, "once"));
        Assert.Equal(["Dispatch", "Stop Dispatch"], run.World.Ledger.All.Where(e => e.Who == Ledger.Pilot).Select(e => e.What));
        Assert.Contains(run.Breaks, b => b is { Rule: "5b", At: "end" } && b.Says.Contains("line 10 was never played", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("at 5    pilot press Dispatch from=XEXA to=XEXB", "at 8    world msfs=loading", true)]
    [InlineData("at 5    pilot press Dispatch from=XEXA to=XEXB", "", false)]
    [InlineData("", "at 8    world msfs=loading", false)]
    public async Task An_evening_ends_at_the_gate_only_with_a_dispatched_flight_that_stands_there(string press, string sim, bool ends)
    {
        var run = await EveningRun.Play(Script.Read($"""
            run     stands
            start   scenario=justFly startTools=off
            flight  none
            pilot   script
            limit   160
            {press}
            {sim}
            end     gate by 160
            """, "stands"));
        Assert.Empty(run.Wrong);
        Assert.Equal(!ends, run.Breaks.Any(b => b is { Rule: "5b", At: "end" }));
    }

    [Fact]
    public async Task With_the_first_wayPoint_gone_for_good_the_pilot_is_at_the_second()
    {
        var run = await EveningRun.Play(Script.Read("""
            run     takes-over
            start   scenario=justFly startTools=off
            flight  none
            pilot   script
            limit   100
            at 3    core second
            at 5    core gone
            at 20   pilot press Dispatch on=second from=XEXA to=XEXB
            when    offers="Stop Dispatch"
            at +2   pilot press "Stop Dispatch" on=second
            end     skipped by 90
            """, "takes-over"));
        Assert.Empty(run.Wrong);
        Assert.DoesNotContain(run.Breaks, b => b is { Rule: "5b", At: "end" });
        Assert.Equal(5, run.Moments.Last(m => m.Core == "core").Step);
    }

    [Fact]
    public async Task A_second_try_is_flown_on_the_path_its_line_names()
    {
        var run = await EveningRun.Play(Script.Read("""
            run     other-path
            start   scenario=justFly startTools=off msfs=gate
            flight  hop
            pilot   script
            limit   60
            at 5    pilot flies with=returned-flight
            end     done by 60
            """, "other-path"));
        // The hop leaves its gate within the minute, and the other one stands.
        Assert.DoesNotContain(run.World.Truth.Readings, r => r.Sample.GroundSpeedKt >= 1);
    }

    /// <summary>A page may be opened again in the window that is there.</summary>
    [Fact]
    public async Task The_sign_in_is_offered_where_a_step_waits_for_it_and_a_page_opened_again_counts()
    {
        var run = await EveningRun.Play(Script.Read("""
            run     signs-in
            start   auto=on airline=in
            flight  none
            pilot   script
            limit   150
            at 5    pilot press Dispatch from=XEXA to=XEXB
            when    offers="Stop Dispatch"
            at +2   world airline=expired
            when    offers="Sign in"
            pilot   press "Sign in"
            at +2   world airline=in
            when    act=open:airline
            at +3   pilot press "Stop Dispatch"
            end     skipped by 140
            """, "signs-in"), (evening, step) =>
        {
            if (step == 60) evening.World.Ledger.Add("core", Act.Go, "airline", "/");
            return Task.CompletedTask;
        });
        Assert.Empty(run.Wrong);
        Assert.Equal(["Dispatch", "Sign in", "Stop Dispatch"], run.World.Ledger.All.Where(e => e.Who == Ledger.Pilot).Select(e => e.What));
    }

    /// <summary>The window came while the pilot was signed out, and its page was read once they had signed in: that reading counts.</summary>
    [Fact]
    public async Task A_page_that_is_read_after_the_sign_in_is_one_that_was_read_before_the_press()
    {
        var run = await EveningRun.Play(Script.Read("""
            run     read-after-sign-in
            start   auto=on airline=in
            flight  none
            pilot   script
            limit   220
            at 5    pilot press Dispatch from=XEXA to=XEXB
            when    act=open:airline
            at +2   world airline=expired
            at +60  world airline=in
            when    act=press:airline:book
            at +3   pilot press "Stop Dispatch"
            end     skipped by 210
            """, "read-after-sign-in"));
        Assert.Empty(run.Wrong);
        var acts = run.World.Ledger.All.Where(e => e.On == "airline").ToList();
        var opened = acts.FindLastIndex(acts.FindIndex(e => e.Act == Act.Press), e => e.Act is Act.Open or Act.Go);
        Assert.Equal([Ledger.NoPage, Ledger.Page], acts.Skip(opened).Where(e => e.Act == Act.Read).Select(e => e.What).Take(2));
        Assert.DoesNotContain(run.Breaks, b => b.Rule == "6c");
    }

    /// <summary>The list still shows the booking whose report went out after it was read.</summary>
    [Fact]
    public async Task A_booking_flown_a_moment_ago_is_not_offered_and_nothing_is_booked_beside_it()
    {
        var run = await EveningRun.Play(Script.Read("""
            run     way-back
            start   scenario=airlineOnline
            flight  hop
            pilot   willing
            limit   1000
            at 5    pilot press Dispatch from=XEXA to=XEXB
            when    msfs=gate client=connected tracker=records
            at +10  pilot flies
            when    act=press:pegasus:Complete
            at +1   pilot press Dispatch from=XEXB to=XEXA
            when    act=press:pegasus:Submit
            when    found=flown
            when    offers="Go on"
            at +5   pilot press "Go on"
            when    offers="Stop Dispatch"
            at +5   pilot press "Stop Dispatch"
            at +5   world msfs=closed
            end     skipped by 940
            """, "way-back"));
        Assert.Empty(run.Wrong);
        Assert.Equal((1, 1), (run.World.Truth.Reports.Count, run.World.Truth.Bookings.Count));
        Assert.Contains(run.World.Ledger.All, e => e.Who == Ledger.Pilot && e.What == Words.StopDispatch);
    }

    /// <summary>What was right for a while counts at its end again.</summary>
    [Theory]
    [InlineData("0", true)]
    [InlineData("1", false)]
    public async Task What_a_script_expects_at_the_end_is_counted_there(string bookings, bool wrong)
    {
        var run = await EveningRun.Play(Script.Read(Short.Replace("end     skipped", $"expect  by 100 0 bookings\nexpect  end {bookings} bookings\nend     skipped"), "it"),
            (evening, step) =>
            {
                if (step == 15) evening.World.Truth.Bookings.Add(new("900001", "XEXA", "XEXB", "WPT101", "X-EXMP", ""));
                return Task.CompletedTask;
            });
        Assert.Equal(wrong ? ["at its end it was not so: 0 bookings"] : [], run.Wrong);
    }

    [Fact]
    public async Task A_page_and_a_late_filing_are_given_beside_a_state()
    {
        var run = await EveningRun.Play(Script.Read(Short.Replace("at 20 ", "at 8    world pegasus=unknown page=extraCancel\nat 9    world filing=none late=90\nat 20 "), "it"));
        Assert.Equal("extraCancel", run.World.Tracker.Page);
        Assert.Equal(TimeSpan.FromSeconds(90), run.World.Network.Late);
    }

    /// <summary>Two evenings that stop at different places are no one fault.</summary>
    [Fact]
    public async Task An_evening_that_does_not_end_says_where_it_stands()
    {
        async Task<string> Says(string script) => (await EveningRun.Play(Script.Read(script, "it"))).Breaks.Single(b => b is { Rule: "5b", At: "end" }).Says;
        var open = Short.Replace("at 20   pilot press \"Stop Dispatch\"", "");
        Assert.Contains("msfs closed, flight Open, asked: ask ", await Says(open));
        Assert.Contains("it was to be done", await Says(Short.Replace("skipped by 30", "done by 30")));
        Assert.Contains("msfs closed, flight none, asked: nothing, waits: nothing", await Says(open.Replace("at 5    pilot press Dispatch from=XEXA to=XEXB", "").Replace("skipped by 30", "gate by 30")));
    }

    [Fact]
    public void A_file_that_goes_while_the_folder_is_taken_is_left_out()
    {
        using var from = new TempFolder();
        using var to = new TempFolder();
        File.WriteAllText(Path.Combine(from.Path, "kept"), "text");
        EveningRun.Take([Path.Combine(from.Path, "gone"), Path.Combine(from.Path, "kept")], from.Path, to.Path);
        Assert.Equal("kept", Path.GetFileName(Assert.Single(Directory.GetFiles(to.Path))));
    }

    [Fact]
    public async Task A_run_that_breaks_a_rule_is_red()
    {
        var run = await EveningRun.Play(Script.Read(Short, "it"), (evening, step) =>
        {
            if (step == 8) evening.World.Ledger.Add("core", Act.Press, "pegasus", "Delete");
            return Task.CompletedTask;
        });
        Assert.Empty(run.Wrong);
        Assert.Contains(run.Breaks, b => b is { Rule: "9c", At: "pegasus Delete" });
        Assert.True(run.Red);
    }

    /// <summary>A press is made, the pilot stops the Dispatch 2 s later and dispatches the same flight again: the airline has one booking and the network one filing.</summary>
    [Theory]
    [InlineData("book", false)]
    [InlineData("book", true)]
    [InlineData("file", false)]
    [InlineData("file", true)]
    public async Task A_press_outlives_the_Stop_of_its_flight(string pressed, bool restarted)
    {
        var at = pressed == "book" ? 32 : 62;
        var run = await EveningRun.Play(Script.Read($"""
            run     pressed-stopped-again
            start   scenario=airlineOnline{(pressed == "file" && restarted ? " filing=pressed" : "")}
            flight  none
            pilot   willing
            limit   400
            at 5    pilot press Dispatch from=XEXA to=XEXB
            at {at}   pilot press "Stop Dispatch"
            {(restarted ? $"at {at}   core restart" : "")}
            at {at + 1}   pilot press Dispatch from=XEXA to=XEXB
            when    found={(pressed == "book" ? "planUnread" : "planProven")}
            at +1   pilot press "Fly this booking"
            {(pressed == "book" ? "at 80   pilot press \"I've made it\"" : "")}
            at {(pressed == "book" ? 105 : 88)}  pilot press "Stop Dispatch"
            at +8   world msfs=closed
            end     skipped by 380
            """, "pressed-stopped-again"));
        var acts = run.World.Ledger.All.ToList();
        Entry Press(string what) => Assert.Single(acts, e => e.Act == Act.Press && e.What == what);
        Assert.True(run.Wrong.Count == 0, RunReport.Of(run));
        Assert.Equal(2, (acts.First(e => Evening.Says(e, "Stop Dispatch")).At - Press(pressed).At).TotalSeconds);
        Assert.Equal((1, 1), (run.World.Truth.Bookings.Count, run.World.Truth.Filings.Count));
        Press("book");
        Press("file");
        Assert.DoesNotContain(run.Breaks, b => b.Rule[0] == '1' && !char.IsDigit(b.Rule[1]));
    }

    /// <summary>The airline does not show the booking of the press yet: the same Dispatch finds none, and wayPoint asks instead of booking a second one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_booking_that_does_not_show_yet_after_a_Stop_is_not_made_twice(bool restarted)
    {
        var run = await EveningRun.Play(Script.Read($"""
            run     pressed-not-shown
            start   scenario=airlineOnline
            flight  none
            pilot   script
            limit   400
            at 5    pilot press Dispatch from=XEXA to=XEXB
            at 32   pilot press "Stop Dispatch"
            {(restarted ? "at 32   core restart" : "")}
            at 33   pilot press Dispatch from=XEXA to=XEXB
            at 200  pilot press "Stop Dispatch"
            end     skipped by 380
            """, "pressed-not-shown"), (run, _) =>
            {
                run.World.Airline.ShowsAfter = TimeSpan.FromMinutes(5);
                return Task.CompletedTask;
            });
        Assert.True(run.Wrong.Count == 0, RunReport.Of(run));
        Assert.Single(run.World.Truth.Bookings);
        Assert.Contains(run.Moments, m => m.Step is > 33 and < 200 && m.State?.Flight?.Asks.Any(a => a is { Id: "makePlan", Window: "stopped", MayBeBooked: true }) == true);
    }

    private const string Short = """
        run     short
        start   scenario=justFly
        flight  none
        pilot   script
        limit   100
        start   startTools=off
        at 5    pilot press Dispatch from=XEXA to=XEXB
        at 20   pilot press "Stop Dispatch"
        end     skipped by 30
        """;

    /// <summary>With all that wayPoint does by itself before a flight and at its end, as there an order could change.</summary>
    [Fact]
    public async Task Two_runs_of_one_script_tell_the_same_word_for_word()
    {
        var script = Script.Read("""
            run     twice
            start   scenario=airlineOnline
            flight  none
            pilot   willing
            limit   230
            at 5    pilot press Dispatch from=XEXA to=XEXB
            at 150  pilot press "Stop Dispatch"
            at 160  world msfs=closed
            end     skipped by 170
            """, "twice");
        var (one, other) = (await EveningRun.Play(script), await EveningRun.Play(script));
        Assert.Contains(one.Timeline, t => t.Contains("start progClient: vpilot", StringComparison.Ordinal));
        Assert.True(one.World.Ledger.All.Count(e => e.Act == Act.Stop) > 1, RunReport.Of(one));
        // The plan is read once the evening's own clock says so.
        var acts = one.World.Ledger.All;
        var read = acts.First(e => e is { Act: Act.Ask, On: "planner" }).At;
        Assert.Equal(new WorkerPlans(null!, null!, null!, null!, null!).BookedWait, read - acts.Last(e => e is { Act: Act.Close, On: "airline" } && e.At < read).At);
        Assert.Equal(one.Timeline, other.Timeline);
        Assert.Equal(one.Breaks, other.Breaks);
        Assert.Equal(one.Log, other.Log);
    }

    [Fact]
    public void Programs_closed_at_once_stand_in_one_order_and_all_else_as_it_came()
    {
        using var world = new World();
        void Add(Act act, string what) => world.Ledger.Add("core", act, "example", what);
        Add(Act.Press, "b");
        Add(Act.Press, "a");
        Add(Act.Stop, "d");
        Add(Act.Stop, "c");
        world.Pass(1);
        Add(Act.Stop, "b");
        Assert.Equal(["b", "a", "c", "d", "b"], world.Ledger.All.Select(e => e.What));
    }

    /// <summary>What the recorder had not written yet is lost, as with a real one; a wayPoint that is quit loses nothing.</summary>
    [Theory]
    [InlineData("crash", false)]
    [InlineData("restart", true)]
    public async Task A_crash_takes_what_was_not_written_and_leaves_the_flight(string how, bool kept)
    {
        var run = await EveningRun.Play(Script.Read($"""
            run     breaks-off
            start   scenario=justFly startTools=off
            flight  hop
            pilot   script
            limit   34
            at 5    pilot press Dispatch from=XEXA to=XEXB
            at 10   pilot flies from=26
            at 32   core {how}
            end     done by 34
            """, "breaks-off"));
        Assert.Empty(run.Wrong);
        // The look at the folder in the moment the core was gone.
        var gone = run.Moments.Single(m => m is { Down: true });
        var (flight, given) = (Assert.Single(gone.Kept!.Flights), run.World.Truth.Readings.Last(r => r.At < gone.At).At);
        Assert.Equal(kept, flight.Track!.Max(r => r.At) >= given);
        var after = run.Moments.Last(m => m.State is not null);
        Assert.Equal((2, flight.Flight.Id), (after.Run, after.State!.Flight!.Id));
    }

    [Fact]
    public async Task The_guard_ends_a_run_that_hangs_and_passes_none()
    {
        var run = await EveningRun.Play(Script.Read(Short, "it"), (evening, step) =>
        {
            if (step < 3) return Task.CompletedTask;
            evening.Guard = TimeSpan.Zero;
            return new TaskCompletionSource().Task;
        });
        Assert.Equal(("hung at step 3: The operation has timed out.", true), (run.Hung, run.Red));
        Assert.Contains("HANGS hung at step 3", RunReport.Of(run));
    }
}
