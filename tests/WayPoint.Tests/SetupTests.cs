using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class SetupTests : IDisposable
{
    [Fact]
    public void Settings_without_apps_open_and_keep_everything()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"),
            """{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true},"keepOnTop":true}""");
        var read = new JsonSettingsStore(_folder.Path, _ => { }).Load()!;
        Assert.Null(read.Apps);
        Assert.Equal((true, true, "justFly"), (read.Stored, read.KeepOnTop, read.Scenarios.Single()));
    }

    [Fact]
    public void Phone_access_is_off_when_the_file_never_mentions_it()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"), """{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{}}""");
        var read = new JsonSettingsStore(_folder.Path, _ => { }).Load()!;
        Assert.False(read.PhoneAccess);
        Assert.Null(read.PhoneAddress);
        Assert.False(SetupSettings.Unread.PhoneAccess);
        Assert.False(SetupSettings.Empty.PhoneAccess);
    }

    [Fact]
    public void Phone_access_and_address_round_trip()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(Plans.Setup with { PhoneAccess = true, PhoneAddress = "192.168.0.20" }));
        var read = store.Load()!;
        Assert.Equal((true, "192.168.0.20"), (read.PhoneAccess, read.PhoneAddress));
    }

    [Fact]
    public void Apps_go_round_and_an_incomplete_one_is_dropped_with_the_rest_kept()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        var app = new WayPoint.Core.Apps.PilotApp("volanta", "Volanta", @"C:\Invented\Volanta.exe", "ab", true,
            WayPoint.Core.Apps.AppMoment.BeforeSim, true);
        Assert.True(store.Save(Plans.Setup with { Apps = [app, app with { Id = "" }, app with { Path = "" }, app with { Sha256 = "" }] }));
        var read = store.Load()!;
        Assert.Equal([app], read.Apps);
        Assert.Equal(Plans.Setup.Scenarios, read.Scenarios);
    }

    [Fact]
    public void An_app_of_an_older_file_has_no_start_options_and_the_rest_reads_as_before()
    {
        const string app = """{"id":"x-1","name":"Example","path":"D:\\Invented\\example.exe","sha256":"ab","on":true,"moment":"onStart","close":true""";
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"),
            $$"""{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{},"apps":[{{app}}},{{app}},"options":null},{{app}},"options":"-a \"b c\""}]}""");
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        var read = store.Load()!;
        Assert.Equal(["", "", "-a \"b c\""], read.Apps!.Select(a => a.Options));
        Assert.All(read.Apps!, a => Assert.Equal((@"D:\Invented\example.exe", "ab", true, true), (a.Path, a.Sha256, a.On, a.Close)));
        Assert.True(store.Save(read));
        Assert.Equal(read.Apps, store.Load()!.Apps);
    }

    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(" 0000000 ", PlannerIdKind.UserId, "0000000")]
    [InlineData("example-pilot", PlannerIdKind.Username, "example-pilot")]
    [InlineData("12345678", PlannerIdKind.Username, "12345678")]
    public void Identifier_digits_are_a_user_id_else_a_username(string typed, PlannerIdKind kind, string value) =>
        Assert.Equal((kind, value), (PlannerId.Parse(typed)!.Kind, PlannerId.Parse(typed)!.Value));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two words")]
    [InlineData("tab\there")]
    public void Identifier_refuses_blank_space_and_control(string typed) => Assert.Null(PlannerId.Parse(typed));

    [Fact]
    public void Identifier_refuses_the_overlong() => Assert.Null(PlannerId.Parse(new string('a', 65)));

    [Fact]
    public void Masked_identifier_never_contains_the_value()
    {
        var id = PlannerId.Parse("example-pilot")!;
        Assert.Equal("e…13", id.Masked);
        Assert.DoesNotContain("example", $"{id}");
    }

    [Fact]
    public void Settings_are_replaced_whole_and_read_back()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        var empty = store.Load();
        Assert.NotNull(empty);
        Assert.Equal(SetupSettings.Empty.Stored, empty.Stored);
        var saved = Plans.Setup with { Proof = new("XEXA", "XEXB", Support.At(0)), Scenarios = ["simbriefOffline"] };
        Assert.True(store.Save(saved));
        var read = store.Load();
        Assert.NotNull(read);
        Assert.Equal((true, saved.Planner, saved.Proof), (read.Stored, read.Planner, read.Proof));
        Assert.Equal(["simbriefOffline"], read.Scenarios);
        Assert.True(read.Tools["gsx"]);
        Assert.Equal(["settings.json"], Directory.GetFiles(_folder.Path).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("not json example-pilot")]
    [InlineData("{}")]
    public void Unreadable_settings_are_set_aside_and_read_as_no_setup(string text)
    {
        List<string> log = [];
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"), text);
        var read = new JsonSettingsStore(_folder.Path, log.Add).Load();
        Assert.NotNull(read);
        Assert.False(read.Stored);
        Assert.True(File.Exists(Path.Combine(_folder.Path, "settings.unreadable.json")));
        Assert.DoesNotContain(log, line => line.Contains("example-pilot"));
    }

    private const string Half = "\"Example \\ud800\"";

    [Theory]
    [InlineData("callMe", Half)]
    [InlineData("phoneAddress", Half)]
    [InlineData("simBrief", $"{{\"kind\":\"username\",\"value\":{Half}}}")]
    [InlineData("vatsim", "{\"value\":\"two words\"}")]
    [InlineData("airline", "7")]
    [InlineData("scenarios", "null")]
    [InlineData("keepAwake", "\"x\"")]
    [InlineData("apps", "{}")]
    [InlineData("wallpaper", $"{{\"tint\":{Half}}}")]
    [InlineData("ofPlugins", $"{{\"exampleId\":{Half}}}")]
    public void A_value_that_cannot_be_read_loses_only_itself_and_the_file_is_kept_beside(string name, string value)
    {
        List<string> log = [];
        var store = new JsonSettingsStore(_folder.Path, log.Add);
        Assert.True(store.Save(Plans.Setup with
        {
            MakePlan = true, Member = new("9000001"), Airline = AirlineSite.Parse("airline.example"), CallMe = "Captain", Scenarios = ["justFly"], KeepOnTop = true,
            PhoneAccess = true, PhoneAddress = "192.168.0.20", Notifications = new(Landing: false), Defaults = SetupSettings.DefaultsNow,
        }));
        var good = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(store.Load()))!.AsObject();
        var damaged = Damage(name, value);
        var read = store.Load()!;
        Assert.Contains($"({name})", Assert.Single(log));
        Assert.DoesNotContain("Example", log[0]);
        Assert.Equal(damaged, File.ReadAllText(Path.Combine(_folder.Path, "settings.unreadable.json")));
        var now = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(read))!.AsObject();
        Assert.All(good.Where(v => !v.Key.Equals(name, StringComparison.OrdinalIgnoreCase)), v => Assert.Equal(v.Value?.ToJsonString(), now[v.Key]?.ToJsonString()));
        Assert.True(store.Save(read));
        Assert.NotNull(store.Load());
        Assert.Single(log);
    }

    private string Damage(string name, string value)
    {
        var path = Path.Combine(_folder.Path, "settings.json");
        // The last of two counts. Not by way of a parser: none writes half a character that is there already.
        var text = $"{File.ReadAllText(path).TrimEnd()[..^1]},\"{name}\":{value}}}";
        File.WriteAllText(path, text);
        return text;
    }

    [Theory]
    [InlineData("pluginsOff", $"[\"adsblol\",{Half}]")]
    [InlineData("tools", "7")]
    [InlineData("bookFor\\ud800", "false")]
    [InlineData("tools", "{\"pegasus\":\"x\",\"gsx\":true}")]
    [InlineData("keepOpen", $"[\"gsx\",{Half}]")]
    [InlineData("dontStart", "\"gsx\"")]
    [InlineData("startTools", "\"false\"")]
    [InlineData("ofPlugins", "7")]
    [InlineData("phoneAccess", "\"false\"")]
    [InlineData("closeAdministrators", "1")]
    public void A_lost_value_that_guards_something_ends_closed(string name, string value)
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { }, careful: () => Support.BuiltIns().Careful);
        Assert.True(store.Save(SetupSettings.Empty with { Stored = true, PhoneAccess = true, CloseAdministrators = true }));
        Damage(name, value);
        var read = store.Load()!.WithDefaults(Support.Programs);
        Assert.True(read.Stored);
        var all = name is "pluginsOff" || value == "7" && name == "tools" || name.Contains("ud800");
        Assert.Equal((!all, !all, !all, !all, !all), (read.MakePlan, read.BookForMe, read.FileForMe, read.HandleTracker, read.SubmitReport));
        Assert.Equal(!all && name != "ofPlugins", read.ConnectForMe);
        Assert.Equal(name != "keepOpen" && !name.Contains("ud800"), read.CloseTools);
        Assert.Equal(name is not ("dontStart" or "startTools") && !name.Contains("ud800"), read.StartTools);
        Assert.Equal((name != "phoneAccess", name != "closeAdministrators"), (read.PhoneAccess, read.CloseAdministrators));
        if (name == "tools" && !all) Assert.Equal((false, true), (read.Tools["pegasus"], read.Tools["gsx"]));
        if (name == "keepOpen") Assert.Equal(["gsx"], read.KeepOpen);
        if (name == "pluginsOff") Assert.Equal(["adsblol", "fr24", "simbrief", "vamsys", "vatsim"], read.PluginsOff!.Order(StringComparer.Ordinal));
        else if (!name.Contains("ud800")) Assert.Null(read.PluginsOff);
    }

    private JsonSettingsStore Careful(Action<string>? log = null) => new(_folder.Path, log ?? (_ => { }), careful: () => Support.BuiltIns().Careful);
    private static WayPoint.App.SetupService Service(ISettingsStore store) => new(store, new WayPoint.Core.Plans.PlanReader(null!), new FixedProgramDetector(Support.Programs));
    private static List<LeftOffView> Named(SetupSettings s) => [.. LeftOff.Of(s, Support.Programs, Support.Programs.All.ToDictionary(id => id, _ => true)) ?? []];

    [Theory]
    [InlineData("pluginsOff", $"[\"adsblol\",{Half}]")]
    [InlineData("bookFor\\ud800", "false")]
    [InlineData("tools", "7")]
    [InlineData("tools", "{\"pegasus\":\"x\",\"gsx\":true}", "vAMSYS Pegasus")]
    [InlineData("keepOpen", $"[\"gsx\",{Half}]", "Close my apps when MSFS closes")]
    [InlineData("dontStart", "\"gsx\"", "Start your apps")]
    [InlineData("ofPlugins", "7", "Connect vPilot for me")]
    [InlineData("makePlan", "7", "Generate the plan for me (SimBrief)")]
    [InlineData("handlePegasus", "\"x\"", "wayPoint handles it (vAMSYS Pegasus)")]
    [InlineData("phoneAccess", "\"false\"", "Open wayPoint on my phone or tablet")]
    [InlineData("closeAdministrators", "1", "Also close apps that run as administrator")]
    [InlineData("appVersions", "1", "Tell me about newer versions of my apps")]
    [InlineData("keepOnTop", "1", "Keep wayPoint on top")]
    [InlineData("startWithWindows", "1", "Start with Windows")]
    [InlineData("wallpaper", "{\"plainInFlight\":1}", "Only the sky in flight")]
    [InlineData("ownProfiles", "7", "Your own profiles")]
    [InlineData("fr24Ceiling", "\"x\"", "The real flight on your route (Flightradar24)")]
    [InlineData("callMe", Half, "")]
    [InlineData("keepOpen", "7", "", "closeTools")]
    [InlineData("dontStart", "7", "", "startTools")]
    public void What_the_damage_has_switched_off_is_named_and_nothing_else(string name, string value, string? names = null, string? pilots = null)
    {
        var path = Path.Combine(_folder.Path, "settings.json");
        // What the pilot has off is among what each of them could take down with it.
        Assert.True(Careful().Save(SetupSettings.Empty with
        {
            Stored = true, PhoneAccess = true, CloseAdministrators = true, KeepOnTop = true, StartWithWindows = true, BookForMe = false, FileForMe = false, PluginsOff = ["adsblol"],
            Tools = Support.Programs.All.ToDictionary(id => id, id => id is "gsx" or "pegasus"), Wallpaper = new() { PlainInFlight = true }, OwnProfiles = [new("example.json", "ab")],
            CloseTools = pilots != "closeTools", StartTools = pilots != "startTools",
        }));
        var before = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Damage(name, value);
        var read = Service(Careful()).Settings;
        Assert.True(Careful().Save(read));
        var after = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        static bool On(System.Text.Json.Nodes.JsonNode? v) => v?.ToJsonString() is "true" or "2000";
        IEnumerable<string> Off(string under, System.Text.Json.Nodes.JsonObject was, System.Text.Json.Nodes.JsonObject now) => was.Where(v => On(v.Value) && !On(now[v.Key])).Select(v => under + v.Key);
        var gone = Off("", before, after).Concat(Off("tools/", before["tools"]!.AsObject(), after["tools"]!.AsObject()))
            .Concat(read.PluginsOff!.Where(id => id != "adsblol").Select(id => "pluginsOff/" + id))
            .Concat(name == "wallpaper" ? ["wallpaper/plainInFlight"] : name == "ownProfiles" ? ["ownProfiles"] : []);
        // Every tick is lost with the whole list: which of them the pilot had on is then not known.
        if (names is null && name == "tools") Assert.Subset(read.LeftOff!.ToHashSet(), gone.ToHashSet());
        else Assert.Equal(gone.Order(StringComparer.Ordinal), (read.LeftOff ?? []).Order(StringComparer.Ordinal));
        if (names is not null) Assert.Equal(names, string.Join(", ", Named(read).Select(n => n.Name)));
        else Assert.Contains("Generate the plan for me (SimBrief)", Named(read).Select(n => n.Name));
        Assert.DoesNotContain(Named(read), n => n.Name.StartsWith("Book for me") || n.Name.StartsWith("File the plan for me"));
    }

    [Fact]
    public async Task What_is_left_off_is_named_until_each_is_switched_or_it_was_closed()
    {
        List<string> log = [];
        Assert.True(Careful().Save(SetupSettings.Empty with { Stored = true }));
        Damage("makePlan", "\"example-secret\"");
        Damage("closeTools", "\"example-secret\"");
        WayPoint.App.SetupService Again() => Service(Careful(log.Add));
        string[] Names(WayPoint.App.SetupService s) => [.. Named(s.Settings).Select(n => n.Name).Order(StringComparer.Ordinal)];
        string[] both = ["Close my apps when MSFS closes", "Generate the plan for me (SimBrief)"];
        var setup = Again();
        Assert.Equal(both, Names(setup));
        Assert.Equal([("flows", "close"), ("flows", "makePlan")], Named(setup.Settings).Select(n => (n.Section, n.Row!)).Order());
        // Something else is saved, and wayPoint starts again.
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.ChartsButtonAsync(false, setup.View().Version));
        Assert.Equal(both, Names(setup = Again()));
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.ClosingAsync(true, setup.View().Version));
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.ClosingAsync(false, setup.View().Version));
        Assert.Equal(["Generate the plan for me (SimBrief)"], Names(setup = Again()));
        Assert.DoesNotContain("example-secret", string.Join("", log) + string.Join("", setup.Settings.LeftOff!) + File.ReadAllText(Path.Combine(_folder.Path, "settings.json")));

        var (version, was) = (setup.View().Version, setup.Settings);
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.LeftOffSeenAsync());
        Assert.Equal((version, was with { LeftOff = null }), (setup.View().Version, setup.Settings));
        Assert.False(setup.Settings.MakePlan);
        Assert.Empty(Names(Again()));
        // Another damage is said again.
        Damage("makePlan", "7");
        Assert.Equal(["Generate the plan for me (SimBrief)"], Names(Again()));
    }

    [Fact]
    public async Task While_the_damaged_file_cannot_be_copied_a_press_is_told_why_nothing_was_saved()
    {
        Assert.True(Careful().Save(SetupSettings.Empty with { Stored = true }));
        Damage("makePlan", "7");
        WayPoint.App.SetupService setup;
        using (new FileStream(Path.Combine(_folder.Path, "settings.unreadable.json"), FileMode.Create, FileAccess.Write, FileShare.None))
        {
            setup = Service(Careful());
            Assert.Equal(WayPoint.App.SetupResult.Unavailable, await setup.ClosingAsync(false, setup.View().Version));
            Assert.Equal(WayPoint.App.SetupResult.Unavailable, await setup.LeftOffSeenAsync());
            Assert.Equal((WayPoint.Core.Words.DamagedNotCopied, true, 1), (setup.NotSaved, setup.Settings.CloseTools, Named(setup.Settings).Count));
        }
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.ClosingAsync(false, setup.View().Version));
        Assert.Equal(WayPoint.Core.Words.SetupNotSaved, setup.NotSaved);
    }

    [Fact]
    public void A_file_set_aside_whole_leaves_its_switches_off_over_a_restart_and_only_the_setup_writes()
    {
        var path = Path.Combine(_folder.Path, "settings.json");
        File.WriteAllText(path, """{"stored":true,"tools":{},"bookForMe":false,"closeTools":false,"makePlan":"x","appVersions":false,"fr24Ceiling":500}""");
        var store = Careful();
        // Another reader comes first, and again.
        store.Load();
        Assert.Equal((false, true), (File.Exists(path), store.Load()!.LeftOff!.Contains("makePlan")));
        _ = Service(store);
        foreach (var read in new[] { Service(store).Settings, Service(Careful()).Settings })
        {
            Assert.Equal((false, false, false, false, false, true, 500), (read.Stored, read.BookForMe, read.CloseTools, read.MakePlan, read.AppVersions, read.StartTools, read.CreditCeiling));
            Assert.Equal(["fr24", "simbrief", "vamsys", "vatsim"], read.PluginsOff!.Order(StringComparer.Ordinal));
            Assert.Equal(5, Named(read).Count);
            Assert.DoesNotContain(Named(read), n => n.Row is "book" or "close");
        }
    }

    [Fact]
    public void A_file_set_aside_that_cannot_be_kept_stands_until_it_can()
    {
        var path = Path.Combine(_folder.Path, "settings.json");
        const string damaged = """{"tools":{},"bookForMe":false}""";
        File.WriteAllText(path, damaged);
        var store = Careful();
        using (new FileStream(Path.Combine(_folder.Path, "settings.unreadable.json"), FileMode.Create, FileAccess.Write, FileShare.None))
            Assert.Equal((false, true, damaged), (Service(store).Settings.BookForMe, store.Blocked, File.ReadAllText(path)));
        Assert.False(Service(store).Settings.BookForMe);
        Assert.Equal(damaged, File.ReadAllText(Path.Combine(_folder.Path, "settings.unreadable.json")));
        Assert.False(Service(Careful()).Settings.BookForMe);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("7")]
    public void Of_a_file_nothing_is_known_of_only_the_damage_is_said(string text)
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"), text);
        var read = Service(Careful()).Settings;
        Assert.Empty(LeftOff.Of(read, Support.Programs, new Dictionary<string, bool>())!);
        Assert.Equal(SetupSettings.Empty with { LeftOff = read.LeftOff, Tools = read.Tools }, read);
        Assert.False(File.Exists(Path.Combine(_folder.Path, "settings.json")));
    }

    [Fact]
    public async Task The_snapshot_names_what_is_left_off_until_the_PC_closes_it()
    {
        using var folder = new TempFolder();
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Path, "replay")).FullName, "settings.json");
        File.WriteAllText(file, """{"stored":true,"scenarios":["justFly"],"tools":{},"defaults":4,"phoneAccess":"example-secret"}""");
        var aside = new FileStream(Path.Combine(folder.Path, "replay", "settings.unreadable.json"), FileMode.Create, FileAccess.Write, FileShare.None);
        await using var host = await Host.Start(folder: folder);
        await host.Command((_, _) => true);
        Assert.Equal([new LeftOffView("Open wayPoint on my phone or tablet", "phone")], host.Latest.LeftOff!);
        var (status, answer) = await host.Post("/api/setup/left-off/seen");
        Assert.Equal((System.Net.HttpStatusCode.ServiceUnavailable, WayPoint.Core.Words.DamagedNotCopied), (status, answer.GetProperty("error").GetProperty("message").GetString()));
        aside.Dispose();
        Assert.DoesNotContain("example-secret", await host.Http.GetStringAsync("/api/state") + string.Join("", host.Log));
        await host.Ok("/api/setup/left-off/seen");
        await host.Command((_, _) => true);
        Assert.Null(host.Latest.LeftOff);
    }

    [Fact]
    public void What_an_older_file_lost_is_not_switched_on_by_the_defaults_since()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        foreach (var (name, defaults) in new[] { ("keepOpen", 3), ("closeTools", 3), ("dontStart", 0), ("startTools", 0), ("bookForMe", 2) })
        {
            store.Save(SetupSettings.Unread with { Stored = true, StartTools = false, Defaults = defaults });
            Damage(name, "7");
            var read = store.Load()!.WithDefaults(Support.Programs);
            Assert.Equal((name, true, false, false, false), (name, read.Stored, read.CloseTools, read.StartTools, read.BookForMe));
        }
    }

    [Theory]
    [InlineData("{\"keepOpen\":7,\"scenarios\":[],\"tools\":{}}")]
    [InlineData("{")]
    [InlineData("{\"sha256\":\"abcdef\"", true)]
    public void A_damaged_file_that_cannot_be_kept_is_not_written_over(string damaged, bool forgotten = false)
    {
        var (file, aside) = (Path.Combine(_folder.Path, "settings.json"), Path.Combine(_folder.Path, "settings.unreadable.json"));
        File.WriteAllText(file, damaged);
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        using (new FileStream(aside, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.False(store.Save(store.Load()!));
            Assert.Equal(damaged, File.ReadAllText(file));
        }
        Assert.True(store.SaveWithout(Plans.Setup, [new("x-1", "Example", @"C:\Invented\example.exe", "abcdef", true, WayPoint.Core.Apps.AppMoment.OnStart, false)]));
        Assert.Equal(forgotten ? "" : damaged, File.ReadAllText(aside));
    }

    [Fact]
    public void Of_apps_and_notifications_the_one_that_cannot_be_read_goes_alone()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(Plans.Setup));
        const string app = """{"id":"x-1","name":"Example","path":"C:\\Invented\\example.exe","sha256":"ab","on":true,"moment":"onStart","close":true}""";
        Damage("apps", $"[{app},{app.Replace("Example", "\\udc00")}]");
        Damage("notifications", """{"landing":false,"countdown":"no","needsYou":false}""");
        var read = store.Load()!;
        Assert.Equal("Example", Assert.Single(read.Apps!).Name);
        Assert.Equal(new NotificationSettings(Landing: false, NeedsYou: false), read.Notifications);
    }

    [Fact]
    public void A_folder_that_cannot_be_written_is_a_refusal_not_an_error()
    {
        var file = Path.Combine(_folder.Path, "a file");
        File.WriteAllText(file, "");
        Assert.False(new JsonSettingsStore(file, _ => { }).Save(Plans.Setup));
    }

    [Fact]
    public void Handling_Pegasus_is_on_in_new_settings_and_off_where_the_file_has_no_choice_yet()
    {
        Assert.Equal((true, true, true), (SetupSettings.Empty.HandleTracker, SetupSettings.Empty.SubmitReport, SetupSettings.Empty.SubmitsReport));
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        store.Save(Plans.Setup);
        var path = Path.Combine(_folder.Path, "settings.json");
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        node.Remove("handlePegasus");
        node.Remove("submitReport");
        File.WriteAllText(path, node.ToJsonString());
        var read = store.Load()!;
        Assert.Equal((false, false), (read.HandleTracker, read.SubmitReport));
    }

    [Fact]
    public void A_hand_edited_file_with_only_the_second_switch_submits_nothing()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        store.Save(Plans.Setup with { SubmitReport = true });
        var read = store.Load()!;
        Assert.Equal((true, false), (read.SubmitReport, read.SubmitsReport));
        Assert.DoesNotContain("submitsReport", File.ReadAllText(Path.Combine(_folder.Path, "settings.json")), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_second_switch_follows_the_first_and_a_stale_page_changes_nothing()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        store.Save(Plans.Off);
        var setup = new WayPoint.App.SetupService(new JsonSettingsStore(_folder.Path, _ => { }), new WayPoint.Core.Plans.PlanReader(null!), new FixedProgramDetector(Support.Programs));
        (bool, bool) Now() => (setup.View().Tracker.On, setup.View().Tracker.Submit);

        Assert.Equal((false, false), Now());
        // While the first is off the second stays off.
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.TrackerSubmitAsync(true, setup.View().Version));
        Assert.Equal((false, false), Now());
        Assert.False(setup.Settings.SubmitReport);
        var old = setup.View().Version;
        await setup.TrackerAsync(true, old);
        Assert.Equal((true, false), Now());
        Assert.Equal(WayPoint.App.SetupResult.SetupChanged, await setup.TrackerSubmitAsync(true, old));
        Assert.Equal((true, false), Now());
        await setup.TrackerSubmitAsync(true, setup.View().Version);
        Assert.Equal((true, true), Now());
        await setup.TrackerAsync(false, setup.View().Version);
        Assert.Equal((false, false), Now());
        await setup.TrackerAsync(true, setup.View().Version);
        // Off and on again restores what the pilot had.
        Assert.Equal((true, true), Now());
        // Which controls have no proven name: the page words them from this. All are proven.
        Assert.Empty(setup.View().Tracker.Asks);
    }

    [Fact]
    public void A_flow_has_only_ticked_tools_and_SimBrief_only_with_an_identifier()
    {
        var setup = Plans.Setup with { Tools = new Dictionary<string, bool> { ["msfs2024"] = true, ["gsx"] = false } };
        Assert.Equal([ProgramId.SimBrief, ProgramId.Msfs2024], Tools.Flow(Tools.SimBriefOffline, setup));
        Assert.Equal([ProgramId.Msfs2024], Tools.Flow(Tools.JustFly, setup with { Planner = null }));
    }

    [Fact]
    public void The_recording_opener_logs_the_address_and_keeps_its_static_id()
    {
        List<string> log = [];
        var opener = new RecordingUrlOpener(log.Add);
        opener.Open(Plugins.SimBriefPlugged.Prefill(WayPoint.Core.Session.FlightValues.Resolve(new(Tools.SimBriefOffline, "XEXA", "XEXB", Support.T0), null, null), "wp-abc"));
        Assert.Equal("wp-abc", opener.LastStaticId);
        var line = Assert.Single(log);
        Assert.Contains("orig=XEXA", line);
        Assert.DoesNotContain("wp-abc", line);
        Assert.EndsWith("static_id=…", line);
    }

    [Theory]
    [InlineData("https://dispatch.simbrief.com/options/custom?orig=XEXA", true)]
    [InlineData("http://dispatch.simbrief.com/options/custom", false)]
    [InlineData("https://dispatch.simbrief.com.example.com/", false)]
    [InlineData("https://dispatch.simbrief.com:8443/options/custom", false)]
    [InlineData("https://x@dispatch.simbrief.com/options/custom", false)]
    [InlineData("https://dispatch.simbrief.com/account", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    public void Only_the_planning_page_may_be_opened(string address, bool allowed)
    {
        Assert.Equal(allowed, WayPoint.App.ShellUrlOpener.Allowed(new Uri(address), null, Support.BuiltIns()));
        Assert.False(WayPoint.App.ShellUrlOpener.Allowed(new Uri(address)));
    }
}

public sealed class VatsimSetupTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(" 9000001 ", "9000001")]
    [InlineData("1", "1")]
    [InlineData("1234567890", "1234567890")]
    [InlineData("", null)]
    [InlineData("12345678901", null)]
    [InlineData("90 001", null)]
    [InlineData("abc", null)]
    [InlineData("-1", null)]
    [InlineData("١٢٣", null)]
    public void A_vatsim_id_is_one_to_ten_digits(string typed, string? value) =>
        Assert.Equal(value, BuiltIns().Fits("vatsim", typed) ? MemberId.Parse(typed)?.Value : null);

    /// <summary>Whatever a network's ids look like, none can say more in an address than who it is.</summary>
    [Theory]
    [InlineData(" AB-1234_x ", "AB-1234_x")]
    [InlineData("a/b", null)]
    [InlineData("a?b=c", null)]
    [InlineData("a%2f", null)]
    [InlineData("..", null)]
    [InlineData("ä1", null)]
    public void An_id_of_any_network_is_letters_and_digits(string typed, string? value) => Assert.Equal(value, MemberId.Parse(typed)?.Value);

    [Theory]
    [InlineData("9000001", true)]
    [InlineData("AB1234", false)]
    public void A_saved_id_that_the_network_would_not_take_is_not_read(string saved, bool read)
    {
        var plugins = BuiltIns();
        var store = new JsonSettingsStore(_folder.Path, _ => { }, (name, value) => plugins.Fits(name, value));
        Assert.True(store.Save(Plans.Setup with { Member = new(saved) }));
        Assert.Equal(read, store.Load()?.Member?.Value == saved);
    }

    [Fact]
    public void An_id_is_kept_and_a_settings_file_without_one_loads_with_neither()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(Plans.Setup));
        var path = Path.Combine(_folder.Path, "settings.json");
        var old = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        foreach (var key in old.Select(p => p.Key).Where(k => k.Contains("atsim", StringComparison.OrdinalIgnoreCase)).ToList()) old.Remove(key);
        File.WriteAllText(path, old.ToJsonString());
        var read = store.Load()!;
        Assert.Equal((true, (MemberId?)null, false), (read.Stored, read.Member, read.MemberSkipped));

        Assert.True(store.Save(read with { Member = MemberId.Parse("9000001") }));
        Assert.Equal("9000001", store.Load()!.Member!.Value);
    }

    private sealed class Found : IProgramDetector
    {
        public ProgramList Programs => Support.Programs;
        public IReadOnlyList<DetectedTool> Detect() => [new(ProgramId.Msfs2024, true, null), new(ProgramId.VPilot, true, null), new(ProgramId.Pegasus, true, null)];
        public string? Executable(string tool) => null;
    }

    private WayPoint.App.SetupService Service()
    {
        var reader = new WayPoint.Core.Plans.PlanReader(WayPoint.Tests.Plugins.SimBriefPlugged.Played(() => null), _ => { });
        return new(new JsonSettingsStore(_folder.Path, _ => { }), reader, new Found(), TimeProvider.System);
    }

    [Fact]
    public async Task Skip_then_add_and_a_page_that_showed_older_settings_is_refused()
    {
        var setup = Service();
        var shown = setup.View().Version;
        Assert.Equal(WayPoint.App.SetupResult.BadMemberId, await setup.VatsimAsync("a b", shown));
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.SkipVatsimAsync(shown));
        Assert.Equal("skipped", setup.View().Network);
        Assert.Equal(WayPoint.App.SetupResult.SetupChanged, await setup.VatsimAsync("9000001", shown));
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.VatsimAsync(" 9000001 ", setup.View().Version));
        Assert.Equal(("saved", "9000001", false), (setup.View().Network, setup.View().Member, setup.Settings.MemberSkipped));
    }

    [Fact]
    public void Tools_chosen_before_vpilot_was_looked_for_gain_it()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(Plans.Setup));
        var setup = Service();
        Assert.True(setup.Settings.Tools["vpilot"]);
    }

    [Fact]
    public void Tools_chosen_before_Pegasus_was_looked_for_gain_it()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.False(Plans.Setup.Tools.ContainsKey("pegasus"));
        Assert.True(store.Save(Plans.Setup));
        Assert.True(Service().Settings.Tools["pegasus"]);
    }

    [Theory]
    [InlineData("https://airline.example/", true)]
    [InlineData("https://airline.example/bookings/1", true)]
    [InlineData("https://other.example/", false)]
    [InlineData("http://airline.example/", false)]
    [InlineData("https://airline.example:8443/", false)]
    [InlineData("https://airline.example./", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://www.airline.example/", false)]
    [InlineData("https://a\u0456rline.example/", false)]
    public void Only_the_saved_airline_host_opens(string address, bool allowed) =>
        Assert.Equal(allowed, WayPoint.App.ShellUrlOpener.Allowed(new Uri(address), AirlineSite.Parse("airline.example")));

    [Fact]
    public void The_old_host_no_longer_opens_once_the_saved_one_changed()
    {
        AirlineSite? saved = AirlineSite.Parse("airline.example");
        List<string> log = [];
        // Only refused addresses go to the real opener: an allowed one would start a browser.
        var opener = new WayPoint.App.ShellUrlOpener(log.Add) { Airline = () => saved };
        saved = AirlineSite.Parse("other.example");
        Assert.False(WayPoint.App.ShellUrlOpener.Allowed(new Uri("https://airline.example/"), saved));
        opener.Open(new Uri("https://airline.example/"));
        Assert.Equal("Refused to open an address.", Assert.Single(log));
    }

    [Fact]
    public void No_airline_address_opens_without_a_saved_site() =>
        Assert.False(WayPoint.App.ShellUrlOpener.Allowed(new Uri("https://airline.example/")));

    [Fact]
    public void The_recording_opener_names_the_airline_address_and_tells_it_from_simbrief()
    {
        List<string> log = [];
        var opener = new RecordingUrlOpener(log.Add) { Airline = () => AirlineSite.Parse("airline.example") };
        opener.Open(new Uri("https://airline.example/"));
        Assert.True(opener.LastWasAirline);
        Assert.Equal("Would open https://airline.example/", Assert.Single(log));
        opener.Open(new Uri("https://dispatch.simbrief.com/options/custom?orig=XEXA"));
        Assert.False(opener.LastWasAirline);
    }

    [Fact]
    public async Task The_airline_site_is_saved_normalised_skipped_and_versioned()
    {
        var service = Service();
        Assert.Equal("none", service.View().Airline);
        var v = service.View().Version;
        Assert.Equal(WayPoint.App.SetupResult.BadAirlineSite, await service.AirlineAsync("not a site", v));
        Assert.Equal(WayPoint.App.SetupResult.BadAirlineSite, await service.AirlineAsync("http://airline.example", v));
        Assert.Equal(WayPoint.App.SetupResult.Ok, await service.AirlineAsync("Airline.Example", v));
        var view = service.View();
        Assert.Equal("saved", view.Airline);
        Assert.Equal("https://airline.example", view.AirlineSite);
        Assert.Equal(WayPoint.App.SetupResult.SetupChanged, await service.AirlineAsync("airline.example", v));
        Assert.Equal(WayPoint.App.SetupResult.Ok, await service.SkipAirlineAsync(view.Version));
        Assert.Equal("skipped", service.View().Airline);
        Assert.Null(service.View().AirlineSite);
    }

    [Fact]
    public async Task Setup_reads_carry_no_id()
    {
        var source = WayPoint.Tests.Plugins.SimBriefPlugged.Played(() => "wp-abc");
        var reader = new WayPoint.Core.Plans.PlanReader(source, _ => { });
        var setup = new WayPoint.App.SetupService(new JsonSettingsStore(_folder.Path, _ => { }), reader, new Found(), TimeProvider.System);
        foreach (var reason in new[] { WayPoint.Core.Plans.ReadReason.FirstRunProof, WayPoint.Core.Plans.ReadReason.ConnectionsSave })
            Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.SimBriefAsync("example-pilot", setup.View().Version, reason, default));
        Assert.Equal((0, 2), (source.IdReads, source.Reads));
    }
}

public sealed class ClosingSetupTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    /// <summary>Found: everything but Pegasus until the test says otherwise.</summary>
    private sealed class Finder : IProgramDetector
    {
        public bool Pegasus;
        public ProgramList Programs => Support.Programs;
        public IReadOnlyList<DetectedTool> Detect() =>
            new FixedProgramDetector(Support.Programs).Detect().Select(d => d.Id == ProgramId.Pegasus ? d with { Found = Pegasus } : d).ToList();
        public string? Executable(string tool) => null;
    }

    private readonly Finder _finder = new();

    private WayPoint.App.SetupService Service(ISettingsStore? store = null) => new(store ?? new JsonSettingsStore(_folder.Path, _ => { }),
        new WayPoint.Core.Plans.PlanReader(new NoSimBrief(), _ => { }), _finder, TimeProvider.System);

    private static async Task Tick(WayPoint.App.SetupService setup, params string[] ticked) =>
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.ToolsAsync(ticked, setup.View().Version));

    private static readonly string[] All = ["msfs2024", "gsx", "any2gsx", "activeSky", "vpilot"];

    private static Task<WayPoint.App.SetupResult> On(WayPoint.App.SetupService setup, bool on = true) => setup.ClosingAsync(on, setup.View().Version);

    private static Task<WayPoint.App.SetupResult> Keep(WayPoint.App.SetupService setup, string id, bool close) =>
        setup.ClosingToolAsync(id, close, setup.View().Version);

    private static List<(string, bool)> Ticks(WayPoint.App.SetupService setup) => setup.View().Closing.Tools.Select(t => (t.Id, t.Close)).ToList();

    private static List<(string, bool)> Starts(WayPoint.App.SetupService setup) => setup.View().Starting.Tools.Select(t => (t.Id, t.Start)).ToList();

    [Fact]
    public async Task Starting_is_on_for_a_file_from_before_it_and_everything_else_reads_as_before()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(Plans.Setup with { CloseTools = true, KeepOpen = ["activeSky"] }));
        var path = Path.Combine(_folder.Path, "settings.json");
        var old = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.True(old.Remove("startTools"));
        Assert.True(old.Remove("dontStart"));
        File.WriteAllText(path, old.ToJsonString());
        var setup = Service();
        Assert.True(setup.Settings.StartTools);
        Assert.True(setup.Settings.CloseTools);
        Assert.Equal(["activeSky"], setup.Settings.KeepOpen!);
        Assert.Equal(Plans.Setup.Planner, setup.Settings.Planner);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Only_the_exceptions_to_starting_are_stored_and_only_for_a_startable_tool()
    {
        var setup = Service();
        await Tick(setup, All);
        Assert.Equal([("activeSky", true), ("msfs2024", true), ("vpilot", true)], Starts(setup));
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024, ProgramId.VPilot], setup.ToStart);
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.StartingToolAsync("vpilot", false, setup.View().Version));
        Assert.Equal(["vpilot"], Service().Settings.DontStart!);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], setup.ToStart);
        var shown = setup.View().Version;
        foreach (var id in new[] { "gsx", "any2gsx", "simbrief", "x", null })
            Assert.Equal(WayPoint.App.SetupResult.UnknownTool, await setup.StartingToolAsync(id!, false, shown));
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.StartingAsync(false, shown));
        Assert.Empty(setup.ToStart);
        Assert.Equal(WayPoint.App.SetupResult.SetupChanged, await setup.StartingAsync(true, shown));
        Assert.False(setup.Settings.StartTools);
    }

    [Fact]
    public async Task A_file_of_today_that_does_not_name_it_reads_off()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(Plans.Setup));
        var path = Path.Combine(_folder.Path, "settings.json");
        var old = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.True(old.Remove("closeTools"));
        Assert.True(old.Remove("keepOpen"));
        File.WriteAllText(path, old.ToJsonString());
        var setup = Service();
        Assert.Equal((false, false), (setup.View().Closing.On, setup.Settings.CloseTools));
        Assert.Empty(setup.ToClose);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task On_starts_with_every_found_and_ticked_tool_and_never_the_sim()
    {
        var setup = Service();
        await Tick(setup, "msfs2024", "gsx", "activeSky", "vpilot", "pegasus");
        Assert.Equal([ProgramId.Gsx, ProgramId.ActiveSky, ProgramId.VPilot], setup.ToClose);
        Assert.Equal([("gsx", true), ("activeSky", true), ("vpilot", true)], Ticks(setup));
    }

    [Fact]
    public async Task An_unticked_exception_survives_off_on_and_a_restart_and_a_later_tool_is_ticked()
    {
        var setup = Service();
        await Tick(setup, All);
        await On(setup);
        Assert.Equal(WayPoint.App.SetupResult.Ok, await Keep(setup, "activeSky", false));
        await On(setup, false);
        Assert.Empty(setup.ToClose);
        await On(setup);

        var again = Service();
        Assert.Equal([ProgramId.Any2Gsx, ProgramId.Gsx, ProgramId.VPilot], again.ToClose);
        Assert.Contains(("activeSky", false), Ticks(again));
        Assert.Equal(["activeSky"], again.Settings.KeepOpen!);

        _finder.Pegasus = true;
        again.Look();
        Assert.Contains(ProgramId.Pegasus, again.ToClose);

        Assert.Equal(WayPoint.App.SetupResult.Ok, await Keep(again, "activeSky", true));
        Assert.Contains(ProgramId.ActiveSky, again.ToClose);
        Assert.Empty(again.Settings.KeepOpen!);
    }

    [Fact]
    public async Task An_unknown_id_in_the_file_is_ignored()
    {
        Assert.True(new JsonSettingsStore(_folder.Path, _ => { }).Save(Plans.Setup with { CloseTools = true, KeepOpen = ["other", "msfs2024", "gsx"] }));
        var setup = Service();
        Assert.Equal([ProgramId.Any2Gsx, ProgramId.ActiveSky, ProgramId.VPilot], setup.ToClose);
        await Task.CompletedTask;
    }

    [Theory]
    [InlineData("msfs2024")]
    [InlineData("simbrief")]
    [InlineData("wayPoint")]
    [InlineData(null)]
    public async Task Only_a_closable_tool_has_a_tick(string? id)
    {
        var setup = Service();
        var before = setup.View().Version;
        Assert.Equal(WayPoint.App.SetupResult.UnknownTool, await setup.ClosingToolAsync(id!, false, before));
        Assert.Equal(before, setup.View().Version);
    }

    [Fact]
    public async Task A_second_page_with_the_same_version_is_refused_and_changes_nothing()
    {
        var setup = Service();
        await Tick(setup, All);
        var shown = setup.View().Version;
        Assert.Equal(WayPoint.App.SetupResult.Ok, await setup.ClosingAsync(true, shown));
        Assert.Equal(WayPoint.App.SetupResult.SetupChanged, await setup.ClosingAsync(false, shown));
        Assert.Equal(WayPoint.App.SetupResult.SetupChanged, await setup.ClosingToolAsync("gsx", false, shown));
        Assert.True(setup.Settings.CloseTools);
        Assert.Contains(ProgramId.Gsx, setup.ToClose);
    }

    private sealed class Unreadable : ISettingsStore
    {
        public int Saves;
        public SetupSettings? Load() => null;
        public bool Save(SetupSettings settings) { Saves++; return true; }
    }

    [Fact]
    public async Task While_the_file_cant_be_read_it_is_off_and_a_write_is_refused()
    {
        var store = new Unreadable();
        var setup = Service(store);
        Assert.Empty(setup.ToClose);
        Assert.Equal(WayPoint.App.SetupResult.Unavailable, await On(setup));
        Assert.Equal(WayPoint.App.SetupResult.Unavailable, await Keep(setup, "gsx", false));
        Assert.Equal(0, store.Saves);
    }
}
