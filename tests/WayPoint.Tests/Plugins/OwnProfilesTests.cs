using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Reset;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Plugins;

namespace WayPoint.Tests.Plugins;

/// <summary>K28: the files the pilot puts into wayPoint's own folder: which are read, what they may hold, and which count.</summary>
public sealed class OwnProfilesTests : IDisposable
{
    /// <summary>The one of the README, word for word: what is shown there is taken here.</summary>
    internal static readonly string Example = FromReadme();

    private readonly TempFolder _data = new();
    private readonly PluginRegistry _builtIn = PluginRegistry.Start(BuiltIn.All, _ => { });
    private readonly OwnProfiles _own;

    public OwnProfilesTests()
    {
        _own = new(_data.Path, _builtIn);
        Directory.CreateDirectory(_own.Folder);
    }

    public void Dispose() => _data.Dispose();

    private static string FromReadme()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at.FullName, "src", "README.md"))) at = at.Parent!;
        var text = File.ReadAllText(Path.Combine(at.FullName, "src", "README.md")).ReplaceLineEndings("\n");
        var from = text.IndexOf("```json\n{\n  \"id\": \"example-xtwn\"", StringComparison.Ordinal) + "```json\n".Length;
        return text[from..text.IndexOf("```", from, StringComparison.Ordinal)];
    }

    internal static string Changed(Action<JsonNode> change)
    {
        var file = JsonNode.Parse(Example)!;
        change(file);
        return file.ToJsonString();
    }

    private void Put(string name, string text) => File.WriteAllText(Path.Combine(_own.Folder, name), text);

    private List<(string Name, string? Refused)> Look()
    {
        _own.Read();
        return _own.Files.Select(f => (f.Name, f.Refused)).ToList();
    }

    private IReadOnlyList<OwnProfileOn> All => _own.Files.Where(f => f.Profile is not null).Select(f => new OwnProfileOn(f.File, f.Profile!.Own!)).ToList();

    private AircraftProfiles With()
    {
        Look();
        _own.Use(All);
        return new([.. _builtIn.Profiles.All, .. _own.InUse]);
    }

    /// <summary>K28.1: a built-in's shape and checks; no folder and an empty one are the same nothing.</summary>
    [Fact]
    public void The_example_of_the_README_is_taken_and_no_folder_is_no_fault()
    {
        Put("example.json", Example);
        Assert.Equal([("Example XTWN", null)], Look());
        var file = Assert.Single(_own.Files);
        Assert.Equal(("example-xtwn", "example.json", 64), (file.Id, file.File, file.Profile!.Own!.Length));
        File.Delete(Path.Combine(_own.Folder, "example.json"));
        Assert.Empty(Look());
        Directory.Delete(_own.Folder);
        Assert.Empty(Look());
        Assert.False(Directory.Exists(_own.Folder));
    }

    /// <summary>K28.1, K28.4, K28.5: each with its plain reason, and none left out of the list.</summary>
    [Fact]
    public void What_a_pilots_file_may_not_hold_is_refused_by_name()
    {
        (string Reason, Action<JsonNode> Change)[] wrong =
        [
            ("it has atcModelEquals, which only wayPoint's own profiles may have", f => f["match"]!["atcModelEquals"] = new JsonObject { ["TWIN-100"] = "XTWN" }),
            ("it has atcModelEquals, which only wayPoint's own profiles may have", f => f["match"]!["atcModelEquals"] = new JsonObject()),
            ("it has notDriven, which only wayPoint's own profiles may have", f => f["notDriven"] = new JsonArray("AUTOPILOT MASTER")),
            ("it has notDriven, which only wayPoint's own profiles may have", f => f["notDriven"] = new JsonArray()),
            ("it has noteChanges, which only wayPoint's own profiles may have", f => f["noteChanges"] = true),
            ("it has noteChanges, which only wayPoint's own profiles may have", f => f["noteChanges"] = false),
            ("it has onEveryAircraft, which only wayPoint's own profiles may have", f => f["readings"]!["autopilot"]!["onEveryAircraft"] = false),
            ("it has onEveryAircraft, which only wayPoint's own profiles may have",
                f => f["readings"]!["parkingBrake"] = new JsonObject { ["from"] = "brake", ["onWhen"] = 1, ["onEveryAircraft"] = true }),
            // No file can say it is one of the pilot's, or whose hash it has; nor bring what only a program has.
            .. new[] { "own", "yours", "script", "role", "sites", "settings", "actions", "capabilities", "program" }
                .Select(field => ("it has a field wayPoint doesn't know", (Action<JsonNode>)(f => f[field] = "x"))),
            ("it was made for another wayPoint", f => f["contract"] = 99),
        ];
        Assert.All(wrong, w =>
        {
            Put("one.json", Changed(w.Change));
            Assert.Equal([("one.json", w.Reason)], Look());
        });
        Put("one.json", "{");
        Assert.Equal([("one.json", "it is not written as a profile is")], Look());
    }

    /// <summary>Risk 1: the id or the name of a built-in, however it is written, and an id twice.</summary>
    [Fact]
    public void One_that_passes_for_a_built_in_or_for_another_is_refused()
    {
        Assert.All(_builtIn.All, p =>
        {
            Put("one.json", Changed(f => f["id"] = p.Id));
            Assert.Equal([("one.json", "it has the id of one of wayPoint's own")], Look());
            Put("one.json", Changed(f => f["name"] = p.Name));
            Assert.Equal([("one.json", "it has the name of one of wayPoint's own")], Look());
        });
        foreach (var name in new[] { "fenix a320", "Fenix  A320", "Fenix-A320", "Ｆenix A320" })
        {
            Put("one.json", Changed(f => f["name"] = name));
            Assert.NotNull(Assert.Single(Look()).Refused);
        }
        Put("one.json", Example);
        Put("two.json", Changed(f => f["name"] = "Another"));
        Assert.Equal([("Example XTWN", null), ("two.json", "another file of yours has its id")], Look());
        // Whatever name it gives itself, the row says whose it is.
        var row = PluginCatalogue.Of(_builtIn, own: _own.Files.Select(f => (f, true))).Plugins.TakeLast(2).ToList();
        Assert.All(row, r => Assert.True(r.Yours));
        Assert.Equal((PluginState.On, PluginState.NotUsed, "Another file of yours has its id."), (row[0].State, row[1].State, row[1].Reason));
    }

    /// <summary>Risk 2: only a plain .json that stands in the folder itself is read.</summary>
    [Fact]
    public void A_link_a_sub_folder_another_ending_an_odd_name_and_a_large_file_are_not_read()
    {
        using var away = new TempFolder();
        var outside = Path.Combine(away.Path, "outside.json");
        File.WriteAllText(outside, Example);
        Directory.CreateDirectory(Path.Combine(_own.Folder, "deeper.json"));
        File.WriteAllText(Path.Combine(_own.Folder, "deeper.json", "in.json"), Example);
        Put("example.txt", Example);
        Put("example.json.bak", Example);
        Assert.Empty(Look());

        foreach (var odd in new[] { "a..b.json", "..json", "ünal.json", "a;b.json", "%TEMP%.json", new string('x', 70) + ".json" }) Put(odd, Example);
        using (var large = File.Create(Path.Combine(_own.Folder, "large.json"))) large.SetLength(10 * 1024 * 1024);
        Assert.Equal([.. Enumerable.Repeat(("A file with an odd name", (string?)"its file name is too long or has signs wayPoint doesn't take"), 6).Append(("large.json", "it is too large"))],
            Look().OrderBy(f => f.Name, StringComparer.Ordinal));
        foreach (var file in Directory.GetFiles(_own.Folder)) File.Delete(file);

        // A folder that leads elsewhere, in the place of the folder itself: a junction needs no rights of its own.
        Directory.Delete(_own.Folder, true);
        using (var made = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{_own.Folder}\" \"{away.Path}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!) made.WaitForExit();
        Assert.True(File.Exists(Path.Combine(_own.Folder, "outside.json")));
        Assert.Equal([("Your profiles folder", "it is a link, which wayPoint doesn't follow")], Look());
        Directory.Delete(_own.Folder);
        Assert.True(File.Exists(outside));
    }

    /// <summary>Risk 2: a link to a file. Windows lets only some accounts make one.</summary>
    [Fact]
    public void A_link_to_a_file_is_not_followed()
    {
        using var away = new TempFolder();
        var outside = Path.Combine(away.Path, "outside.json");
        File.WriteAllText(outside, Example);
        try { File.CreateSymbolicLink(Path.Combine(_own.Folder, "link.json"), outside); }
        catch (IOException e)
        {
            Console.WriteLine($"Not tested here, as this Windows account may not make a link to a file: {e.GetType().Name}");
            return;
        }
        Assert.Equal([("link.json", "it is a link, which wayPoint doesn't follow")], Look());
    }

    /// <summary>K28.1: the first 20 by name; the rest are told of, not read.</summary>
    [Fact]
    public void At_most_20_files_are_read()
    {
        for (var i = 0; i < 22; i++) Put($"p{i:00}.json", Changed(f => (f["id"], f["name"]) = ($"example-{i}", $"Example {i}")));
        var read = Look();
        Assert.Equal(21, read.Count);
        Assert.Equal(("Example 19", null), read[19]);
        Assert.Equal(("2 more files", "wayPoint reads at most 20 profiles, the first ones by name"), read[20]);
    }

    /// <summary>Risk 4, X8: the pilot's share the room one plugin has with all that is built in.</summary>
    [Fact]
    public void Together_they_ask_the_sim_for_no_more_than_the_limit()
    {
        var room = ManifestCheck.MostVariables - _builtIn.Variables.Count;
        static JsonArray Many(int count) =>
            [.. Enumerable.Range(0, count).Select(i => (JsonNode)new JsonObject { ["key"] = $"v{i}", ["name"] = $"L:EXAMPLE_{i}", ["unit"] = "number", ["min"] = 0, ["max"] = 1 })];
        void File(string name, int variables) => Put(name + ".json", Changed(f => (f["id"], f["name"], f["variables"], f["readings"]) = (name, name, Many(variables), new JsonObject())));
        File("example-a", room - 1);
        File("example-b", 2);
        File("example-c", 1);
        Look();
        _own.Use([All[0]]);
        Assert.Equal((true, false, true), (_own.Fits(_own.Files[0].Profile!), _own.Fits(_own.Files[1].Profile!), _own.Fits(_own.Files[2].Profile!)));
        // Also where a settings file says all three.
        _own.Use(All);
        Assert.Equal(["example-a", "example-c"], _own.InUse.Select(p => p.Id));
        Assert.Equal(ManifestCheck.MostVariables, _builtIn.Variables.Count + _own.Variables.Count);
    }

    /// <summary>K28.2, risk 3: what is on is these bytes and no others.</summary>
    [Fact]
    public void It_counts_only_while_switched_on_and_unchanged()
    {
        Put("example.json", Example);
        Look();
        Assert.False(_own.Use(null));
        Assert.Empty(_own.InUse);
        var on = All;
        Assert.True(_own.Use(on));
        Assert.False(_own.Use(on));
        Assert.Equal("FULL", new AircraftProfiles(_own.InUse).Facts("XTWN", "Example Twin").FlapNames![3]);
        // One sign more, that says nothing: still another file.
        Put("example.json", Example + " ");
        Look();
        Assert.True(_own.Use(on));
        Assert.Empty(_own.InUse);
        // The same under another name is another file too, and as it was it counts again.
        Put("example.json", Example);
        Look();
        _own.Use(on);
        Assert.Single(_own.InUse);
        File.Move(Path.Combine(_own.Folder, "example.json"), Path.Combine(_own.Folder, "other.json"));
        Look();
        _own.Use(on);
        Assert.Empty(_own.InUse);
    }

    /// <summary>K28.2: the sim goes on sending what it was asked for before the file changed: that is nobody's.</summary>
    [Fact]
    public void A_changed_file_never_reads_the_values_of_the_one_before()
    {
        Put("example.json", Example);
        With();
        var before = _own.Variables[0].Key;
        Put("example.json", Changed(f => f["variables"]![0]!["name"] = "L:EXAMPLE_OTHER"));
        var changed = With();
        Assert.NotEqual(before, _own.Variables[0].Key);
        SimSample Sample(string key) => Support.Ground() with { AtcModel = "XTWN", AircraftTitle = "Example Twin", Declared = new Dictionary<string, double> { [key] = 1 } };
        Assert.Equal((null, true), (new AircraftReader(null) { Profiles = changed }.Read(Sample(before)).ParkingBrakeSet,
            new AircraftReader(null) { Profiles = changed }.Read(Sample(_own.Variables[0].Key)).ParkingBrakeSet));
    }

    /// <summary>K28.3, risk 1: an A320 file of the pilot's, nearer by its title, takes away and changes nothing; what is missing it adds.</summary>
    [Fact]
    public void A_built_in_always_wins_and_is_never_blanked()
    {
        void A320(bool title) => Put("mine.json", Changed(f => (f["match"], f["flapNames"]) =
            (new JsonObject { ["icaoTypes"] = new JsonArray("A320"), ["titleContains"] = title ? new JsonArray("Example") : new JsonArray() }, new JsonArray("UP", "DOWN"))));
        foreach (var title in new[] { true, false })
        {
            A320(title);
            var profiles = With();
            Assert.Single(_own.InUse);
            Assert.Equal(["0", "1", "1+F", "2", "3", "FULL"], profiles.Facts("A320", "Example").FlapNames!);
            var brake = _own.Variables[0].Key;
            var pilot = _own.Variables[1].Key;
            SimSample On(string key) => Support.Ground() with { AtcModel = "A320", AircraftTitle = "Example", Declared = new Dictionary<string, double> { [key] = 1 } };
            // The parking brake is read by a built-in; the autopilot by none.
            Assert.NotEqual(true, new AircraftReader(null) { Profiles = profiles }.Read(On(brake)).ParkingBrakeSet);
            Assert.Equal(true, new AircraftReader(null) { Profiles = profiles }.Read(On(pilot)).AutopilotMaster);
        }
        // Two of the pilot's that match equally give nothing, as two built in.
        Put("mine.json", Example);
        Put("second.json", Changed(f => (f["id"], f["name"]) = ("second", "Second")));
        Assert.Null(With().Facts("XTWN", "Example Twin").FlapNames);
    }

    /// <summary>K28.7, risk 8: the files stay with Reset settings, go with Erase everything, and the copy holds them.</summary>
    [Fact]
    public void A_reset_treats_the_folder_as_its_outline_says()
    {
        Put("example.json", Example);
        const string line = "The aircraft profiles you added";
        Assert.DoesNotContain(line, FolderReset.Outline(ResetKind.Settings).Goes);
        Assert.Equal(line, FolderReset.Outline(ResetKind.Everything).Goes[^1]);
        var settings = new JsonSettingsStore(_data.Path, _ => { });
        Look();
        Assert.True(settings.Save(SetupSettings.Empty with { OwnProfiles = All }));
        Assert.Equal(All, new JsonSettingsStore(_data.Path, _ => { }).Load()!.OwnProfiles);
        using (var away = new TempFolder())
        {
            var zip = Path.Combine(away.Path, "copy.zip");
            new FolderReset(_data.Path).SaveCopy(zip);
            using var copy = System.IO.Compression.ZipFile.OpenRead(zip);
            Assert.NotNull(copy.GetEntry("profiles/example.json"));
        }
        new FolderReset(_data.Path).Run(ResetKind.Settings);
        Look();
        Assert.Single(All);
        Assert.False(_own.Use(new JsonSettingsStore(_data.Path, _ => { }).Load()!.OwnProfiles));
        new FolderReset(_data.Path).Run(ResetKind.Everything);
        Assert.False(Directory.Exists(_own.Folder));
    }

    /// <summary>With no profile on, the settings file has no word of them.</summary>
    [Fact]
    public void The_settings_file_names_them_only_once_one_is_on()
    {
        string Written(SetupSettings s)
        {
            Assert.True(new JsonSettingsStore(_data.Path, _ => { }).Save(s));
            return File.ReadAllText(Path.Combine(_data.Path, "settings.json"));
        }
        Assert.DoesNotContain("ownProfiles", Written(SetupSettings.Empty), StringComparison.OrdinalIgnoreCase);
        var on = JsonDocument.Parse(Written(SetupSettings.Empty with { OwnProfiles = [new("example.json", new string('A', 64))] })).RootElement.GetProperty("ownProfiles")[0];
        Assert.Equal(["file", "sha256"], on.EnumerateObject().Select(p => p.Name));
        Assert.DoesNotContain("ownProfiles", WayPoint.App.SavedSettings.Names);
    }
}
