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
        new(launcher.Launch, Gather, h => ended?.Contains(h.DangerousGetHandle()) ?? false, log is null ? null : line => { lock (log) log.Add(line); });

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
        Assert.Single(Regex.Matches(text, @"Process\.Start\("));
        Assert.Contains("Process.Start(Command(ids))", text);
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

    [Fact]
    public async Task A_handle_given_back_while_waiting_stays_open_until_the_question_is_over()
    {
        // Stopping ends the caller's wait; the handle it gave stays valid, so the id can't pass to another program.
        var launcher = new Launcher();
        var handle = Handle(1);
        bool? closedAtLaunch = null;
        var close = new WindowsElevatedClose(ids => { closedAtLaunch = handle.IsClosed; return launcher.Launch(ids); }, Gather, _ => false, null);
        using var stop = new CancellationTokenSource();
        var asked = close.AskAsync(handle, 501, stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
        handle.Dispose();
        await Task.Delay(Gather * 3);
        Assert.Equal(false, closedAtLaunch);
        Assert.True(handle.IsClosed);
    }
}
