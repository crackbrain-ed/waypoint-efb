using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using WayPoint.App;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>Windows' own close, with a launcher of our own: no test shows Windows' question or runs taskkill.</summary>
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
    public void The_command_is_taskkill_in_the_system_folder_with_only_PID_numbers()
    {
        var command = WindowsElevatedClose.Command([4012, 77]);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), command.FileName);
        Assert.Equal("/PID 4012 /PID 77", command.Arguments);
        Assert.Equal(("runas", true), (command.Verb, command.UseShellExecute));
        Assert.Empty(command.ArgumentList);
        // At most 16 programs, by number only.
        var many = WindowsElevatedClose.Command(Enumerable.Range(1000, 40).ToList()).Arguments;
        Assert.Matches(@"^/PID \d+( /PID \d+){15}$", many);
    }

    [Fact]
    public void The_elevated_file_takes_no_text_and_never_forces()
    {
        // Numbers in, never text: nothing from a page or a file can reach Windows' command.
        Assert.Equal([typeof(IReadOnlyList<int>)], typeof(WindowsElevatedClose).GetMethod("Command",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetParameters().Select(p => p.ParameterType));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var text = File.ReadAllText(Path.Combine(root!.FullName, "src", "WayPoint.App", "WindowsElevatedClose.cs"));
        // No force, no tree, no name or filter: taskkill only asks the named process ids.
        Assert.DoesNotMatch(@"(?i)[/-](f|t|im|fi)\b", text);
        Assert.DoesNotMatch(@"\.Kill\(|TerminateProcess|ArgumentList|cmd\.exe|powershell", text);
        // One starter, Windows' own, and it is only ever given the command.
        Assert.Single(Regex.Matches(text, @"Process\.Start\b"));
        Assert.Contains("Launch(ids, Process.Start,", text);
        Assert.Single(Regex.Matches(text, @"\bstart\("));
        Assert.Contains("start(Command(ids))", text);
        Assert.Contains(@"Path.Combine(Environment.SystemDirectory, ""taskkill.exe"")", text);
        // No test builds the real launcher.
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "tests", "WayPoint.Tests"), "*.cs"))
            Assert.DoesNotMatch(@"new WindowsElevatedClose\(\s*SimSourceKind\.Real", File.ReadAllText(file));
    }

    [Fact]
    public void The_real_launcher_cannot_be_built_for_the_fake_source() =>
        Assert.Throws<InvalidOperationException>(() => new WindowsElevatedClose(SimSourceKind.Replay, null));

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
    public async Task A_taskkill_still_running_keeps_the_ids_held_until_it_is_over()
    {
        // A started program that does not end within the first wait: this test's own process, never taskkill.
        ProcessStartInfo? given = null;
        var close = new WindowsElevatedClose(
            ids => WindowsElevatedClose.Launch(ids, info => { given = info; return Process.GetCurrentProcess(); },
                TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(800)),
            Gather, _ => false, null);
        var handle = Handle(1);
        Assert.Equal(ElevatedAnswer.Asked, await close.AskAsync(handle, 501, default));
        Assert.Equal("/PID 501", given!.Arguments);
        handle.Dispose();
        await Task.Delay(300);
        Assert.False(handle.IsClosed);
        await Until(() => handle.IsClosed);
    }

    [Fact]
    public void A_taskkill_over_at_once_answers_asked()
    {
        var launched = WindowsElevatedClose.Launch([501], _ => null, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50));
        Assert.Equal(ElevatedAnswer.Asked, launched.Answer);
        Assert.True(launched.Over.IsCompleted);
    }

    [Fact]
    public void A_cancelled_question_is_declined_and_another_error_failed()
    {
        // 1223: the pilot said no to Windows' question.
        Assert.Equal(ElevatedAnswer.Declined, WindowsElevatedClose.Launch([501], _ => throw new Win32Exception(1223),
            TimeSpan.Zero, TimeSpan.Zero).Answer);
        Assert.Equal(ElevatedAnswer.Failed, WindowsElevatedClose.Launch([501], _ => throw new Win32Exception(2),
            TimeSpan.Zero, TimeSpan.Zero).Answer);
        Assert.Equal(ElevatedAnswer.Failed, WindowsElevatedClose.Launch([501], _ => throw new InvalidOperationException(),
            TimeSpan.Zero, TimeSpan.Zero).Answer);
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
