using System.Diagnostics;
using Xunit.Abstractions;

namespace WayPoint.Tests;

/// <summary>The long rounds: minutes of real windows, only when asked for.</summary>
internal sealed class LongRoundsTheoryAttribute : TheoryAttribute
{
    public LongRoundsTheoryAttribute() => Skip = WindowRoundsTests.Long is null
        ? "Set WAYPOINT_WINDOW_ROUNDS to the rounds of each case." : new RuntimeFactAttribute().Skip;
}

/// <summary>
/// The real window host opened and closed many times, in a process of its own, to reproduce the CLR crash that ended
/// a test run once. The windows stay hidden, but for those of the desktop window, which show for a moment.
/// </summary>
[Collection(WebView2Tests.Shown)]
public sealed class WindowRoundsTests(ITestOutputHelper output)
{
    internal static int? Long => int.TryParse(Environment.GetEnvironmentVariable("WAYPOINT_WINDOW_ROUNDS"), out var n) && n > 0 ? n : null;

    public static TheoryData<string> Cases => new()
    {
        "open-close", "close-starting", "loop-ends-starting", "close-loading", "close-asked", "two-windows", "loop-ends-open",
        "closing-by-reflection", "desktop-open-close", "desktop-dispose-starting",
    };

    [RuntimeTheory]
    [MemberData(nameof(Cases))]
    public Task A_few_rounds_end_cleanly(string name) => Rounds(name, 3);

    [LongRoundsTheory]
    [MemberData(nameof(Cases))]
    public Task Many_rounds_end_cleanly(string name) => Rounds(name, Long!.Value);

    private async Task Rounds(string name, int rounds)
    {
        var folder = Directory.CreateTempSubdirectory("waypoint-rounds-").FullName;
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "WayPoint.WindowRounds.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var arg in new[] { folder, name, rounds.ToString() }) start.ArgumentList.Add(arg);
        // For the child only: a crash leaves a small dump beside its profile.
        start.Environment["DOTNET_DbgEnableMiniDump"] = "1";
        start.Environment["DOTNET_DbgMiniDumpType"] = "1";
        start.Environment["DOTNET_DbgMiniDumpName"] = Path.Combine(folder, "crash.dmp");

        var clock = Stopwatch.StartNew();
        using var child = Process.Start(start)!;
        var said = child.StandardOutput.ReadToEndAsync();
        var errors = child.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60 + rounds * 15));
        try { await child.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            // Only the process this test started.
            child.Kill(entireProcessTree: true);
            Assert.Fail($"{name} did not end. Last: {Last(await said)}");
        }

        var dump = Path.Combine(folder, "crash.dmp");
        var told = $"{name}: {rounds} rounds, exit 0x{child.ExitCode:X8}, {clock.Elapsed.TotalSeconds:0} s, dump {(File.Exists(dump) ? dump : "none")}";
        output.WriteLine(told);
        var (text, wrong) = (await said, await errors);
        // The dump stays for whoever reads the failure; everything else goes.
        if (child.ExitCode == 0)
        {
            try { Directory.Delete(folder, true); }
            // The browser may still hold its profile for a moment.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        Assert.True(child.ExitCode == 0 && text.Contains($"done {rounds} failed 0"), $"{told}\n{Last(text)}\n{Last(wrong)}");
    }

    private static string Last(string text) => string.Join('\n', text.Split('\n').TakeLast(30));
}
