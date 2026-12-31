using System.Text;
using WayPoint.App;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What decides whether wayPoint starts itself again. The whole way, with the program itself, is in <see cref="SplashStartTests"/>.</summary>
public sealed class ComebackTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];
    public void Dispose() => _folder.Dispose();

    private string Times => Path.Combine(_folder.Path, Comeback.FileName);

    /// <summary>One run of the watching. The pipe's word is what the ending wayPoint said.</summary>
    private int Watch(string word, bool gone = true, bool windowsEnds = false, ManualClock? clock = null)
    {
        var again = 0;
        Comeback.Watch(new MemoryStream(Encoding.ASCII.GetBytes(word)), () => gone, () => windowsEnds, TimeSpan.Zero, _folder.Path, clock ?? new ManualClock(), _log.Add, () => again++);
        return again;
    }

    [Theory]
    [InlineData("", true, false, 1)]
    // Quit, an update, a reset and a sign-out say so first.
    [InlineData("\u0001", true, false, 0)]
    // Windows ended it before it could say so.
    [InlineData("", true, true, 0)]
    [InlineData("", false, false, 0)]
    public void It_comes_back_only_when_nobody_asked_for_the_end(string word, bool gone, bool windowsEnds, int again)
    {
        Assert.Equal(again, Watch(word, gone, windowsEnds));
        // An end that was wanted is no crash that counts later.
        Assert.Equal(again == 1, File.Exists(Times));
    }

    [Fact]
    public void A_second_crash_in_ten_minutes_is_the_last_and_counts_for_the_next()
    {
        var clock = new ManualClock();
        Assert.Equal(1, Watch("", clock: clock));
        clock.Advance(Comeback.Between - TimeSpan.FromSeconds(1));
        Assert.Equal(0, Watch("", clock: clock));
        Assert.Contains("stays closed", _log[^1]);
        // Ten minutes after the first, and not after the second.
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(0, Watch("", clock: clock));
        clock.Advance(Comeback.Between);
        Assert.Equal(1, Watch("", clock: clock));
    }

    [Theory]
    [InlineData("")]
    [InlineData("yesterday")]
    [InlineData("2026-01-01T00:00:00Z\nyesterday")]
    // The clock was set back.
    [InlineData("2099-01-01T00:00:00Z")]
    public void Times_that_are_not_known_keep_it_closed_once(string kept)
    {
        File.WriteAllText(Times, kept);
        var clock = new ManualClock();
        Assert.Equal(0, Watch("", clock: clock));
        clock.Advance(Comeback.Between);
        Assert.Equal(1, Watch("", clock: clock));
    }

    [Fact]
    public void A_file_that_is_not_read_or_not_written_keeps_it_closed()
    {
        File.WriteAllText(Times, "2020-01-01T00:00:00Z");
        using (new FileStream(Times, FileMode.Open, FileAccess.Read, FileShare.None)) Assert.Equal(0, Watch(""));
        using (new FileStream(Times, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.Equal(0, Watch(""));
        Assert.Equal(1, Watch(""));
    }

    /// <summary>The program is a copy of Windows' own command line, which answers with the number it is given; what is planted would answer otherwise.</summary>
    [Fact]
    public async Task Only_the_file_it_was_started_from_is_started_whatever_stands_beside_it()
    {
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var home = Directory.CreateDirectory(Path.Combine(_folder.Path, "way point")).FullName;
        var program = Path.Combine(home, "WayPoint.App.exe");
        File.Copy(Path.Combine(system, "cmd.exe"), program);
        // Where Windows looks for a path with a space that nobody put in quotes, and names it completes by itself.
        foreach (var planted in new[] { Path.Combine(_folder.Path, "way.exe"), Path.Combine(home, "WayPoint.App.exe.exe"), Path.Combine(home, "WayPoint.App.com") })
            File.Copy(Path.Combine(system, "where.exe"), planted);
        using var again = Comeback.Again(program, ["/c", "exit", "77"]);
        await again.WaitForExitAsync().WaitAsync(Hung);
        Assert.Equal(77, again.ExitCode);
        // A path where no file is any more: Windows would complete it.
        var gone = Path.Combine(home, "Gone.exe");
        File.Copy(Path.Combine(system, "where.exe"), gone + ".exe");
        Assert.Throws<FileNotFoundException>(() => Comeback.Again(gone, ["/c", "exit", "77"]));
    }

    [Fact]
    public void It_comes_back_with_the_same_start_in_the_tray_and_without_a_second_reset()
    {
        Assert.Equal(["--port", "9400"], AppRestart.Again(["--reset", "--port", "9400", AppOptions.TraySwitch, AppOptions.BackSwitch]));
        Assert.True(AppOptions.Parse([AppOptions.BackSwitch]) is { Tray: true, Back: true });
        Assert.False(AppOptions.Parse([AppOptions.TraySwitch]).Back);
    }

    [Fact]
    public void Only_the_installed_wayPoint_with_the_real_sim_is_watched()
    {
        var program = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder.Path, "current")).FullName, "WayPoint.App.exe");
        var real = new AppOptions();
        Assert.False(Comeback.Wanted(real, program, test: false, asked: false));
        File.WriteAllText(Path.Combine(_folder.Path, "Update.exe"), "");
        Assert.True(Comeback.Wanted(real, program, test: false, asked: false));
        Assert.False(Comeback.Wanted(real with { Sim = SimSourceKind.Replay }, program, test: false, asked: false));
        // A program that only runs wayPoint's file, and a path that has to be looked for.
        Assert.False(Comeback.Wanted(real, Path.Combine(_folder.Path, "current", "dotnet.exe"), test: false, asked: false));
        Assert.False(Comeback.Wanted(real, "WayPoint.App.exe", test: false, asked: false));
        Assert.False(Comeback.Wanted(real, program, test: true, asked: false));
    }
}
