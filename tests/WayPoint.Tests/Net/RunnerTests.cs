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

    /// <summary>A core that catches it goes on, and its state may show nothing of it.</summary>
    [Theory]
    [InlineData("NullReferenceException", "", "the core went on over an exception, 2 times: Connecting Example failed: NullReferenceException")]
    [InlineData("IOException", "expect  throws IOException", null)]
    [InlineData(null, "expect  throws IOException", "no IOException came, and the script expects it")]
    public async Task An_exception_the_core_only_writes_down_makes_the_run_wrong_unless_its_script_expects_it(string? thrown, string line, string? wrong)
    {
        var run = await EveningRun.Play(Script.Read($"{Short}\n{line}", "it"), (evening, step) =>
        {
            if (thrown is not null && step is 8 or 9) evening.Copies[0].Core!.Log.Enqueue($"10:00:0{step} Connecting Example failed: {thrown}");
            return Task.CompletedTask;
        });
        Assert.Equal(wrong is null ? [] : [wrong], run.Wrong);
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
        Assert.Equal(new WorkerPlans(null!, null!, null!, null!, null!).BookedWait, acts.First(e => e is { Act: Act.Ask, On: "planner" }).At - acts.First(e => e is { Act: Act.Close, On: "airline" }).At);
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
        Assert.Equal(("hung at step 3", true), (run.Hung, run.Red));
        Assert.Contains("HANGS hung at step 3", RunReport.Of(run));
    }
}
