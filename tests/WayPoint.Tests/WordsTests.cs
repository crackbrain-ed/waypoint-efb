using System.Text.RegularExpressions;

namespace WayPoint.Tests;

/// <summary>No sentence of the core or the app says only "can't tell", or ends in it: it says what is missing and why.
/// And none says how often wayPoint looks, saves or asks, or its limit (1.0.11, N3).</summary>
public sealed partial class WordsTests
{
    /// <summary>"Can't tell" as a whole text or as its end, in all three spellings.</summary>
    [GeneratedRegex("(^|[^\\w])can('|’|&apos;)t tell( on either side)?\\.?\"", RegexOptions.IgnoreCase)]
    private static partial Regex Bare();

    [Theory]
    [InlineData("\"Can't tell\"", true)]
    [InlineData("\"GSX state: can’t tell\"", true)]
    [InlineData("\"Landing can&apos;t tell.\"", true)]
    [InlineData("\"Can't tell: the plan has no type\"", false)]
    public void The_search_finds_the_words_alone(string line, bool found) => Assert.Equal(found, Bare().IsMatch(line));

    /// <summary>"Every 15 s", "again in 12 s", "within 60 s", "after 15 minutes", "in 8 s", "wait 30 s": the number written, or put in.</summary>
    [GeneratedRegex("\\b(every|in|within|after|wait) (\\d+|\\{[^{}\"]*\\}) ?(s|secs?|seconds?)\\b|\\b(every|again in|within|after) (\\d+|\\{[^{}\"]*\\}) ?(min|minutes?)\\b|\\b(once a|every) (second|minute)\\b", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();

    /// <summary>The countdown with its Stop and the PIN wait are the pilot's to act on, and a log line is not the page.</summary>
    private static readonly (string File, string Words)[] Kept =
        [("Toasts.cs", "{count.Names.Client} in {count.SecondsLeft} s"), ("LockRoutes.cs", "Wait {answer.WaitSeconds} s, then try again."), ("SimLinkSource.cs", "trying again every 5 s.")];

    [Theory]
    [InlineData("\"wayPoint looks again every 15 s.\"", true)]
    [InlineData("$\"wayPoint asks again in {RetryIn} s.\"", true)]
    [InlineData("$\"didn't see it running within {StartingRules.Wait(e.Tool).TotalSeconds:0} s.\"", true)]
    [InlineData("\"Read once a second.\"", true)]
    [InlineData("\"wayPoint keeps looking. Nothing to press.\"", false)]
    [InlineData("$\"ATC ahead in {minutes:0} min\"", false)]
    [InlineData("$\"Wait {answer.WaitSeconds} s, then try again.\"", true)]
    [InlineData("\"MSFS was not ready after 15 minutes.\"", true)]
    [InlineData("$\"not ready within {limit.TotalMinutes:0} min\"", true)]
    [InlineData("$\"after {read.Rows} sessions\"", false)]
    [InlineData("$\"It can ask again at {at}.\"", false)]
    public void The_search_finds_how_often_and_how_long(string line, bool found) => Assert.Equal(found, Noise().IsMatch(line));

    [Fact]
    public void No_sentence_says_how_often_wayPoint_looks_or_its_limit() =>
        Assert.Empty(Lines().Where(l => l.Text.Contains('"') && Noise().IsMatch(l.Text) && !Kept.Any(k => k.File == l.File && l.Text.Contains(k.Words)))
            .Select(l => $"{l.File}: {l.Text}"));

    /// <summary>The words wayPoint wrote before 1.0.8. Kept lines have them, so they are looked for as they were; no line is written with them any more.</summary>
    private const string WrittenBefore108 = "new(\"In the air\", \"nm\", \"yours can't tell\", \"the real flight can't tell\", \"can't tell on either side\"),";

    [Fact]
    public void No_sentence_says_only_cant_tell() =>
        Assert.Equal([$"RealComparison.cs: {WrittenBefore108}"], Lines().Where(l => Bare().IsMatch(l.Text)).Select(l => $"{l.File}: {l.Text}"));

    /// <summary>The words that went for the one of flying (1.0.15, T1): one thing has one name. An invented page of another site keeps the words of that site.</summary>
    [GeneratedRegex("\"[^\"]*\\b(plan route|sector heights|your arrival|left the blocks|flight time|touchdown rate|at the gate|refuel done|storms in|no storms?|(your|a|the) filing (that|is|on|at)|submit the filing|filings (on|couldn't))\\b", RegexOptions.IgnoreCase)]
    private static partial Regex Retired();

    [Theory]
    [InlineData("$\"No storm or turbulence warnings on the route{until}.\"", true)]
    [InlineData("(\"Submit the filing\", FileYourself)", true)]
    [InlineData("$\"wayPoint is filing your plan on {network}. Nothing to press.\"", false)]
    [InlineData("\"No thunderstorms in the forecast.\"", false)]
    [InlineData("new(\"storms\", Storms(report, Name))", false)]
    public void The_search_finds_a_word_that_was_replaced(string line, bool found) => Assert.Equal(found, Retired().IsMatch(line));

    /// <summary>The start of a line on the airline's own event page: it is looked for there and never shown.</summary>
    private const string ReadFromThePage = "l.StartsWith(\"Flight time\"";

    [Fact]
    public void No_sentence_has_a_word_of_flying_that_was_replaced() =>
        Assert.Empty(Lines("WayPoint.Core", "WayPoint.App", "WayPoint.Plugins").Where(l => !l.File.StartsWith("Fake") && Retired().IsMatch(l.Text) && !l.Text.Contains(ReadFromThePage)).Select(l => $"{l.File}: {l.Text}"));

    /// <summary>Every line of these projects that is not a comment: the core and the app when none is named.</summary>
    private static IEnumerable<(string File, string Text)> Lines(params string[] projects)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var files = (projects.Length > 0 ? projects : ["WayPoint.Core", "WayPoint.App"])
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(root!.FullName, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToArray();
        Assert.NotEmpty(files);
        return files.SelectMany(f => File.ReadLines(f).Select(l => l.Trim()).Where(l => !l.StartsWith("//")).Select(l => (Path.GetFileName(f), l)));
    }
}
