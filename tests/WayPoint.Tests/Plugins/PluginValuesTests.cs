using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Plugins;

namespace WayPoint.Tests.Plugins;

/// <summary>K24.3 and risk 1: the settings file of 1.0.12 read and written through what the plugins declare. No switch comes on by it.</summary>
public sealed class PluginValuesTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];
    public void Dispose() => _folder.Dispose();

    private string File_ => Path.Combine(_folder.Path, "settings.json");
    private JsonSettingsStore Store() => new(_folder.Path, _log.Add);
    private static readonly string[] Switches = ["makePlan", "bookForMe", "handlePegasus", "submitReport", "fileForMe", "connectForMe", "simBriefInBrowser"];

    /// <summary>As 1.0.12 wrote it, every name of a plugin's in it.</summary>
    private static JsonObject Of1012(bool on) => JsonNode.Parse($$"""
        {"stored":true,"finishedLater":false,"scenarios":["vamsysVatsim"],"tools":{"gsx":true,"vpilot":{{(on ? "true" : "false")}},"pegasus":{{(on ? "true" : "false")}}},
         "simBrief":{"kind":"username","value":"example-pilot","masked":"e…13"},"simBriefSkipped":false,"proof":null,"lastScenario":null,"lastScenarioAt":null,
         "vatsim":{"value":"9000001","masked":"…7"},"vatsimSkipped":false,"airline":{"address":"https://airline.example"},"airlineSkipped":false,
         "closeTools":true,"keepOpen":null,"startTools":true,"dontStart":null,"keepOnTop":false,"apps":null,"wallpaper":null,"defaults":4,"fr24Ceiling":7,
         {{string.Join(",", Switches.Select(s => $"\"{s}\":{(on ? "true" : "false")}"))}}}
        """)!.AsObject();

    private void Put(JsonNode file) => File.WriteAllText(File_, file.ToJsonString());

    private static bool On(SetupSettings s, string saved, PluginRegistry? plugins = null)
    {
        var all = (plugins ?? BuiltIns).All.Select(p => p.Manifest).OfType<PluginManifest>().Append(null);
        return all.Any(m => m?.Settings.Find(x => x.Saved == saved) is { Use: { } use } && s.Of(m).On(use));
    }

    private static readonly PluginRegistry BuiltIns = Registries.Start(BuiltIn.All, _ => { });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_switch_reads_as_the_wayPoint_before_left_it_and_every_name_stays(bool on)
    {
        var before = Of1012(on);
        Put(before);
        var read = Store().Load()!.WithDefaults(BuiltIns.Programs);
        Assert.All(Switches, s => Assert.Equal((s, on), (s, On(read, s))));
        Assert.Equal(("example-pilot", "9000001", "https://airline.example"), (read.Of(BuiltIns.Find("simbrief")!.Manifest).Account, read.Of(BuiltIns.Find("vatsim")!.Manifest).Account, read.Of(BuiltIns.Find("vamsys")!.Manifest).Account));
        Assert.True(Store().Save(read));
        var after = JsonNode.Parse(File.ReadAllText(File_))!.AsObject();
        Assert.All(before, p => Assert.True(JsonNode.DeepEquals(p.Value, after[p.Key]), p.Key));
        Assert.False(after.ContainsKey("ofPlugins"));
    }

    /// <summary>Each switch by itself: it is written under its own name, and nothing else of the file changes.</summary>
    [Fact]
    public async Task A_plugin_writes_its_own_setting_alone()
    {
        foreach (var name in Switches.Where(s => s != "submitReport"))
        {
            Put(Of1012(true));
            var setup = new SetupService(Store(), new PlanReader(null!), new FixedProgramDetector(Support.Programs));
            var (plugin, setting) = BuiltIns.All.SelectMany(p => p.Manifest!.Settings.Select(s => (p.Manifest, s))).Single(x => x.s.Saved == name);
            Assert.Equal(SetupResult.Ok, await setup.SaveAsync(plugin, setting, false, setup.View().Version));
            var now = JsonNode.Parse(File.ReadAllText(File_))!.AsObject();
            Assert.False(now[name]!.GetValue<bool>());
            Assert.All(Switches.Where(s => s != name), s => Assert.True(now[s]!.GetValue<bool>(), $"{name} took {s}"));
            // Another plugin's, or a value of another kind, changes nothing.
            Assert.Equal(SetupResult.BadValue, await setup.SaveAsync(plugin, setting, "true", setup.View().Version));
            Assert.Equal(now.ToJsonString(), JsonNode.Parse(File.ReadAllText(File_))!.ToJsonString());
        }
    }

    private static readonly JsonSerializerOptions Then1012 = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// The two that came with 1.0.4 are on in a file from before it, as 1.0.12 read them: such a file has no such names, whatever its count
    /// of defaults, and a pilot who never touched the settings since must not lose the filing without a word. A name that is there says
    /// what the pilot chose: broken, it is off.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_file_from_before_filing_and_connecting_reads_as_in_1_0_12(int? defaults)
    {
        string[] two = ["fileForMe", "connectForMe"];
        foreach (var gone in new[] { two, two[..1], two[1..] })
        {
            var file = Of1012(true);
            foreach (var name in gone) file.Remove(name);
            // Off where it is still there, so that each is seen to be read by itself; a count that is lost beside one of them is another case.
            foreach (var name in two.Except(gone)) file[name] = false;
            if (defaults is null && gone.Length < 2) continue;
            if (defaults is { } n) file["defaults"] = n;
            else file.Remove("defaults");
            Put(file);
            // 1.0.12 gave the text to the serializer as it was, and then the same defaults.
            var then = JsonSerializer.Deserialize<SetupSettings>(file.ToJsonString(), Then1012)!.WithDefaults(BuiltIns.Programs);
            var read = Store().Load()!.WithDefaults(BuiltIns.Programs);
            Assert.All(gone, name => Assert.True(On(read, name), name));
            Assert.Equal(Switches.Select(s => (s, On(then, s))), Switches.Select(s => (s, On(read, s))));

            foreach (var name in gone) file[name] = "true";
            Put(file);
            read = Store().Load()!.WithDefaults(BuiltIns.Programs);
            Assert.All(gone, name => Assert.False(On(read, name), name));
        }
        Assert.Empty(_log);
    }

    /// <summary>A value that is not there is as it always was, and one that is no yes or no is off; the rest of the file stands.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("\"true\"")]
    [InlineData("1")]
    [InlineData("{}")]
    [InlineData("[true]")]
    public void A_missing_or_broken_switch_takes_nothing_else_down(string? broken)
    {
        foreach (var name in Switches)
        {
            var file = Of1012(true);
            if (broken is null) file.Remove(name);
            else file[name] = JsonNode.Parse(broken);
            Put(file);
            var read = Store().Load()!.WithDefaults(BuiltIns.Programs);
            Assert.Equal((name, broken is null && name is ("fileForMe" or "connectForMe")), (name, On(read, name)));
            Assert.Equal((true, "example-pilot", 7), (read.Stored, read.Planner?.Value, read.CreditCeiling));
            Assert.All(Switches.Where(s => s != name && !(name == "handlePegasus" && s == "submitReport")), s => Assert.True(On(read, s), $"{name} took {s}"));
        }
        Assert.Empty(_log);
    }

    /// <summary>Whatever else is broken, what the pilot had off is off.</summary>
    [Theory]
    [InlineData("defaults", null)]
    [InlineData("defaults", "\"4\"")]
    [InlineData("defaults", "null")]
    [InlineData("defaults", "4.5")]
    [InlineData("keepAwake", "\"x\"")]
    [InlineData("scenarios", "null")]
    [InlineData("tools", "7")]
    [InlineData("simBrief", "7")]
    [InlineData("ofPlugins", "7")]
    public void Off_stays_off_when_another_value_is_broken(string name, string? broken)
    {
        var file = Of1012(false);
        if (broken is null) file.Remove(name);
        else file[name] = JsonNode.Parse(broken);
        Put(file);
        var read = Store().Load()!.WithDefaults(BuiltIns.Programs);
        Assert.All(Switches, s => Assert.False(On(read, s), s));
        // A second start, and with what was saved then.
        Assert.True(Store().Save(read));
        Assert.All(Switches, s => Assert.False(On(Store().Load()!.WithDefaults(BuiltIns.Programs), s), s));
    }

    [Theory]
    [InlineData("\"5\"")]
    [InlineData("null")]
    [InlineData("99999999999")]
    public void A_broken_ceiling_spends_nothing(string broken)
    {
        var file = Of1012(true);
        file["fr24Ceiling"] = JsonNode.Parse(broken);
        Put(file);
        Assert.Equal((0, true), (Store().Load()!.CreditCeiling, Store().Load()!.Stored));
    }

    /// <summary>Refused, failed or not there: nothing of it is on, its values stay in the file, and they are as they were when it is back.</summary>
    [Theory]
    [InlineData("missing", false)]
    [InlineData("missing", true)]
    [InlineData("refused", false)]
    [InlineData("refused", true)]
    [InlineData("failed", false)]
    [InlineData("failed", true)]
    public async Task With_a_plugin_out_its_switches_are_kept_and_none_comes_on(string how, bool on)
    {
        foreach (var id in new[] { "vamsys", "simbrief", "vatsim", "vpilot", "pegasus" })
        {
            var all = BuiltIn.All.Where(make => how != "missing" || make().Manifest.Id != id).Select(make => (Func<IPlugin>)(() => make() is var p && p.Manifest.Id == id
                ? how == "refused" ? new TestPlugin(p.Manifest with { Contract = PluginManifest.CurrentContract + 1 }) : new TestPlugin(p.Manifest, start: _ => throw new InvalidOperationException()) : p));
            var without = Registries.Start(all, _ => { });
            Assert.Equal(how == "missing", without.Find(id) is null);
            Assert.False(how == "failed" && without.Find(id)!.Failed is null);
            Put(Of1012(on));
            var found = new Detected(without.Programs);
            var setup = new SetupService(Store(), new PlanReader(null!), found);
            var its = BuiltIns.Find(id)!.Manifest!.Settings.Where(s => s.Use is not null).Select(s => s.Saved!).ToList();
            if (how != "failed") Assert.All(its, s => Assert.False(On(setup.Settings, s, without), s));
            // The pilot saves this and that meanwhile, the ticks of the programs too.
            Assert.Equal(SetupResult.Ok, await setup.ToolsAsync([.. found.Programs.All.Where(p => on && p != ProgramList.Sim)], setup.View().Version));
            Assert.Equal(SetupResult.Ok, await setup.StartingAsync(false, setup.View().Version));
            Assert.Equal(SetupResult.Ok, await setup.StartingToolAsync("activeSky", true, setup.View().Version));
            // It is back.
            var back = new SetupService(Store(), new PlanReader(null!), new Detected(BuiltIns.Programs));
            Assert.All(Switches, s => Assert.Equal((id, s, on), (id, s, On(back.Settings, s))));
            Assert.All(new[] { "vpilot", "pegasus" }, p => Assert.Equal((id, p, on), (id, p, back.Settings.Tools[p])));
        }
    }

    private sealed class Detected(ProgramList programs) : IProgramDetector
    {
        public ProgramList Programs => programs;
        public IReadOnlyList<DetectedTool> Detect() => [.. programs.All.Select(p => new DetectedTool(p, true, null))];
        public string? Executable(string tool) => null;
    }

    private static PluginManifest Newer(params PluginSetting[] settings) => TestPlugin.Manifested("example", PluginKind.Network) with { Settings = [.. settings] };

    /// <summary>A later plugin's own: off until the pilot says so, and gone after a wayPoint that did not know it wrote the file.</summary>
    [Fact]
    public void What_a_later_plugin_saves_is_beside_the_old_names_and_off_until_it_is_saved()
    {
        PluginSetting id = new("id", SettingKind.Account, "ID") { Saved = "exampleId", Shapes = [new(ShapeKind.Word, 6, 6)] },
            file = new("file", SettingKind.Switch, "File") { Saved = "exampleFile", Use = SettingUse.File }, limit = new("limit", SettingKind.Number, "Limit") { Saved = "exampleLimit", Min = 0, Max = 9 };
        var plugin = Newer(id, file, limit);
        Put(Of1012(true));
        var s = Store().Load()!;
        Assert.Equal((false, true, null), (s.Of(plugin).On(SettingUse.File), s.Of(plugin).Lacks, s.Of(plugin).Account));
        s = s.Of(plugin).With(file, true)!.Of(plugin).With(id, " AB1234 ")!.Of(plugin).With(limit, 3)!;
        Assert.Null(s.Of(plugin).With(limit, 10));
        Assert.Null(s.Of(plugin).With(id, "a"));
        Assert.True(Store().Save(s));
        var read = Store().Load()!;
        Assert.Equal((true, false, "AB1234", 3), (read.Of(plugin).On(SettingUse.File), read.Of(plugin).Lacks, read.Of(plugin).Account, read.Of(plugin).Of(limit)));
        Assert.True(On(read, "fileForMe"));
        // 1.0.12 wrote the file: it keeps the names it knows.
        var old = JsonNode.Parse(File.ReadAllText(File_))!.AsObject();
        old.Remove("ofPlugins");
        Put(old);
        Assert.False(Store().Load()!.Of(plugin).On(SettingUse.File));
        // A value of another kind is no yes.
        old["ofPlugins"] = JsonNode.Parse("""{"exampleFile":"true","exampleId":7}""");
        Put(old);
        Assert.Equal((false, null), (Store().Load()!.Of(plugin).On(SettingUse.File), Store().Load()!.Of(plugin).Account));
    }

    [Fact]
    public void A_name_that_is_not_the_plugin_s_own_gives_nothing_and_takes_nothing()
    {
        foreach (var name in new[] { "stored", "backUp", "ofPlugins", "anotherFile" })
        {
            PluginSetting mine = new("mine", SettingKind.Switch, "Mine") { Saved = name, Use = SettingUse.File };
            Assert.False(SetupSettings.Empty.Of(Newer(mine)).On(SettingUse.File));
            Assert.Null(SetupSettings.Empty.Of(Newer(mine)).With(mine, true));
        }
        Assert.All(new[] { "backUp", "tools" }, name => Assert.False(PluginNames.May(TestPlugin.Manifested(name[..4].ToLowerInvariant()), name)));
    }

    /// <summary>One that stands under another is on with it alone, and is not switched on while that is off.</summary>
    [Fact]
    public void The_report_is_sent_only_while_the_tracker_is_handled()
    {
        var pegasus = BuiltIns.Find("pegasus")!.Manifest!;
        var (handle, submit) = (pegasus.Settings.Find(s => s.Use == SettingUse.Handle)!, pegasus.Settings.Find(s => s.Use == SettingUse.Submit)!);
        var both = SetupSettings.Empty;
        Assert.True(both.Of(pegasus).On(SettingUse.Submit));
        var off = both.Of(pegasus).With(handle, false)!;
        Assert.Equal((false, false, true), (off.Of(pegasus).On(SettingUse.Submit), off.Of(pegasus).Shown(submit), off.SubmitReport));
        Assert.False(off.Of(pegasus).With(submit, true)!.SubmitReport);
        Assert.Equal((false, false), (off.Of(null).On(SettingUse.Submit), both.Of(null).On(SettingUse.Handle)));
    }

    [Fact]
    public void A_manifest_with_a_switch_that_leads_nowhere_is_refused()
    {
        PluginSetting on = new("on", SettingKind.Switch, "On") { Saved = "exampleOn", Use = SettingUse.File }, two = new("two", SettingKind.Switch, "Two") { Saved = "exampleTwo" };
        string? Refused(params PluginSetting[] settings) => Registries.Start([() => new TestPlugin(Newer(settings))], _ => { }).All[0].Failed;
        Assert.Null(Refused(on, two with { Under = "on" }));
        Assert.All(new PluginSetting[][]
        {
            [on, two with { Use = SettingUse.File }], [on, two with { Use = (SettingUse)99 }], [on, two with { Under = "gone" }], [two with { Under = "two" }],
            [on with { Under = "two" }, two with { Under = "on" }],
            [new("id", SettingKind.Account, "ID") { Saved = "exampleId", Shapes = [new(ShapeKind.Word, 1, 6)], Use = SettingUse.File }],
        }, s => Assert.Equal("it declares a switch that is not valid", Refused(s)));
    }
}
