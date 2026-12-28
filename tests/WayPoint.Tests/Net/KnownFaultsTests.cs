namespace WayPoint.Tests.Net;

public sealed class KnownFaultsTests
{
    private const string Run = "example-run", Entry = """{ "rule": "6b", "at": "ask makePlan", "sentence": "to make what exists", "mend": "later: an example is mended", "since": "2026-12-28", "says": "asked to book again", "runs": { "example-run": 1 } }""";
    private const string Guard = """[{ "runs": ["*"], "mend": "^(soon|later): .", "says": "says when" }, { "runs": ["first-run"], "mend": "^soon: ", "says": "is mended soon" }]""";
    private static readonly string[] Runs = [Run, "first-run", "first-run-gate"];

    private static Break Broken(string rule = "6b", string at = "ask makePlan", string says = "the pilot is to make what exists: 900001") => new(rule, 7, at, says);
    private static Verdict Judge(string list, params Break[] breaks) => KnownFaults.Judge(Run, breaks, KnownFaults.Read(list, Guard, Runs));

    [Fact]
    public void The_list_itself_can_be_used()
    {
        var folders = new[] { KnownFaults.Folder, Path.Combine(AppContext.BaseDirectory, "fixtures", "net") }.OfType<string>().Select(f => Path.Combine(f, "runs")).Where(Directory.Exists);
        var all = KnownFaults.From(KnownFaults.Folder, [.. folders.SelectMany(f => Directory.GetFiles(f, "*.evening")).Select(f => Path.GetFileNameWithoutExtension(f))]);
        if (KnownFaults.Folder is null) Assert.Empty(all);
    }

    [Fact]
    public void Without_a_folder_every_break_is_red() => Assert.Equal([Broken().ToString()], KnownFaults.Judge(Run, [Broken()], KnownFaults.From(null, Runs)).Wrong);

    [Fact]
    public void A_folder_is_read_with_its_guard_or_not_at_all()
    {
        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, KnownFaults.File), $"[{Entry}]");
        Assert.Throws<FileNotFoundException>(() => KnownFaults.From(folder.Path, Runs));
        File.WriteAllText(Path.Combine(folder.Path, KnownFaults.GuardFile), "[]");
        Assert.Throws<InvalidDataException>(() => KnownFaults.From(folder.Path, Runs));
        File.WriteAllText(Path.Combine(folder.Path, KnownFaults.GuardFile), Guard);
        Assert.Single(KnownFaults.From(folder.Path, Runs));
    }

    [Theory]
    [InlineData("")]
    [InlineData("tests/fixtures/net")]
    public void A_folder_in_the_repository_is_refused(string at)
    {
        var folder = Path.Combine(BuildOutputTests.Root(), at);
        Assert.Contains("lies in the repository", Assert.Throws<InvalidDataException>(() => KnownFaults.From(folder, Runs)).Message);
        Assert.Contains("lies in the repository", Assert.Throws<InvalidDataException>(() => KnownFaults.From(folder.ToUpperInvariant(), Runs)).Message);
    }

    [Fact]
    public void A_run_broken_only_as_it_is_listed_is_known()
    {
        var said = Judge($"[{Entry}]", Broken());
        Assert.Empty(said.Wrong);
        Assert.Contains("an example is mended", Assert.Single(said.Known).ToString());
    }

    [Fact]
    public void A_fault_that_is_gone_is_told_at_once() => Assert.Equal(["run example-run no longer shows it: take it out of the entry (6b, ask makePlan)"], Judge($"[{Entry}]").Wrong);

    [Theory]
    [InlineData("6a", "ask makePlan")]
    [InlineData("6b", "booking")]
    [InlineData("6b", "ask makePlan")]
    public void Another_break_beside_the_listed_one_is_red(string rule, string at)
    {
        var said = Judge($"[{Entry}]", Broken(), Broken(rule, at));
        Assert.Single(said.Known);
        Assert.Equal([Broken(rule, at).ToString()], said.Wrong);
        Assert.Single(KnownFaults.Judge("another-run", [Broken()], KnownFaults.Read($"[{Entry}]", Guard, Runs)).Wrong);
    }

    [Fact]
    public void A_run_that_shows_it_more_or_fewer_times_than_listed_is_red()
    {
        var twice = $"[{Entry.Replace("run\": 1", "run\": 2", StringComparison.Ordinal)}]";
        Assert.Empty(Judge(twice, Broken(), Broken()).Wrong);
        Assert.Equal(["run example-run shows it 1 times, and the entry says 2 (6b, ask makePlan)"], Judge(twice, Broken()).Wrong);
        Assert.Equal([Broken().ToString()], Judge(twice, Broken(), Broken(), Broken()).Wrong);
    }

    [Fact]
    public void One_fault_stands_there_once() => Assert.Contains("twice", Assert.Throws<InvalidDataException>(() => KnownFaults.Read($"[{Entry}, {Entry.Replace("example-run", "first-run").Replace("later", "soon")}, {Entry}]", Guard, Runs)).Message);

    [Fact]
    public void Another_fault_at_the_same_place_is_red()
    {
        Assert.Empty(Judge($"[{Entry}]", Broken(says: "the pilot is to make what exists: 900002")).Wrong);
        Assert.Empty(Judge($"[{Entry}]", Broken(says: "the page is not there")).Known);
    }

    [Theory]
    [InlineData("\"to make what exists\"", "\"\"", "what goes wrong")]
    [InlineData("\"example-run\"", "\"no-such-run\"", "no such run")]
    [InlineData("\"example-run\"", "\"*\"", "no such run")]
    [InlineData("\"example-run\": 1", "\"example-run\": 0", "0 times")]
    [InlineData("\"example-run\": 1", "", "names no run")]
    [InlineData("\"6b\"", "\"6\"", "no part of a rule")]
    [InlineData("\"later: an example is mended\"", "\" \"", "names no mend")]
    [InlineData("\"later: an example is mended\"", "\"an example is mended\"", "says when")]
    [InlineData("\"2026-12-28\"", "\"soon\"", "no day")]
    [InlineData("\"asked to book again\"", "\" \"", "what goes wrong")]
    [InlineData("\"example-run\"", "\"first-run\"", "is mended soon")]
    [InlineData("\"example-run\"", "\"first-run-gate\"", "is mended soon")]
    [InlineData("\"since\": \"2026-12-28\", ", "", "since")]
    [InlineData("\"since\"", "\"id\": \"1\", \"since\"", "id")]
    public void An_entry_that_says_too_little_or_waits_too_long_is_refused(string part, string by, string says) =>
        Assert.Contains(says, Assert.Throws<InvalidDataException>(() => KnownFaults.Read($"[{Entry.Replace(part, by, StringComparison.Ordinal)}]", Guard, Runs)).Message);

    [Fact]
    public void A_guarded_run_may_have_the_mend_it_needs() =>
        Assert.Single(KnownFaults.Read($"[{Entry.Replace(Run, "first-run").Replace("later", "soon")}]", Guard, Runs));
}
