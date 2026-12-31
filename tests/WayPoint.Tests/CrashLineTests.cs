using System.Diagnostics;
using WayPoint.App;
using WayPoint.Core.Report;

namespace WayPoint.Tests;

/// <summary>An exception nobody catches, each in a child process on a desktop no screen shows (CrashCase, HiddenDesktop).</summary>
public sealed class CrashLineTests : IDisposable
{
    private const int Unhandled = unchecked((int)0xE0434352);
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private sealed record Ended(int Code, string Said, string Errors, string Log)
    {
        /// <summary>The dialog's words, or null when none came up.</summary>
        public string? Dialog => Said.Split('\n').Select(l => l.TrimEnd('\r')).SingleOrDefault(l => l.StartsWith("dialog ", StringComparison.Ordinal));
    }

    private Task<Ended> Run(string where, string watch, string press = "continue") => Child(watch, "crash", Path.Combine(_folder.Path, watch), where, watch, press);

    private async Task<Ended> Child(string watch, params string[] args)
    {
        var folder = Path.Combine(_folder.Path, watch);
        var rounds = Path.Combine(AppContext.BaseDirectory, "WayPoint.WindowRounds.exe");
        var start = new ProcessStartInfo(rounds)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var arg in new[] { "hidden", rounds }.Concat(args)) start.ArgumentList.Add(arg);
        using var child = Process.Start(start)!;
        var (said, errors) = (child.StandardOutput.ReadToEndAsync(), child.StandardError.ReadToEndAsync());
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await child.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            // Only the process this test started.
            child.Kill(entireProcessTree: true);
            Assert.Fail($"{string.Join(' ', args)} did not end: {await said}");
        }
        return new(child.ExitCode, await said, await errors, new FileLog(folder).Tail());
    }

    [Theory]
    [InlineData("post")]
    [InlineData("timer")]
    public async Task Quit_in_the_dialog_is_a_crash_and_the_dialog_is_the_same(string where)
    {
        var (before, after) = (await Run(where, "off", "quit"), await Run(where, "on", "quit"));
        Assert.Contains("example crash", before.Dialog);
        Assert.Equal((before.Code, before.Dialog, before.Said), (after.Code, after.Dialog, after.Said.Replace($"quit is wanted{Environment.NewLine}", "")));
        // The pilot's own end: wayPoint stays closed.
        Assert.Contains("quit is wanted", after.Said);
        Assert.DoesNotContain("Crashed", before.Log);
        Assert.False(LastRun.Parse(before.Log).Crashed);
        Assert.Contains("Crashed: System.InvalidOperationException: example crash", after.Log);
        Assert.Contains("   at CrashCase.", after.Log);
        Assert.True(LastRun.Parse(after.Log).Crashed);
        Assert.DoesNotContain("Went on", after.Log);
    }

    [Theory]
    [InlineData("post")]
    [InlineData("timer")]
    public async Task Continue_in_the_dialog_goes_on_and_a_normal_end_is_no_crash(string where)
    {
        var (before, after) = (await Run(where, "off"), await Run(where, "on"));
        Assert.Contains("example crash", before.Dialog);
        Assert.Equal((0, before.Dialog), (before.Code, after.Dialog));
        Assert.Equal((0, before.Said), (after.Code, after.Said));
        Assert.Contains("Crashed: System.InvalidOperationException", after.Log);
        Assert.EndsWith("Stopped.", after.Log.TrimEnd());
        // Windows closing instead of the normal end: still no crash.
        Assert.Contains("Went on after it.", after.Log);
        Assert.False(LastRun.Parse(after.Log.Replace("Stopped.", "")).Crashed);
        Assert.False(LastRun.Parse(after.Log).Crashed);
    }

    [Theory]
    [InlineData("background")]
    [InlineData("before")]
    public async Task An_exception_outside_the_windows_loop_ends_the_program_as_before(string where)
    {
        var (before, after) = (await Run(where, "off"), await Run(where, "on"));
        Assert.Equal((Unhandled, (string?)null), (before.Code, before.Dialog));
        Assert.Equal((Unhandled, (string?)null), (after.Code, after.Dialog));
        Assert.Equal(before.Errors, after.Errors);
        Assert.False(LastRun.Parse(before.Log).Crashed);
        Assert.True(LastRun.Parse(after.Log).Crashed);
        Assert.Single(after.Log.Split("Crashed: ").Skip(1));
    }

    [Fact]
    public async Task A_log_that_fails_hides_neither_crash()
    {
        var background = await Run("background", "fails");
        Assert.Equal(Unhandled, background.Code);
        Assert.Contains("example crash", background.Errors);
        Assert.DoesNotContain("example disk", background.Errors);

        var window = await Run("post", "fails", "quit");
        Assert.Contains("example crash", window.Dialog);
        Assert.Equal(0, window.Code);
        Assert.DoesNotContain("Stopped.", window.Log);
    }

    /// <summary>An update or a reset ends wayPoint over the question before an exit: that is neither of its answers.</summary>
    [Fact]
    public async Task The_programs_end_over_the_question_keeps_nothing_open() =>
        Assert.Equal((0, "over"), await Child("none", "exit-overtaken") is var ended ? (ended.Code, ended.Said.Trim()) : default);

    [Theory]
    [InlineData('\\')]
    [InlineData('/')]
    public void A_path_in_a_crash_names_no_user(char slash)
    {
        var own = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var log = new List<string>();
        CrashLine.Written(new IOException($@"'{own}\AppData\a.txt' and " + @"'D:\Users\Zorvak Q\b.txt' and D:\users\zorvak\c.txt and D:\Users\O'Zorvak\d.txt are in use.".Replace('\\', slash)), log.Add, null);
        Assert.Equal(@"Crashed: System.IO.IOException: '%USERPROFILE%\AppData\a.txt' and " + @"'D:\Users\...\b.txt' and D:\users\...\c.txt and D:\Users\...\d.txt are in use.".Replace('\\', slash), Assert.Single(log));
    }

    /// <summary>Windows Forms touched before the DPI mode must not cost the program its own.</summary>
    [Fact]
    public async Task The_dpi_mode_is_still_taken() =>
        Assert.Equal((await Run("post", "off")).Said.Split('\n')[0], (await Run("post", "on")).Said.Split('\n')[0]);
}
