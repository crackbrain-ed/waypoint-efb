using System.Text.RegularExpressions;

namespace WayPoint.Tests;

/// <summary>No sentence of the core or the app says only "can't tell", or ends in it: it says what is missing and why.</summary>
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

    [Fact]
    public void No_sentence_says_only_cant_tell()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var files = new[] { "WayPoint.Core", "WayPoint.App" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(root!.FullName, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToArray();
        Assert.NotEmpty(files);
        Assert.Empty(files.SelectMany(f => File.ReadLines(f).Where(l => !l.TrimStart().StartsWith("//") && Bare().IsMatch(l)).Select(l => $"{Path.GetFileName(f)}: {l.Trim()}")));
    }
}
