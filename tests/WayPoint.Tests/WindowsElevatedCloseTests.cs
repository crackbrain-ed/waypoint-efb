using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using WayPoint.App;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>The helper's close, with a launcher of our own: no test shows Windows' question.</summary>
public sealed class WindowsElevatedCloseTests
{
    private static readonly TimeSpan Gather = TimeSpan.FromMilliseconds(200);

    private sealed class Launcher(ElevatedAnswer answer = ElevatedAnswer.Asked)
    {
        public List<IReadOnlyList<int>> Asked { get; } = [];
        public ElevatedAnswer Launch(IReadOnlyList<int> ids)
        {
            lock (Asked) Asked.Add([.. ids]);
            return answer;
        }
    }

    private static SafeProcessHandle Handle(int value) => new(value, ownsHandle: false);

    private static string Said(Launcher launcher) => string.Join("|", launcher.Asked.Select(ids => string.Join(" ", ids)));

    private static WindowsElevatedClose Close(Launcher launcher, HashSet<nint>? ended = null, List<string>? log = null) =>
        new(ids => launcher.Launch(ids), Gather, h => ended?.Contains(h.DangerousGetHandle()) ?? false, log is null ? null : line => { lock (log) log.Add(line); });

    [Fact]
    public void The_command_names_this_wayPoint_and_each_program_by_id_start_and_path()
    {
        ToClose Program(int id) => new(id, 9000 + id, @"\Device\Example 1\Tool.exe");
        var command = WindowsElevatedClose.Command(@"C:\Example\Helper.exe", Program(7), [Program(4012), Program(77)]);
        Assert.Equal(@"C:\Example\Helper.exe", command.FileName);
        Assert.Equal(@"7:9007 4012:13012:""\Device\Example 1\Tool.exe"" 77:9077:""\Device\Example 1\Tool.exe""", command.Arguments);
        Assert.Equal(("runas", true, Environment.SystemDirectory), (command.Verb, command.UseShellExecute, command.WorkingDirectory));
        Assert.Empty(command.ArgumentList);
        var many = WindowsElevatedClose.Command("x", Program(7), [.. Enumerable.Range(1000, 40).Select(Program)]).Arguments;
        Assert.Matches(@"^7:9007( \d+:\d+:""[^""]+""){16}$", many);
    }

    [Fact]
    public void The_elevated_file_takes_no_text_and_never_forces()
    {
        // Numbers in, never text: what Windows says of the process is all that reaches the command, nothing of a page or a file.
        Assert.Equal(typeof(IReadOnlyList<int>), typeof(WindowsElevatedClose).GetMethod("Launch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetParameters()[0].ParameterType);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var text = File.ReadAllText(Path.Combine(root!.FullName, "src", "WayPoint.App", "WindowsElevatedClose.cs"));
        Assert.DoesNotMatch(@"(?i)\.Kill\(|TerminateProcess|ArgumentList|cmd\.exe|powershell|taskkill", text);
        // One starter, Windows' own, and it is only ever given the command.
        Assert.Single(Regex.Matches(text, @"Process\.Start\b"));
        Assert.Contains("Launch(ids, CloseHelperFile.Named, CloseHelperFile.Own, Process.Start,", text);
        Assert.Single(Regex.Matches(text, @"\bstart\("));
        Assert.Contains("start(Command(file.Path, self, programs))", text);
        // No test builds the real launcher.
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "tests", "WayPoint.Tests"), "*.cs"))
            Assert.DoesNotMatch(@"new WindowsElevatedClose\(\s*SimSourceKind\.Real", File.ReadAllText(file));
    }

    [Fact]
    public void The_real_launcher_cannot_be_built_for_the_fake_source() =>
        Assert.Throws<InvalidOperationException>(() => new WindowsElevatedClose(SimSourceKind.Replay, () => true, null));

    [Fact]
    public async Task Not_allowed_Windows_is_asked_nothing_until_it_is()
    {
        var launcher = new Launcher();
        var allowed = false;
        var close = new WindowsElevatedClose(ids => launcher.Launch(ids), Gather, _ => false, null, allowed: () => allowed);
        Assert.Null(await close.AskAsync(Handle(1), 501, default));
        Assert.Empty(launcher.Asked);
        allowed = true;
        Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(Handle(1), 501, default));
    }

    private sealed class Saved : WayPoint.Core.Setup.ISettingsStore
    {
        public WayPoint.Core.Setup.SetupSettings? Now { get; set; } = WayPoint.Core.Setup.SetupSettings.Empty;
        public WayPoint.Core.Setup.SetupSettings? Load() => Now;
        public bool Save(WayPoint.Core.Setup.SetupSettings settings) => throw new InvalidOperationException();
    }

    [Fact]
    public async Task With_the_setting_off_or_not_read_nothing_is_launched()
    {
        var (launcher, saved) = (new Launcher(), new Saved());
        var close = new WindowsElevatedClose(ids => launcher.Launch(ids), Gather, _ => false, null, allowed: WindowsElevatedClose.AllowedBy(saved));
        Assert.Null(await close.AskAsync(Handle(1), 501, default));
        saved.Now = null;
        Assert.Null(await close.AskAsync(Handle(1), 501, default));
        Assert.Empty(launcher.Asked);
        saved.Now = WayPoint.Core.Setup.SetupSettings.Empty with { CloseAdministrators = true };
        Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(Handle(1), 501, default));
        Assert.Contains("new WindowsElevatedClose(o.Sim, WindowsElevatedClose.AllowedBy(settings), log)", File.ReadAllText(Path.Combine(BuildOutputTests.Root(), "src", "WayPoint.App", "Services.cs")));
    }

    /// <summary>A stand-in for the helper's file, which is only named here: nothing runs it.</summary>
    private static CloseHelperFile? Helper() => CloseHelperFile.Held(typeof(WindowsElevatedClose).Assembly.Location,
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(typeof(WindowsElevatedClose).Assembly.Location))));

    private static Launched Launch(Func<ProcessStartInfo, Process?> start, TimeSpan wait = default, TimeSpan cap = default, Func<CloseHelperFile?>? helper = null) =>
        WindowsElevatedClose.Launch([501], id => new(id, 9, @"\Device\Example\Tool.exe"), helper ?? Helper, start, wait, cap);

    [Fact]
    public async Task Without_its_own_unchanged_helper_nothing_is_started_and_that_is_said()
    {
        var log = new List<string>();
        var close = new WindowsElevatedClose(_ => Launch(_ => throw new Xunit.Sdk.XunitException("Started."), helper: () => null), Gather, _ => false, log.Add);
        Assert.Equal(ElevatedAnswer.NoHelper, await close.AskAsync(Handle(1), 501, default));
        Assert.Equal("wayPoint's helper for closing apps is missing or was changed: it was not started.", log[^1]);
    }

    [Fact]
    public void The_helpers_file_is_held_while_it_is_started()
    {
        // A file nothing runs: one in use could not be written anyway.
        using var folder = new TempFolder();
        var file = Path.Combine(folder.Path, "helper.exe");
        File.WriteAllText(file, "example");
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
        var starts = 0;
        Launch(info =>
        {
            starts++;
            Assert.ThrowsAny<IOException>(() => File.OpenWrite(info.FileName).Dispose());
            return null;
        }, helper: () => CloseHelperFile.Held(file, digest));
        Assert.Equal(1, starts);
        File.OpenWrite(file).Dispose();
    }

    [Fact]
    public async Task Programs_that_do_not_fit_in_the_command_are_not_asked_and_stay_open()
    {
        // The second is too long for what the first leaves; the third fits again.
        ToClose Program(int id) => new(id, 9, new('x', id switch { 501 => 1000, 502 => 1200, _ => 20 }));
        ProcessStartInfo? given = null;
        var close = new WindowsElevatedClose(ids => WindowsElevatedClose.Launch(ids, id => Program(id), Helper, info => { given = info; return null; }, default, default),
            Gather, _ => false, null);
        var answers = await Task.WhenAll(new[] { 501, 502, 503 }.Select(id => close.AskAsync(Handle(id), id, default)));
        Assert.Equal([ElevatedAnswer.Asked, null, ElevatedAnswer.Asked], answers);
        Assert.Equal(["501", "503"], Regex.Matches(given!.Arguments, @" (\d+):").Select(m => m.Groups[1].Value));
        // 16 long paths never pass the length either.
        var self = Program(7);
        var many = Enumerable.Range(1000, 16).Select(id => new ToClose(id, long.MaxValue, new('x', 250))).ToList();
        var fit = WindowsElevatedClose.Fitting(@"C:\Example\Helper.exe", self, many);
        Assert.InRange(fit.Count, 1, 15);
        var command = WindowsElevatedClose.Command(@"C:\Example\Helper.exe", self, fit);
        Assert.True(command.FileName.Length + 3 + command.Arguments.Length < 2000);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(false, null, false)]
    [InlineData(true, true, false)]
    [InlineData(null, false, null)]
    [InlineData(true, null, null)]
    public void A_refused_look_is_never_called_administrator(bool? theirs, bool? ours, bool? needs)
    {
        Assert.Equal(needs, ToolProcess.NeedsRights(theirs, ours));
        using var none = new SafeProcessHandle();
        Assert.NotEqual(true, ToolProcess.NeedsRights(none));
    }

    [Fact]
    public async Task Two_elevated_apps_share_one_prompt()
    {
        var launcher = new Launcher();
        var log = new List<string>();
        var close = Close(launcher, log: log);
        close.NewRound(1);
        var answers = await Task.WhenAll(close.AskAsync(Handle(1), 501, default), close.AskAsync(Handle(2), 502, default));
        Assert.Equal([ElevatedAnswer.Asked, ElevatedAnswer.Asked], answers.Select(a => a!.Value));
        Assert.Equal("501 502", Said(launcher));
        Assert.Equal(["Asking Windows to close 2 programs that run as administrator."], log);
    }

    [Fact]
    public async Task A_later_app_in_the_same_round_gets_no_second_prompt()
    {
        var launcher = new Launcher();
        var close = Close(launcher);
        close.NewRound(3);
        Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(Handle(1), 501, default));
        // Told again by a later turn of the same round, e.g. Pegasus after its report wait.
        close.NewRound(3);
        Assert.Null(await close.AskAsync(Handle(2), 502, default));
        Assert.Single(launcher.Asked);
    }

    [Fact]
    public async Task A_new_round_may_ask_again()
    {
        var launcher = new Launcher();
        var close = Close(launcher);
        close.NewRound(1);
        Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(Handle(1), 501, default));
        close.NewRound(2);
        Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(Handle(1), 501, default));
        Assert.Equal("501|501", Said(launcher));
    }

    [Fact]
    public async Task A_process_that_ended_before_the_prompt_is_dropped()
    {
        var launcher = new Launcher();
        var close = Close(launcher, ended: [2]);
        close.NewRound(1);
        var answers = await Task.WhenAll(close.AskAsync(Handle(1), 501, default), close.AskAsync(Handle(2), 502, default));
        Assert.Equal("501", Said(launcher));
        Assert.Equal([ElevatedAnswer.Asked, null], answers);
    }

    [Fact]
    public async Task With_none_left_no_prompt_is_shown()
    {
        var launcher = new Launcher();
        var log = new List<string>();
        var close = Close(launcher, ended: [1, 2], log: log);
        close.NewRound(1);
        var answers = await Task.WhenAll(close.AskAsync(Handle(1), 501, default), close.AskAsync(Handle(2), 502, default));
        Assert.Equal([null, null], answers);
        Assert.Empty(launcher.Asked);
        Assert.Empty(log);
    }

    [Fact]
    public async Task A_declined_prompt_answers_every_app_declined_and_is_logged()
    {
        var launcher = new Launcher(ElevatedAnswer.Declined);
        var log = new List<string>();
        var close = Close(launcher, log: log);
        var answers = await Task.WhenAll(close.AskAsync(Handle(1), 501, default), close.AskAsync(Handle(2), 502, default));
        Assert.Equal([ElevatedAnswer.Declined, ElevatedAnswer.Declined], answers.Select(a => a!.Value));
        Assert.Equal(["Asking Windows to close 2 programs that run as administrator.", "Windows' question was not answered with yes."], log);
    }

    [Fact]
    public async Task A_launcher_that_throws_hands_back_nothing()
    {
        var close = new WindowsElevatedClose(_ => throw new InvalidOperationException(), Gather, _ => false, null);
        Assert.Null(await close.AskAsync(Handle(1), 501, default));
    }

    [Fact]
    public async Task At_most_16_programs_join_one_prompt()
    {
        var launcher = new Launcher();
        var close = Close(launcher);
        var answers = await Task.WhenAll(Enumerable.Range(1, 17).Select(i => close.AskAsync(Handle(i), 500 + i, default)));
        Assert.Equal(16, answers.Count(a => a == ElevatedAnswer.Asked));
        Assert.Null(answers[16]);
        Assert.Equal(16, Assert.Single(launcher.Asked).Count);
    }

    private static async Task Until(Func<bool> done, double seconds = 5)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < end, "Timed out.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task A_caller_that_stops_before_the_question_gets_no_question()
    {
        // wayPoint stopped closing during the gather: nothing is asked, and the handle it gave closes once the batch is over.
        var launcher = new Launcher();
        var handle = Handle(1);
        var close = Close(launcher);
        using var stop = new CancellationTokenSource();
        var asked = close.AskAsync(handle, 501, stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
        handle.Dispose();
        await Until(() => handle.IsClosed);
        await Task.Delay(Gather);
        Assert.Empty(launcher.Asked);
    }

    [Fact]
    public async Task Only_callers_still_waiting_join_the_question()
    {
        var launcher = new Launcher();
        var close = Close(launcher);
        using var stop = new CancellationTokenSource();
        var stopped = close.AskAsync(Handle(1), 501, stop.Token);
        var waiting = close.AskAsync(Handle(2), 502, default);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopped);
        Assert.Equal(ElevatedAnswer.Asked, await waiting);
        Assert.Equal("502", Said(launcher));
    }

    [Fact]
    public async Task An_unanswered_question_answers_declined_after_the_cap_and_keeps_the_ids_held()
    {
        using var answered = new ManualResetEventSlim();
        var log = new List<string>();
        var close = new WindowsElevatedClose(_ => { answered.Wait(TimeSpan.FromSeconds(20)); return ElevatedAnswer.Asked; }, Gather, _ => false,
            line => { lock (log) log.Add(line); }, TimeSpan.FromMilliseconds(300));
        var handle = Handle(1);
        Assert.Equal(ElevatedAnswer.Declined, await close.AskAsync(handle, 501, default).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Contains("Windows' question was not answered in time.", log);
        // The caller is done with its handle, but the launch is not back: the id stays held.
        handle.Dispose();
        await Task.Delay(300);
        Assert.False(handle.IsClosed);
        answered.Set();
        await Until(() => handle.IsClosed);
    }

    [Fact]
    public async Task A_helper_still_running_keeps_the_ids_held_until_it_is_over()
    {
        // A real program that runs until the test closes its input: never the helper.
        ProcessStartInfo? given = null;
        StreamWriter? input = null;
        var close = new WindowsElevatedClose(_ => Launch(info =>
        {
            given = info;
            var runs = Process.Start(new ProcessStartInfo("cmd.exe", "/d /q") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;
            input = runs.StandardInput;
            return runs;
        }, TimeSpan.FromMilliseconds(50), TimeSpan.FromMinutes(2)), Gather, _ => false, null);
        var handle = Handle(1);
        try
        {
            Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(handle, 501, default));
            Assert.EndsWith(@" 501:9:""\Device\Example\Tool.exe""", given!.Arguments);
            handle.Dispose();
            await Task.Delay(300);
            Assert.False(handle.IsClosed);
        }
        finally { input?.Close(); }
        await Until(() => handle.IsClosed);
    }

    [Fact]
    public async Task A_helper_that_never_ends_lets_the_ids_go_after_the_longer_wait()
    {
        // This test's own process: it does not end while the test runs.
        var close = new WindowsElevatedClose(
            _ => Launch(_ => Process.GetCurrentProcess(), TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100)), Gather, _ => false, null);
        var handle = Handle(1);
        Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(handle, 501, default));
        handle.Dispose();
        await Until(() => handle.IsClosed);
    }

    [Fact]
    public void A_helper_over_at_once_answers_asked()
    {
        var launched = Launch(_ => null);
        Assert.Equal(ElevatedAnswer.Asked, launched.Answer);
        Assert.True(launched.Over.IsCompleted);
    }

    [Fact]
    public void A_cancelled_question_is_declined_and_another_error_failed()
    {
        // 1223: the pilot said no to Windows' question.
        Assert.Equal(ElevatedAnswer.Declined, Launch(_ => throw new Win32Exception(1223)).Answer);
        Assert.Equal(ElevatedAnswer.Failed, Launch(_ => throw new Win32Exception(2)).Answer);
        Assert.Equal(ElevatedAnswer.Failed, Launch(_ => throw new InvalidOperationException()).Answer);
    }

    [Fact]
    public async Task A_new_round_waits_while_an_older_question_is_on_screen()
    {
        using var first = new ManualResetEventSlim();
        var launches = new List<IReadOnlyList<int>>();
        var close = new WindowsElevatedClose(ids =>
        {
            int count;
            lock (launches) { launches.Add([.. ids]); count = launches.Count; }
            if (count == 1) first.Wait(TimeSpan.FromSeconds(20));
            return ElevatedAnswer.Asked;
        }, Gather, _ => false, null);
        close.NewRound(1);
        var one = close.AskAsync(Handle(1), 501, default);
        await Until(() => { lock (launches) return launches.Count == 1; });
        close.NewRound(2);
        var two = close.AskAsync(Handle(2), 502, default);
        await Task.Delay(Gather * 3);
        lock (launches) Assert.Single(launches);
        first.Set();
        Assert.Equal([ElevatedAnswer.Asked, ElevatedAnswer.Asked], (await Task.WhenAll(one, two)).Select(a => a!.Value));
        Assert.Equal(2, launches.Count);
    }

    [Fact]
    public async Task A_round_without_a_question_shown_may_still_ask()
    {
        // Every program gathered had ended: no question, so a later one in the same round may still ask.
        var launcher = new Launcher();
        var close = Close(launcher, ended: [1]);
        close.NewRound(1);
        Assert.Null(await close.AskAsync(Handle(1), 501, default));
        Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(Handle(2), 502, default));
        Assert.Equal("502", Said(launcher));
    }

    [Fact]
    public async Task A_failed_launch_and_a_broken_one_are_logged_apart_without_numbers()
    {
        var log = new List<string>();
        Action<string> write = line => { lock (log) log.Add(line); };
        var failed = new WindowsElevatedClose(_ => ElevatedAnswer.Failed, Gather, _ => false, write);
        Assert.Equal(ElevatedAnswer.Failed, await failed.AskAsync(Handle(1), 501, default));
        var broken = new WindowsElevatedClose(_ => throw new InvalidOperationException(), Gather, _ => false, write);
        Assert.Null(await broken.AskAsync(Handle(1), 502, default));
        Assert.Equal([
            "Asking Windows to close 1 programs that run as administrator.",
            "Windows' close could not be started: answered failed.",
            "Asking Windows to close 1 programs that run as administrator.",
            "Asking Windows to close broke: answered refused (InvalidOperationException).",
        ], log);
        Assert.DoesNotContain(log, line => line.Contains("50") || line.Contains('\\'));
    }
}
