using System.Text;
using System.Text.Json.Nodes;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Plugins;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K10: an aircraft as a data file: its shape and checks, which one is used, and what it puts into a sample.</summary>
public sealed class AircraftProfileTests
{
    /// <summary>K10.6: an invented aircraft. This text and nothing else adds it.</summary>
    internal const string Example = """
        {
          "id": "example-xtwn", "name": "Example XTWN", "contract": 1,
          "match": { "icaoTypes": ["XTWN"], "titleContains": ["Example Twin"], "atcModelEquals": { "TWIN-100": "XTWN" } },
          "flapNames": ["0", "1", "2", "FULL"],
          "variables": [ { "key": "brake", "name": "L:EXAMPLE_PARK_BRAKE", "unit": "number", "min": 0, "max": 3 },
                         { "key": "pilot", "name": "L:EXAMPLE Pilot", "unit": "bool", "min": 0, "max": 1 } ],
          "readings": { "parkingBrake": { "from": "brake", "onWhen": 1, "zeroCountsAfterOne": true }, "autopilot": { "from": "pilot", "onWhen": 1, "zeroCountsAfterOne": true } },
          "notDriven": ["AUTOPILOT MASTER", "BRAKE PARKING POSITION"],
          "sources": { "flapNames": "invented" }
        }
        """;

    internal static byte[] File(Action<JsonNode>? change = null, string text = Example)
    {
        var file = JsonNode.Parse(text)!;
        change?.Invoke(file);
        return Encoding.UTF8.GetBytes(file.ToJsonString());
    }

    internal static AircraftProfile Profile(Action<JsonNode>? change = null) => AircraftCheck.Read(File(change)) is (var made, null) ? made! : throw new InvalidOperationException();

    private static string? Refused(Action<JsonNode> change) => AircraftCheck.Read(File(change)).Refused;

    // K10.1, X23 and risk 1.

    [Fact]
    public void The_whole_shape_is_read()
    {
        var p = Profile();
        Assert.Equal(("example-xtwn", "Example XTWN", "FULL", "L:EXAMPLE_PARK_BRAKE"), (p.Id, p.Name, p.FlapNames[3], p.Variables[0].Name));
        Assert.Equal((new AircraftReading("brake", 1) { ZeroCountsAfterOne = true }, "XTWN", 2, "invented"),
            (p.Readings["parkingBrake"], p.Match.AtcModelEquals["TWIN-100"], p.NotDriven.Count, p.Sources["flapNames"]));
        // As some editors save it.
        Assert.Null(AircraftCheck.Read([0xEF, 0xBB, 0xBF, .. File()]).Refused);
    }

    [Fact]
    public void A_field_it_does_not_know_a_large_file_and_too_many_entries_are_refused()
    {
        Action<JsonNode>[] unknown =
        [
            f => f["script"] = "x", f => f["match"]!["titleMatches"] = ".*", f => f["variables"]![0]!["write"] = 1, f => f["readings"]!["parkingBrake"]!["code"] = "x", f => f["Name"] = "Two",
        ];
        Assert.All(unknown, change => Assert.Equal("it has a field wayPoint doesn't know", Refused(change)));
        Assert.Equal("it is too large", AircraftCheck.Read([.. File(), .. Enumerable.Repeat((byte)' ', AircraftCheck.LargestFile)]).Refused);
        static JsonArray Many(int count, Func<int, JsonNode> one) => [.. Enumerable.Range(0, count).Select(one)];
        static JsonNode Variable(int i) => new JsonObject { ["key"] = $"v{i}", ["name"] = $"L:EXAMPLE_{i}", ["unit"] = "number", ["min"] = 0, ["max"] = 1 };
        Action<JsonNode>[] many =
        [
            f => f["match"]!["icaoTypes"] = Many(16, i => $"X{i:000}"), f => f["match"]!["titleContains"] = Many(21, i => $"Title {i}"), f => f["flapNames"] = Many(21, i => $"{i}"),
            f => f["match"]!["atcModelEquals"] = new JsonObject(Enumerable.Range(0, 21).Select(i => KeyValuePair.Create($"TWIN-{i}", (JsonNode?)"XTWN"))),
            f => (f["variables"], f["readings"]) = (Many(41, Variable), new JsonObject()), f => f["notDriven"] = Many(21, _ => "AUTOPILOT MASTER"),
        ];
        Assert.All(many, change => Assert.Equal("it has too many entries", Refused(change)));
        Assert.Null(Refused(f => (f["variables"], f["readings"]) = (Many(40, Variable), new JsonObject())));
        // The most types there may be still fit the one line of the row.
        Assert.Null(ManifestCheck.Refuse(AircraftCheck.ManifestOf(Profile(f =>
            (f["match"]!["icaoTypes"], f["match"]!["atcModelEquals"]) = (Many(15, i => $"X{i:000}"), new JsonObject())))));
    }

    [Fact]
    public void What_is_not_written_as_a_profile_is_refused()
    {
        const string wrong = "it is not written as a profile is";
        string[] texts = ["", "[]", "null", "{}", "not json", Example + "x", Example.Replace("\"contract\": 1,", ""), Example.Replace("\"contract\": 1", "\"contract\": \"1\""),
            Example.Replace("\"contract\": 1", "\"contract\": 1, \"contract\": 1"),
            // The same twice under the names a profile gives itself, and lists inside lists past the limit, also in a field it does not know.
            Example.Replace("\"TWIN-100\": \"XTWN\"", "\"TWIN-100\": \"XTWN\", \"TWIN-100\": \"XTWN\""), Example.Replace("\"flapNames\": \"invented\"", "\"flapNames\": \"invented\", \"flapNames\": \"other\""),
            Example.Replace("\"readings\": {", "\"readings\": { \"parkingBrake\": { \"from\": \"brake\", \"onWhen\": 2 },"),
            Example.Replace("[\"0\", \"1\", \"2\", \"FULL\"]", new string('[', 20) + new string(']', 20)), Example.Replace("\"contract\": 1", "\"contract\": 1, \"x\": " + new string('[', 20) + new string(']', 20)),
            Example.Replace("\"max\": 3 ", ""), "// a remark\n" + Example];
        Assert.All(texts, t => Assert.Equal(wrong, AircraftCheck.Read(Encoding.UTF8.GetBytes(t)).Refused));
        Assert.All(new Action<JsonNode>[] { f => f["flapNames"] = null, f => f["match"] = null, f => f["readings"] = null, f => f["sources"] = null }, change => Assert.Equal(wrong, Refused(change)));
    }

    [Fact]
    public void A_bad_name_unit_type_or_reading_is_refused()
    {
        void All(string why, params Action<JsonNode>[] changes) => Assert.All(changes, change => Assert.Equal(why, Refused(change)));
        All("its id is not valid", f => f["id"] = "Example", f => f["id"] = "../x");
        All("its name is not valid", f => f["name"] = "", f => f["name"] = "Two\nlines", f => f["name"] = new string('n', 41));
        All("it was made for another wayPoint", f => f["contract"] = 2);
        All("one of its types is not valid", f => f["match"]!["icaoTypes"] = new JsonArray(), f => f["match"]!["icaoTypes"]![0] = "xtwn", f => f["match"]!["icaoTypes"]![0] = " XTWN",
            f => f["match"]!["icaoTypes"]![0] = null, f => f["match"]!["icaoTypes"]![0] = "ATCCOM.AC_MODEL XTWN.0.text", f => f["match"]!["icaoTypes"]!.AsArray().Add("XTWN"));
        All("one of its titles is not valid", f => f["match"]!["titleContains"]![0] = "", f => f["match"]!["titleContains"]![0] = null, f => f["match"]!["titleContains"]![0] = new string('t', 81));
        All("one of its flap names is not valid", f => f["flapNames"]![0] = "", f => f["flapNames"]![0] = null, f => f["flapNames"]![0] = "more than twelve");
        // X8's check of a name is a profile's too.
        All("one of its variables is not valid", f => f["variables"]![0]!["name"] = "K:PARKING_BRAKES", f => f["variables"]![0]!["name"] = "1 (>L:EXAMPLE)", f => f["variables"]![0]!["name"] = "L:EXAMPLE  Two",
            f => f["variables"]![0]!["unit"] = "string", f => f["variables"]![0]!["max"] = -1, f => f["variables"]![0]!["key"] = "Two words", f => f["variables"]![1]!["key"] = "brake",
            f => f["variables"]![0]!["fixtureField"] = "height", f => f["variables"]![0] = null);
        All("one of its readings is not valid", f => f["readings"]!["doors"] = f["readings"]!["parkingBrake"]!.DeepClone(), f => f["readings"]!["parkingBrake"]!["from"] = "other",
            f => f["readings"]!["parkingBrake"]!["onWhen"] = 0, f => f["readings"]!["parkingBrake"]!["onWhen"] = 4, f => f["readings"]!["parkingBrake"] = null,
            f => f["readings"]!["parkingBrake"]!["onEveryAircraft"] = true, f => (f["readings"]!["autopilot"]!["onEveryAircraft"], f["readings"]!["autopilot"]!["zeroCountsAfterOne"]) = (true, false));
        All("it names a variable of the sim wayPoint doesn't read", f => f["notDriven"]![0] = "APU PCT RPM");
        All("one of its sources is not valid", f => f["sources"]!["flapNames"] = "two\nlines");
    }

    [Fact]
    public void A_model_text_the_core_reads_as_a_type_can_not_be_taken_over()
    {
        void Refuses(string text, string type) => Assert.Equal("one of its model texts is not valid", Refused(f => f["match"]!["atcModelEquals"] = new JsonObject { [text] = type }));
        foreach (var text in new[] { "XJET", "XTWN", "ATCCOM.AC_MODEL_XJET.0.text", "ATCCOM.AC_MODEL XJET.0.text", new string('T', 41), "TWIN\n100", "TWIN\u0007100", " TWIN-100", "" }) Refuses(text, "XTWN");
        // It stands for one of the profile's own types.
        Refuses("TWIN-100", "XJET");
        Assert.Null(Refused(f => f["match"]!["atcModelEquals"] = new JsonObject { [new string('T', 40)] = "XTWN" }));
    }

    [Fact]
    public void A_profile_is_an_aircraft_s_alone_and_reads_what_its_manifest_declares()
    {
        const string wrong = "its aircraft profile is not valid";
        var manifest = new AircraftPlugin(File()).Manifest;
        Assert.Null(ManifestCheck.Refuse(manifest));
        // No word of a plugin's own text is held against it.
        Assert.True(ManifestCheck.IsLine("Press Read again.", ManifestCheck.LongestHelp));
        Assert.Equal(wrong, ManifestCheck.Refuse(manifest with { Variables = [] }));
        Assert.Equal(wrong, ManifestCheck.Refuse(manifest with { Id = "other" }));
        Assert.Equal(wrong, ManifestCheck.Refuse(manifest with { Profile = manifest.Profile! with { FlapNames = [""] } }));
        Assert.Equal(wrong, ManifestCheck.Refuse(Manifested("example-xtwn", PluginKind.App, Capability.SimRead) with { Variables = manifest.Variables, Profile = manifest.Profile }));
        // One that is not in order is left out, and the others stand.
        var (registry, _) = Started([new AircraftPlugin(File())]);
        Assert.Equal("example-xtwn", Assert.Single(registry.Profiles.All).Id);
        var broken = Registries.Start([() => new AircraftPlugin(File(f => f["script"] = "x")), () => new AircraftPlugin(File())], _ => { });
        Assert.Equal(["it did not start (FormatException)", null], broken.All.Select(p => p.Failed));
        Assert.Equal("example-xtwn", Assert.Single(broken.Profiles.All).Id);
    }

    // Which one is used.

    [Fact]
    public void A_type_and_a_title_are_both_asked_for_and_the_title_is_the_nearer()
    {
        var byType = Profile(f => (f["id"], f["match"], f["flapNames"]) = ("by-type", new JsonObject { ["icaoTypes"] = new JsonArray("XTWN") }, new JsonArray("UP", "DOWN")));
        var both = new AircraftProfiles([byType, Profile()]);
        Assert.Equal("FULL", both.Facts("XTWN", "The example twin, blue").FlapNames![3]);
        Assert.Equal("DOWN", both.Facts("XTWN", "Another").FlapNames![1]);
        Assert.Equal("DOWN", both.Facts("XTWN", null).FlapNames![1]);
        Assert.All(new[] { "XJET", "XTW", "xtwn", "<b>XTWN</b>", "", null }, model => Assert.Null(both.Facts(model, "Example Twin").FlapNames));
    }

    /// <summary>X23, risk 2: of two that match equally none is used, and the log says so once.</summary>
    [Fact]
    public void Two_that_match_equally_give_nothing()
    {
        var two = new AircraftProfiles([Profile(), Profile(f => f["id"] = "second")]);
        var log = new List<string>();
        var reader = new AircraftReader(log.Add) { Profiles = two };
        var sample = On("XTWN") with { Declared = new Dictionary<string, double> { ["example-xtwn.brake"] = 1, ["second.brake"] = 1, ["second.pilot"] = 1 } };
        for (var i = 0; i < 3; i++)
        {
            var read = reader.Read(sample);
            Assert.Equal((null, null, null), (read.ParkingBrakeSet, read.AutopilotMaster, reader.FlapNames(read)));
        }
        Assert.Equal(["Aircraft profiles: example-xtwn (by type and title), second (by type and title). Not used, as two match equally: flapNames, parkingBrake, autopilot."], log);
        // A model text two of them say differently is no type.
        var other = Profile(f => (f["id"], f["match"]) = ("other", new JsonObject { ["icaoTypes"] = new JsonArray("XJET"), ["atcModelEquals"] = new JsonObject { ["TWIN-100"] = "XJET" } }));
        Assert.Equal(("XTWN", "TWIN-100"), (new AircraftProfiles([Profile()]).Model("TWIN-100"), new AircraftProfiles([Profile(), other]).Model("TWIN-100")));
    }

    // What is read of it.

    private static SimSample On(string? model, string? title = "Example Twin") => Support.Ground() with { AtcModel = model, AircraftTitle = title };
    private static SimSample Brake(double? value, string? model = "XTWN") =>
        On(model) with { Declared = value is { } v ? new Dictionary<string, double> { ["example-xtwn.brake"] = v } : new() };

    [Fact]
    public void A_0_says_off_only_after_the_1_of_this_flight()
    {
        var reader = new AircraftReader(null) { Profiles = new([Profile()]) };
        bool? Read(double? value) => reader.Read(Brake(value)).ParkingBrakeSet;
        Assert.Equal([null, true, false, null, null, null, false], new double?[] { 0, 1, 0, 2, 0.5, null, 0 }.Select(Read));
        reader.Forget();
        Assert.Null(Read(0));
        // The sim's own 1 counts beside it, and a 1 of the aircraft's beside the sim's silence.
        Assert.Equal((true, true), (reader.Read(Brake(0) with { ParkingBrakeSet = true }).ParkingBrakeSet, Read(1)));
        // Without the rule a 0 never says off.
        var plain = new AircraftReader(null) { Profiles = new([Profile(f => f["readings"]!["parkingBrake"]!["zeroCountsAfterOne"] = false)]) };
        Assert.Equal([true, null], new double?[] { 1, 0 }.Select(v => plain.Read(Brake(v)).ParkingBrakeSet));
    }

    [Fact]
    public void With_another_aircraft_its_values_are_dropped_and_the_tools_stay()
    {
        var reader = new AircraftReader(null) { Profiles = new([Profile()]) };
        foreach (var model in new[] { "XJET", null, "" })
        {
            var read = reader.Read(Brake(1, model).Own("gsx.boarding", 5));
            Assert.Equal((null, "gsx.boarding"), (read.ParkingBrakeSet, Assert.Single(read.Declared).Key));
        }
        Assert.Equal(true, reader.Read(Brake(1)).ParkingBrakeSet);
    }

    /// <summary>K10.6, R12: the invented aircraft in a flight, by its one file: its flap names, its autopilot, and what a new flight forgets.</summary>
    [Fact]
    public void An_aircraft_added_by_its_file_alone_is_read_in_a_flight()
    {
        using var rig = new Rig();
        rig.Session.AircraftProfiles = Started([new AircraftPlugin(File())]).Registry.Profiles;
        (object?, string?) Of(string key) => (rig.Now.Values[key].Value, rig.Now.Values[key].Reason);
        void Pilot(double value, int flaps = 3) => rig.Run(2, _ => On("TWIN-100") with { FlapsIndex = flaps, Declared = new Dictionary<string, double> { ["example-xtwn.pilot"] = value } });
        rig.Connect();
        Pilot(0);
        Assert.Equal((("FULL", null), (null, "notReported")), (Of("flapName"), Of("autopilot")));
        Pilot(1);
        Assert.Equal((true, null), Of("autopilot"));
        Pilot(0, 4);
        Assert.Equal(((null, "notReported"), (false, null)), (Of("flapName"), Of("autopilot")));
        rig.Load();
        Pilot(0);
        Assert.Equal((null, "notReported"), Of("autopilot"));
    }

    // The ones built in.

    /// <summary>K10.2, K10.3, K10.5: what each knows. Every entry says where it was read.</summary>
    [Fact]
    public void The_two_built_in_hold_what_was_seen()
    {
        var family = Support.Aircraft.All.Single(p => p.Id == "a320-family");
        Assert.Equal(["A318", "A319", "A320", "A321", "A19N", "A20N", "A21N"], family.Match.IcaoTypes);
        Assert.Equal(["0", "1", "1+F", "2", "3", "FULL"], family.FlapNames);
        Assert.Empty(family.Variables);
        var fenix = Support.Aircraft.All.Single(p => p.Id == "fenix-a320");
        Assert.Equal(("A320", 0, new PluginVariable("parkingBrakeSwitch", "L:S_MIP_PARKING_BRAKE", "number", 0, 1)), (Assert.Single(fenix.Match.IcaoTypes), fenix.Match.TitleContains.Count, Assert.Single(fenix.Variables)));
        Assert.Equal(KeyValuePair.Create("parkingBrake", new AircraftReading("parkingBrakeSwitch", 1) { OnEveryAircraft = true }), Assert.Single(fenix.Readings));
        Assert.Equal(["AUTOPILOT MASTER", "BRAKE PARKING POSITION"], fenix.NotDriven);
        // Only this one's counts on every aircraft, as before.
        Assert.Equal(["fenix-a320"], Support.Aircraft.All.Where(p => p.Readings.Values.Any(r => r.OnEveryAircraft)).Select(p => p.Id));
        Assert.All(Support.Aircraft.All, p => Assert.Empty(Entries(p).Except(p.Sources.Where(s => s.Value.Length > 0).Select(s => s.Key))));

        // The match says it goes by the type alone.
        var log = new List<string>();
        var reader = new AircraftReader(log.Add) { Profiles = Support.Aircraft };
        reader.Read(On("A320"));
        reader.Read(On("XJET"));
        const string line = "Aircraft profiles: a320-family (by type only), fenix-a320 (by type only).";
        Assert.Equal([line], log);
        // The next flight on the same aircraft says it again, once.
        reader.Read(On("A320"));
        log.Clear();
        reader.Forget();
        reader.Read(On("A320"));
        reader.Read(On("A320"));
        Assert.Equal([line], log);
    }

    /// <summary>All of a profile that is a fact, by the name its source goes under.</summary>
    internal static IEnumerable<string> Entries(AircraftProfile p) =>
        new (string Name, bool There)[] { ("icaoTypes", true), ("titleContains", !p.Match.TitleContains.IsEmpty), ("atcModelEquals", !p.Match.AtcModelEquals.IsEmpty), ("flapNames", !p.FlapNames.IsEmpty), ("notDriven", !p.NotDriven.IsEmpty) }
            .Where(e => e.There).Select(e => e.Name).Concat(p.Variables.Select(v => $"variables.{v.Key}")).Concat(p.Readings.Keys.Select(r => $"readings.{r}"));

    /// <summary>K10.4, risk 3: the same on the aircraft whose switch it is, on another and with none known.</summary>
    [Theory]
    [InlineData("A320")]
    [InlineData("XTWN")]
    [InlineData(null)]
    public void Zeros_say_nothing_and_a_1_counts_whichever_aircraft_is_loaded(string? model)
    {
        var reader = new AircraftReader(null) { Profiles = Support.Aircraft };
        var a = new SampleAssembler(Support.Declared);
        a.SetText(SimField.AtcModel, model);
        bool? Read(double at, double stock, double own)
        {
            a.Set(SimField.ParkingBrake, stock, Support.At(at));
            a.SetDeclared("fenix-a320.parkingBrakeSwitch", own, Support.At(at));
            SimSample? done = null;
            foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false, Peak: false })) done = a.Set(v.Field, 0, Support.At(at)) ?? done;
            return reader.Read(done!).ParkingBrakeSet;
        }
        Assert.Equal<bool?>([null, true, null, true, null], [Read(0, 0, 0), Read(1, 0, 1), Read(2, 0, 0), Read(3, 1, 0), Read(4, 0, 0)]);
        // The stock autopilot's 0 alone is no "off" on any of them.
        using var rig = new Rig();
        rig.Connect().Run(2, _ => Support.Ground() with { AtcModel = model, AutopilotMaster = false });
        Assert.Equal("notDriven", rig.Now.Values["autopilot"].Reason);
        rig.Run(2, _ => Support.Ground() with { AtcModel = model, AutopilotMaster = true });
        Assert.Equal(true, rig.Now.Values["autopilot"].Value);
    }

    // X24, risk 4.

    [Fact]
    public void Every_profile_is_inside_the_built_file_and_none_lies_beside_the_program()
    {
        var written = Directory.GetFiles(Path.Combine(PluginScanTests.Root(), "src", "WayPoint.Plugins", "Aircraft"), "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(written, Support.Aircraft.All.Select(p => p.Id));
        static IEnumerable<string> Loose(string folder) => Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
            .Where(f => new FileInfo(f).Length <= AircraftCheck.LargestFile && AircraftCheck.Read(System.IO.File.ReadAllBytes(f)).Profile is not null).Select(f => Path.GetFileName(f)!);
        Assert.Empty(Loose(BuildOutputTests.AppFolder()));
        Assert.Empty(Directory.EnumerateDirectories(BuildOutputTests.AppFolder(), "Aircraft", SearchOption.AllDirectories));
        // One put there is seen by this test, and is nothing to the program: it asks no folder.
        using var folder = new TempFolder();
        System.IO.File.WriteAllBytes(Path.Combine(folder.Path, "a320-family.json"), File());
        Assert.Equal(["a320-family.json"], Loose(folder.Path));
        Assert.DoesNotContain(new BuiltFile(Path.Combine(AppContext.BaseDirectory, "WayPoint.Core.dll")).Uses,
            u => u.From.Contains(".Plugins.") && u.Type is "System.IO.File" or "System.IO.Directory" or "System.IO.FileStream" && u.From.Contains("Aircraft"));
    }

    /// <summary>K10: the core holds no type of an aircraft's, no variable of its own and no flap name.</summary>
    [Fact]
    public void The_core_that_reads_the_sim_names_no_aircraft()
    {
        var core = Path.Combine(PluginScanTests.Root(), "src", "WayPoint.Core");
        var facts = Support.Aircraft.All.SelectMany(p => p.Match.IcaoTypes.Concat(p.Match.AtcModelEquals.Keys).Concat(p.Variables.Select(v => v.Name))).Append("1+F").Distinct().ToList();
        Assert.All(new[] { "Sim", "Plugins", "Session" }.SelectMany(f => Directory.EnumerateFiles(Path.Combine(core, f), "*.cs", SearchOption.AllDirectories)),
            f => Assert.DoesNotContain(facts, fact => System.IO.File.ReadAllText(f).Contains(fact, StringComparison.Ordinal)));
    }

    // K10.7.

    [Fact]
    public void Each_is_shown_with_its_types_and_what_it_reads_and_nothing_to_press()
    {
        var (registry, _) = Started([.. BuiltIn.All.Select(make => make()).Where(p => p.Manifest.Kind == PluginKind.Aircraft), new AircraftPlugin(File())]);
        var shown = registry.All.Select(p => (p.Id, p.Manifest!.Benefit, Reads: Assert.Single(p.Manifest.Settings))).ToDictionary(p => p.Id);
        Assert.Equal(("Types: A318, A319, A320, A321, A19N, A20N, A21N", "flap names."), (shown["a320-family"].Benefit, shown["a320-family"].Reads.Words));
        Assert.Equal(("Types: A320", "parking brake from the aircraft's own switch."), (shown["fenix-a320"].Benefit, shown["fenix-a320"].Reads.Words));
        Assert.Equal("flap names; parking brake from the aircraft's own switch; autopilot from the aircraft's own switch.", shown["example-xtwn"].Reads.Words);
        Assert.All(shown.Values, s => Assert.Equal(("Reads", SettingKind.Info, null, null), (s.Reads.Label, s.Reads.Kind, s.Reads.Saved, s.Reads.Link)));
        Assert.All(PluginCatalogue.Of(registry).Plugins, p => Assert.Equal((PluginGroup.Aircraft, PluginState.On, null), (p.Group!.Value, p.State, p.Ticked)));
    }
}
