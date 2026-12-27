using System.Diagnostics;
using System.Text.RegularExpressions;
using WayPoint.App;

namespace WayPoint.Tests;

public class StartMomentsTests
{
    private static readonly string[] Names =
    [
        "process begun", "first frame", "server listening", "browser environment ready", "browser in the window",
        "navigation begun", "navigation done", "page says it is drawn", "window shown",
    ];

    private readonly List<string> _log = [];

    /// <summary>The name and the time of each line, which holds nothing else.</summary>
    private List<(string Name, long At)> Lines() => _log.Select(line =>
    {
        var read = Regex.Match(line, @"^Start: ([a-z ]+(?: [0-9]+)?) at ([0-9]+) ms(?:, took [0-9]+ ms)?\.\z");
        Assert.True(read.Success, line);
        return (read.Groups[1].Value, long.Parse(read.Groups[2].Value));
    }).ToList();

    [Fact]
    public void Each_moment_is_one_line_with_the_time_since_the_process_began()
    {
        var moments = new StartMoments(TimeSpan.FromSeconds(3));
        moments.WriteTo(_log.Add);
        foreach (var moment in Enum.GetValues<StartMoment>().Concat(Enum.GetValues<StartMoment>())) moments.Mark(moment);
        Assert.Equal(Names, Lines().Select(l => l.Name));
        Assert.Equal("Start: process begun at 0 ms.", _log[0]);
        Assert.All(Lines().Skip(1), l => Assert.InRange(l.At, 3_000, 60_000));
    }

    [Fact]
    public void Each_try_and_the_cache_clearing_have_a_line_with_their_length()
    {
        var moments = new StartMoments(TimeSpan.FromSeconds(3));
        moments.WriteTo(_log.Add);
        var began = Stopwatch.GetTimestamp() - Stopwatch.Frequency;
        moments.Took(StartStep.BrowserTry, began);
        moments.Took(StartStep.BrowserTry, began);
        moments.Took(StartStep.CacheCleared, began);
        Assert.Equal(["process begun", "browser try 1", "browser try 2", "cache cleared"], Lines().Select(l => l.Name));
        Assert.All(_log.Skip(1), l => Assert.InRange(int.Parse(Regex.Match(l, "took ([0-9]+) ms").Groups[1].Value), 1_000, 60_000));
    }

    /// <summary>The log is the run before's until its end was read: nothing is written until then, and nothing is lost.</summary>
    [Fact]
    public void What_came_before_the_log_is_free_is_kept_with_its_own_time()
    {
        var moments = new StartMoments(TimeSpan.Zero);
        moments.Mark(StartMoment.FirstFrame);
        Assert.Empty(_log);
        Thread.Sleep(300);
        moments.WriteTo(_log.Add);
        moments.Mark(StartMoment.ServerListening);
        var lines = Lines();
        Assert.Equal(Names[..3], lines.Select(l => l.Name));
        Assert.True(lines[2].At - lines[1].At >= 290);
    }

    [Fact]
    public void After_a_window_that_could_not_be_used_nothing_more_is_told()
    {
        var moments = new StartMoments(TimeSpan.Zero);
        moments.WriteTo(_log.Add);
        moments.End();
        moments.Mark(StartMoment.WindowShown);
        moments.Took(StartStep.BrowserTry, Stopwatch.GetTimestamp());
        Assert.Single(_log);
    }

    [Fact]
    public void A_clock_that_was_set_back_gives_no_time_before_the_start()
    {
        var moments = new StartMoments(TimeSpan.FromHours(-1));
        moments.WriteTo(_log.Add);
        moments.Mark(StartMoment.ServerListening);
        Assert.InRange(Lines()[1].At, 0, 60_000);
    }
}
