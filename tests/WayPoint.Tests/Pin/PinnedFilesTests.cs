using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WayPoint.Core.Aircraft;

namespace WayPoint.Tests;

/// <summary>What holds for the pin files themselves: how they are compared and renewed, and what is never in one.</summary>
public sealed class PinnedFilesTests
{
    private static IReadOnlyList<string> Files() => Directory.GetFiles(PinnedFile.Folder, "*", SearchOption.AllDirectories);

    [Fact]
    public void A_change_is_told_by_file_path_and_both_values_and_the_order_of_keys_is_free()
    {
        var pinned = JsonNode.Parse("""{"a":{"b":[1,{"c":"old","d":2.50}]},"gone":true}""");
        Assert.Empty(PinnedFile.Differences(pinned, JsonNode.Parse("""{"gone":true,"a":{"b":[1,{"d":2.50,"c":"old"}]}}""")));
        Assert.Equal(["""$.a.b[1].c: pinned "old", now "new" """.Trim(), "$.gone: pinned true, now left out", "$.more: not pinned, now null"],
            PinnedFile.Differences(pinned, JsonNode.Parse("""{"a":{"b":[1,{"c":"new","d":2.50}]},"more":null}""")));
        // Lists keep their order.
        Assert.Equal(["$[0]: pinned 1, now 2", "$[1]: pinned 2, now 1"], PinnedFile.Differences(JsonNode.Parse("[1,2]"), JsonNode.Parse("[2,1]")));

        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, "x.json"), pinned!.ToJsonString());
        var said = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => PinnedFile.Check("x", JsonNode.Parse("""{"a":{"b":[1,{"c":"new","d":2.50}]},"gone":true}""")!, folder.Path, write: false));
        Assert.Contains("tests/fixtures/pin/x.json: 1 value differs", said.Message);
        Assert.Contains("$.a.b[1].c: pinned \"old\", now \"new\"", said.Message);
    }

    /// <summary>K1.4, risk 3.</summary>
    [Fact]
    public void The_switch_of_the_other_fixtures_writes_no_pin_and_a_run_that_writes_one_fails()
    {
        Assert.False(PinnedFile.Writes(_ => null));
        Assert.False(PinnedFile.Writes(name => name == "WAYPOINT_UPDATE_FIXTURES" ? "1" : null));
        Assert.True(PinnedFile.Writes(name => name == PinnedFile.Switch ? "1" : null));

        using var folder = new TempFolder();
        var file = Path.Combine(folder.Path, "x.json");
        File.WriteAllText(file, "[1]");
        var others = PinnedFile.Writes(name => name == "WAYPOINT_UPDATE_FIXTURES" ? "1" : null);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => PinnedFile.Check("x", new JsonArray(2), folder.Path, others));
        Assert.Equal("[1]", File.ReadAllText(file));
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => PinnedFile.Check("x", new JsonArray(2), folder.Path, write: true));
        Assert.Equal("[\n  2\n]\n", File.ReadAllText(file));
    }

    /// <summary>Risk 3: nothing in the repository turns it on.</summary>
    [Fact]
    public void The_switch_is_off_in_the_repository()
    {
        var root = Path.GetFullPath(Path.Combine(PinnedFile.Folder, "..", "..", ".."));
        Assert.True(File.Exists(Path.Combine(root, "WayPoint.slnx")));
        string[] kinds = [".cs", ".csproj", ".props", ".targets", ".json", ".yml", ".yaml", ".ps1", ".cmd", ".sh", ".runsettings", ".editorconfig"];
        string[] left = ["bin", "obj", "node_modules", "dist", ".git", "fixtures", "design-system"];
        IEnumerable<string> Sources(string folder) => Directory.GetFiles(folder).Concat(Directory.GetDirectories(folder)
            .Where(d => !left.Contains(Path.GetFileName(d))).SelectMany(Sources));
        Assert.Equal(["PinnedFile.cs"], Sources(root).Where(f => kinds.Contains(Path.GetExtension(f)) && File.ReadAllText(f).Contains(PinnedFile.Switch))
            .Select(Path.GetFileName));
    }

    /// <summary>Every key and every text of a pin, as it reads: with a backslash written once.</summary>
    private static IEnumerable<string> Strings(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(p => Strings(p.Value).Prepend(p.Key)),
        JsonArray a => a.SelectMany(Strings),
        JsonValue v when v.TryGetValue<string>(out var text) => [text],
        _ => [],
    };

    /// <summary>
    /// The PC's temp folder, a folder or share with the user's or the PC's name, any path but an invented program's, an e-mail
    /// address. A name counts as a part of a path alone, and the PC's as a host too: it may be a common word.
    /// </summary>
    private static bool OfThisPc(string text) =>
        text.Contains(Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || text.Contains("waypoint-testrun-", StringComparison.OrdinalIgnoreCase)
        || new[] { Environment.UserName, Environment.MachineName }.Any(own => Regex.IsMatch(text, $@"(?i)[\\/]{Regex.Escape(own)}(?:[\\/]|$)"))
        || Regex.IsMatch(text, $@"(?i)//(?:[^/\s@]*@)?{Regex.Escape(Environment.MachineName)}(?![\w-])|(?<![\w.-]){Regex.Escape(Environment.MachineName)}:[0-9]{{2,5}}(?![0-9])")
        || Regex.IsMatch(text, @"(?i)(?<![a-z])[a-z]:[\\/](?!Example|/)|[\\/]Users[\\/]|/home/|[\w.]+@[\w-]+\.\w+");

    [Fact]
    public void What_is_of_this_PC_is_found_in_a_pin_and_a_common_word_is_not()
    {
        string[] own = [Path.GetTempPath() + "x.json", $@"\\{Environment.MachineName}\share", $@"D:\Example\{Environment.UserName}\x", @"C:\Program Files\x.exe",
            "it is in C:/Data", "someone@example.com",
            $"http://{Environment.MachineName}:5000/", $"http://{Environment.MachineName}.local/x", $"{Environment.MachineName.ToLowerInvariant()}:5000"];
        // Through JSON and back, as a pin is read.
        Assert.All(own, text => Assert.Contains(Strings(JsonNode.Parse(new JsonObject { ["a"] = new JsonArray(text) }.ToJsonString())), OfThisPc));
        Assert.All([Environment.UserName, $"a {Environment.UserName} b", Environment.MachineName, $"a {Environment.MachineName}: b", $"https://example.com/?a={Environment.MachineName}", @"C:\ExampleTools\x.exe", "https://example.com/x"], text => Assert.False(OfThisPc(text), text));
    }

    /// <summary>Risk 1.</summary>
    [Fact]
    public void No_pin_file_holds_anything_of_this_PC_or_a_real_flight()
    {
        Assert.NotEmpty(Files());
        Assert.All(Files(), file =>
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain(Strings(JsonNode.Parse(text)), OfThisPc);
            // A controller's position has an underscore; a flight's callsign has none.
            Assert.All(Regex.Matches(text, "\"callsign\": *(?:{\"value\": *)?\"([^\"_]*)\""), m => Assert.Equal("WPT101", m.Groups[1].Value));
            // Three letters and up to four digits is a callsign, unless it is an aircraft type or a cloud of a weather report.
            var shaped = Regex.Matches(text, @"(?<![\w{/-])(?!(?:FEW|SCT|BKN|OVC)[0-9]{3})[A-Z]{3}[0-9]{1,4}[A-Z]{0,2}(?!\w)").Select(m => m.Value);
            Assert.All(shaped.Except(WayPoint.Tests.Plugins.SimBriefPlugged.Types.Codes), said => Assert.Equal("WPT101", said));
        });
    }

    /// <summary>Risk 4.</summary>
    [Fact]
    public void No_pin_file_holds_a_secret_or_an_identifier() => Assert.All(Files(), file =>
    {
        var text = File.ReadAllText(file);
        foreach (var secret in new[] { PinnedSetupTests.Key, "MarkerKey", PinnedRun.Options, PinnedWeb.Member, PinnedRun.Pilot, "MARKERthat" })
            Assert.DoesNotContain(secret, text);
    });

    /// <summary>K1.6: the pin tests run beside the others, in no collection of a name, and no other file stands among the pins.</summary>
    [Fact]
    public void The_pin_tests_hold_nothing_back()
    {
        var classes = GetType().Assembly.GetTypes().Where(t => t.Name.StartsWith("Pinned") && t.Name.EndsWith("Tests")).ToList();
        Assert.True(classes.Count >= 5);
        Assert.All(classes, c => Assert.DoesNotContain(c.GetCustomAttributesData(), a => a.AttributeType == typeof(CollectionAttribute)));
        Assert.All(Files(), f => Assert.Equal(".json", Path.GetExtension(f)));
    }
}
