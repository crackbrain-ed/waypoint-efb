using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Plugins;
using static WayPoint.Tests.Plugins.TestPlugin;
using PluginState = WayPoint.Core.Plugins.PluginState;

namespace WayPoint.Tests.Plugins;

/// <summary>K2b: what a plugin declares of its settings, how the core checks a value, and how a plugin's state comes about.</summary>
public sealed class PluginSettingsTests
{
    private static readonly PluginSetting
        Switch = new("on", SettingKind.Switch, "On") { Saved = "on" },
        Number = new("limit", SettingKind.Number, "Limit") { Saved = "limit", Min = 0, Max = 10 },
        Choice = new("unit", SettingKind.Choice, "Unit") { Saved = "unit", Choices = [new("kg", "Kilograms"), new("lb", "Pounds")] },
        Account = new("id", SettingKind.Account, "Your ID") { Saved = "id", Shapes = [new(ShapeKind.Digits, 1, 10)] },
        Secret = new("key", SettingKind.Secret, "Key") { Saved = "key", Shapes = [new(ShapeKind.Token, 16, 64)] },
        SignIn = new("signIn", SettingKind.SignIn, "Sign-in") { Site = "example" },
        Info = new("info", SettingKind.Info, "Client") { Words = "Example", Link = "plugins/example" };

    private static PluginManifest With(params PluginSetting[] settings) => Manifested("example", PluginKind.Network) with { Settings = [.. settings] };

    [Fact]
    public void A_setting_has_what_its_kind_needs_and_nothing_of_another_kind()
    {
        Assert.Null(ManifestCheck.Refuse(With(Switch, Number, Choice, Account, Secret, SignIn, Info)));
        Assert.Null(ManifestCheck.Refuse(With(Info with { Words = null, Saved = "on", Link = "flows" })));
        PluginSetting[] wrong =
        [
            null!, Switch with { Key = "" }, Switch with { Key = "two words" }, Switch with { Label = "" }, Switch with { Label = "Two\nlines" },
            Switch with { Label = new string('l', 61) }, Switch with { Help = "" }, Switch with { Help = new string('h', 301) }, Switch with { Saved = null },
            Switch with { Saved = "../x" }, Switch with { Kind = (SettingKind)99 }, Switch with { Min = 1 }, Switch with { Words = "On" },
            Number with { Min = null }, Number with { Max = null }, Number with { Min = 11 }, Number with { Saved = null }, Number with { Choices = Choice.Choices },
            Choice with { Choices = [] }, Choice with { Choices = [new("kg", "A"), new("kg", "B")] }, Choice with { Choices = [new("k g", "A")] },
            Choice with { Choices = [new("kg", "")] }, Choice with { Choices = [null!] }, Choice with { Choices = null! }, Choice with { Default = "st" }, Switch with { Default = "on" },
            Choice with { Choices = [.. Enumerable.Range(0, 21).Select(i => new SettingChoice($"c{i}", "A"))] },
            Account with { Shapes = [] }, Account with { Shapes = null! }, Account with { Shapes = [null!] }, Account with { Shapes = [new((ShapeKind)99, 1, 2)] },
            Account with { Shapes = [new(ShapeKind.Digits, 0, 2)] }, Account with { Shapes = [new(ShapeKind.Digits, 3, 2)] },
            Account with { Shapes = [new(ShapeKind.Text, 1, 1025)] }, Account with { Saved = null }, Account with { Site = "example" },
            // An address on the plugin's own hosts, where it claims none.
            Account with { Shapes = [new(ShapeKind.HostAddress, 1, 300)] },
            Account with { ShowsEnding = true }, Switch with { ShowsEnding = true }, Info with { ShowsEnding = true }, Secret with { Shapes = [] }, SignIn with { Site = null }, SignIn with { Site = "ex ample" }, SignIn with { Saved = "on" },
            Info with { Words = null }, Info with { Saved = "on" }, Info with { Link = null }, Info with { Link = "https://example.com" },
            Info with { Link = "plugins/Bad One" }, Info with { Link = "flows\n" }, Info with { Site = "example" },
        ];
        Assert.All(wrong, s => Assert.Equal("it declares a setting that is not valid", ManifestCheck.Refuse(With(s))));
        Assert.Equal("it declares a setting that is not valid", ManifestCheck.Refuse(With() with { Settings = null! }));
        Assert.Equal("it declares a setting that is not valid", ManifestCheck.Refuse(With([.. Enumerable.Range(0, 21).Select(i => Info with { Key = $"i{i}" })])));
        PluginSetting[][] twice = [[Switch, Number with { Key = "On" }], [Switch, Number with { Saved = "ON" }], [SignIn, SignIn with { Key = "other" }]];
        Assert.All(twice, s => Assert.Equal("it declares a setting twice", ManifestCheck.Refuse(With(s))));
        // A saved value is held by declaring it, not by claiming it.
        Assert.Equal("it claims something that is not valid", ManifestCheck.Refuse(With() with { Claims = [new(ClaimKind.SavedValue, "on")] }));
    }

    /// <summary>X28, risk 4.</summary>
    [Fact]
    public void Two_plugins_can_t_declare_one_saved_value_or_one_sign_in()
    {
        PluginManifest One(string id, params PluginSetting[] s) => With(s) with { Id = id };
        var (registry, _) = Started(
        [
            new TestPlugin(One("one", Switch, SignIn)), new TestPlugin(One("two", Number with { Saved = "ON" })),
            // Also as a word that only shows it, and as a site claimed without a setting.
            new TestPlugin(One("three", Info with { Words = null, Saved = "on" })), new TestPlugin(One("four", SignIn)),
            new TestPlugin(One("five") with { Claims = [new(ClaimKind.SessionSite, "example")] }),
            new TestPlugin(One("six", Number)),
            // One plugin may both claim the site and declare its sign-in.
            new TestPlugin(One("seven", SignIn with { Site = "other" }) with { Claims = [new(ClaimKind.SessionSite, "other")] }),
        ]);
        const string held = "it claims what another one holds";
        Assert.Equal([null, held, held, held, held, null, null], registry.All.Select(p => p.Failed));
        // What was refused is found under no saved value.
        Assert.Equal(("one", "on"), (registry.Declared("on")!.Value.Manifest.Id, registry.Declared("on")!.Value.Setting.Key));
        Assert.Equal("six", registry.Declared("limit")!.Value.Manifest.Id);
        Assert.Null(registry.Declared("ON"));
        Assert.Null(registry.Declared("unit"));
    }

    /// <summary>X27, risk 3: each kind takes its own and nothing else.</summary>
    [Fact]
    public void A_value_is_checked_by_its_kind()
    {
        var word = Account with { Shapes = [new(ShapeKind.Word, 2, 5)] };
        var either = Account with { Shapes = [new(ShapeKind.Digits, 1, 3), new(ShapeKind.Word, 5, 6)] };
        var host = Account with { Shapes = [new(ShapeKind.HostAddress, 1, 300)] };
        var plugin = With() with { Claims = [new(ClaimKind.Host, "one.example")] };
        (PluginSetting Setting, object?[] Fits, object?[] Not)[] all =
        [
            (Switch, [true, false], ["true", 1, null]),
            (Number, [0, 5, 10], [-1, 11, 2.5, 5L, "5", true, null]),
            (Choice, ["kg", "lb"], ["KG", "kg ", "st", "", 0, null]),
            (Account, ["1", " 12 ", "1234567890"], ["", " ", "12345678901", "1 2", "1a", "\u0661", 12, null]),
            (word, ["ab", "a_-9"], ["a", "abcdef", "a.b", "\u00e4b", "a b"]),
            (either, ["1", "123", "ab_cd"], ["ab", "1234567"]),
            (Secret, [new string('k', 16), "with|marks-and.more12"], [new string('k', 15), new string('k', 65), "0123456789 123456", null]),
            (host, ["one.example", "https://ONE.example/x"], ["two.example", "one.example.two.example", "http://one.example", "https://one.example:8443", ""]),
            (SignIn, [], [true, "x", null]), (Info, [], [true, "Example", null]),
        ];
        foreach (var (setting, fits, not) in all)
        {
            foreach (var v in fits) Assert.True(SettingCheck.Fits(plugin, setting, v), $"{setting.Kind} {v}");
            foreach (var v in not) Assert.False(SettingCheck.Fits(plugin, setting, v), $"{setting.Kind} {v}");
        }
    }

    /// <summary>K2b.4: what the twelve declare lets through exactly what today's code lets through.</summary>
    [Fact]
    public void The_declared_checks_are_today_s()
    {
        var registry = Registries.Start(BuiltIn.All, _ => { });
        string[] texts =
        [
            "", " ", "1", " 900001 ", "1234567890", "12345678901", "example-pilot", "example pilot", "ex\u00e4mple", "a\tb", "a\0b", "x.y", "\u00a0x\u00a0", "a\u2003b",
            new('a', 15), new('a', 16), new('a', 64), new('a', 65), new('a', 1024), new('a', 1025), " " + new string('a', 16) + " ", new string('a', 16) + "\u0001",
            "airline.example", "https://airline.example/x", "http://airline.example", "https://user@airline.example", "https://airline.example:8443", "https://127.0.0.1",
            "https://[::1]", "localhost", "https://airline", "airline.example.", "https://airline.example/ x", "https://a.example/" + new string('x', 281),
            "https://a.example/" + new string('x', 283), "javascript:alert(1)", "\u0661\u0662",
        ];
        foreach (var (saved, today) in new (string, Func<string, bool>)[]
        {
            ("simBrief", t => PlannerId.Parse(t) is not null), ("vatsim", t => System.Text.RegularExpressions.Regex.IsMatch(t.Trim(), @"^[0-9]{1,10}\z")),
            ("airline", t => AirlineSite.Parse(t) is not null), ("fr24Key", t => SecretKey.Parse(t) is not null),
        })
        {
            var (manifest, setting) = registry.Declared(saved)!.Value;
            foreach (var t in texts) Assert.True(today(t) == SettingCheck.Fits(manifest, setting, t), $"{saved}: {JsonSerializer.Serialize(t)}");
            Assert.Contains(texts, t => today(t));
        }
        var ceiling = registry.Declared("fr24Ceiling")!.Value.Setting;
        Assert.Equal((0, SetupSettings.MaxCreditCeiling), (ceiling.Min, ceiling.Max));
    }

    private sealed class Facts : IPluginFacts
    {
        public ProgramFacts? Found;
        public string? SignedIn;
        public readonly Dictionary<string, object?> Values = new() { ["id"] = "900001", ["key"] = true };
        public ProgramFacts? Program(string id) => Found;
        public string? Session(string site) => SignedIn;
        public SettingRoute? SignIn(string site) => new("/api/{site}/x");
        public SavedSetting? Saved(PluginManifest plugin, PluginSetting setting) => setting.Saved is { } name && Values.TryGetValue(name, out var v) ? new(v, new("/api/" + name, "value")) { Ending = "9999", Remove = new("/api/gone") } : null;
    }

    /// <summary>Risk 7: each state from its one cause, and the worse one wins.</summary>
    [Fact]
    public void Each_state_has_its_cause_and_on_is_said_last()
    {
        static PluginState One(PluginManifest manifest, Facts facts, bool failed)
        {
            var (registry, _) = Started([new TestPlugin(manifest, start: _ => { if (failed) throw new InvalidOperationException(); })]);
            return PluginCatalogue.Of(registry, facts).Plugins[0].State;
        }
        static PluginState App(ProgramFacts? found, bool failed = false) => One(Manifested("example"), new() { Found = found }, failed);
        static PluginState Service(Action<Facts>? change = null, bool failed = false)
        {
            var facts = new Facts { SignedIn = "signedIn", Found = new(false, false) };
            change?.Invoke(facts);
            return One(With(Account, Secret, SignIn), facts, failed);
        }

        Assert.Equal(PluginState.On, App(new(true, true)));
        Assert.Equal(PluginState.Off, App(new(true, false)));
        Assert.Equal(PluginState.NotFound, App(new(false, true)));
        Assert.Equal(PluginState.NotFound, App(new(false, false)));
        Assert.All(new ProgramFacts?[] { new(true, true), new(true, false), new(false, true), null }, f => Assert.Equal(PluginState.Failed, App(f, failed: true)));

        // A service is no program: it is neither found nor ticked.
        Assert.Equal(PluginState.On, Service());
        Assert.Equal(PluginState.NotSetUp, Service(f => f.Values["id"] = null));
        Assert.Equal(PluginState.NotSetUp, Service(f => f.Values["key"] = null));
        Assert.Equal(PluginState.SignInNeeded, Service(f => f.SignedIn = "signedOut"));
        Assert.Equal(PluginState.NotSetUp, Service(f => (f.SignedIn, f.Values["id"]) = ("signedOut", null)));
        // What is not known is not claimed.
        Assert.All(new[] { "checking", "cantTell", null }, s => Assert.Equal(PluginState.On, Service(f => f.SignedIn = s)));
        Assert.Equal(PluginState.Failed, Service(f => f.Values["id"] = null, failed: true));
    }

    /// <summary>X25, risk 1: the core says "set", whatever it was given for the value of a secret.</summary>
    [Fact]
    public void A_secret_is_said_to_be_set_and_nothing_more()
    {
        const string marker = "MarkerSecretThatIsNeverShown";
        var facts = new Facts { Values = { ["key"] = marker } };
        var (registry, _) = Started([new TestPlugin(With(Secret, Account))]);
        string Shown() => JsonSerializer.Serialize(PluginCatalogue.Of(registry, facts, _ => true), Snapshot.Json);
        Assert.DoesNotContain(marker, Shown());
        // The adapter gives an ending; it is shown only where that is declared.
        Assert.Contains("\"value\":\"set\"", Shown());
        Assert.DoesNotContain("9999", Shown());
        var (declared, _) = Started([new TestPlugin(With(Secret with { ShowsEnding = true }, Account))]);
        Assert.Contains("\"value\":\"set\",\"ending\":\"9999\"", JsonSerializer.Serialize(PluginCatalogue.Of(declared, facts, _ => true), Snapshot.Json));
        Assert.Contains("\"remove\":{\"route\":\"/api/gone\"}", Shown());
        facts.Values["key"] = null;
        Assert.Contains("\"value\":\"not set\"", Shown());
        Assert.DoesNotContain("remove", Shown());
    }

    /// <summary>K2b.1, K2b.8, and K10.7: the aircraft come last.</summary>
    [Fact]
    public void The_twelve_are_shown_as_the_page_shows_them_today()
    {
        var log = new List<string>();
        var registry = Registries.Start(BuiltIn.All, log.Add);
        Assert.Empty(log);
        Assert.All(registry.All, p => Assert.Null(p.Trouble));
        Assert.Equal(["vamsys", "simbrief", "vatsim", "fr24", "adsblol", "forecast", "charts", "gsx", "any2gsx", "activeSky", "vpilot", "pegasus", .. Support.Aircraft.All.Select(p => p.Id)], PluginCatalogue.Of(registry).Plugins.Select(p => p.Id));
        Assert.All(PluginCatalogue.Of(registry).Plugins.Skip(12), p => Assert.Equal(PluginGroup.Aircraft, p.Group));
        var shown = PluginCatalogue.Of(registry).Plugins.Take(12).ToList();
        Assert.Equal([.. Enumerable.Repeat(PluginGroup.Networks, 7), .. Enumerable.Repeat(PluginGroup.Apps, 5)], shown.Select(p => p.Group!.Value));

        // The table that the page of 1.0.12 had, word by word. Today's page has none: it draws them from here (K26.1, K26.6).
        Dictionary<string, (string, string, string, string)> page = new()
        {
            ["gsx"] = ("GSX", "truck", "sand", "Boarding, refuelling and pushback progress."),
            ["any2gsx"] = ("Any2GSX", "fuel", "copper", "The loading phase, and which plan it holds."),
            ["activeSky"] = ("Active Sky", "cloud", "cyan", "wayPoint starts it before MSFS, so the weather is ready."),
            ["vpilot"] = ("vPilot", "headset", "indigo", "wayPoint starts it after MSFS is ready."),
            ["pegasus"] = ("vAMSYS Pegasus", "pulse", "rose", "wayPoint starts it after MSFS is ready."),
            ["simbrief"] = ("SimBrief", "route", "olive", "The plan and its waypoints, and the prefilled planning page."),
            ["vamsys"] = ("vAMSYS", "ticket", "plum", "Your airline's booking page."),
            ["vatsim"] = ("VATSIM", "globe", "teal", "Flight plan check, connect check, ATIS, who is online, your squawk."),
            ["fr24"] = ("Flightradar24", "plane", "azure", "The real flight on your route, for the debrief."),
        };
        Assert.Equal(["adsblol", "charts", "forecast"], shown.Select(p => p.Id).Except(page.Keys).Order());
        Assert.All(page, p => Assert.Equal(p.Value, shown.Where(s => s.Id == p.Key).Select(s => (s.Name, s.Icon!, s.Tint!, s.Benefit!)).Single()));
        var tile = Assert.Single(CataloguePage.Of(registry).Tiles);
        Assert.Equal(("myVatsim", "myVATSIM", "radio-tower", "teal"), (tile.Id, tile.Name, tile.Icon, tile.Tint));
    }

    [Fact]
    public void The_own_risk_note_of_booking_keeps_every_fact() =>
        Assert.Equal("wayPoint reads your airport and flights, and books when you press Dispatch. vAMSYS's rules don't allow unauthorised automated access. "
            + "wayPoint has no approval from them yet, so your account could be affected.",
            BuiltIn.All.Select(make => make().Manifest).Single(m => m.Id == "vamsys").Settings.Single(s => s.Key == "bookForMe").Help);

    [Theory]
    [InlineData("fr24", "key", "Without a key wayPoint uses a free source, adsb.lol, which only knows the route. The key stays on this PC.")]
    [InlineData("vpilot", "connectForMe", "wayPoint connects vPilot on stand, once your flight plan is on VATSIM. It waits a few seconds, so you can stop it. \"Disconnect after parking\" says when it disconnects.")]
    public void A_note_of_privacy_or_of_stopping_keeps_every_fact(string plugin, string key, string help) =>
        Assert.Equal(help, BuiltIn.All.Select(make => make().Manifest).Single(m => m.Id == plugin).Settings.Single(s => s.Key == key).Help);

    /// <summary>K2b.3, K2b.8: nothing a flow does is a switch here, and every link leads to a plugin there is.</summary>
    [Fact]
    public void The_twelve_declare_these_settings()
    {
        var registry = Registries.Start(BuiltIn.All, _ => { });
        // The aircraft have none but the words of what is read (AircraftProfileTests).
        var all = registry.All.Select(p => p.Manifest!).Where(m => m.Kind != PluginKind.Aircraft).ToList();
        Assert.Equal(
        [
            "vamsys.site Account airline", "vamsys.signIn SignIn vamsys", "vamsys.bookForMe Info bookForMe > flows", "vamsys.tracker Info Pegasus > plugins/pegasus",
            "simbrief.identity Account simBrief", "simbrief.signIn SignIn simbrief", "simbrief.browser Switch simBriefInBrowser", "simbrief.makePlan Info makePlan > flows",
            "vatsim.id Account vatsim", "vatsim.signIn SignIn vatsim", "vatsim.fileForMe Info fileForMe > flows", "vatsim.client Info vPilot > plugins/vpilot",
            "fr24.key Secret fr24Key", "fr24.ceiling Number fr24Ceiling",
            "activeSky.startClose Info see Flows > flows",
            "vpilot.startClose Info see Flows > flows", "vpilot.connectForMe Info connectForMe > flows", "vpilot.disconnectAfter Choice vpilotDisconnectAfter", "pegasus.startClose Info see Flows > flows", "pegasus.handle Info handlePegasus > flows", "pegasus.submit Info submitReport > flows",
        ], all.SelectMany(m => m.Settings.Select(s => $"{m.Id}.{s.Key} {s.Kind} {s.Saved ?? s.Site ?? s.Words}{(s.Link is null ? "" : $" > {s.Link}")}")));
        // Started and closed: what wayPoint can do of each program. GSX and Any2GSX it closes and never starts.
        Assert.Equal(Support.Programs.Startable.Intersect(Support.Programs.Closable).Order(), all.Where(m => m.Settings.Any(s => s.Key == "startClose")).Select(m => m.Id).Order());
        // X25: the ending of one secret alone is shown, the one the page has always shown.
        Assert.Equal(["fr24.key"], all.SelectMany(m => m.Settings.Where(s => s.ShowsEnding).Select(s => $"{m.Id}.{s.Key}")));
        // The settings file has a place of its own for every one of them but the key, and for nothing beside them.
        Assert.Equal(PluginNames.FromBefore.Append("fr24Key").Append("vpilotDisconnectAfter").Order(), all.SelectMany(m => m.Settings).Select(s => s.Saved).OfType<string>().Order());
        Assert.All(all.SelectMany(m => m.Settings).Select(s => s.Link).OfType<string>().Where(l => l != "flows"),
            l => Assert.NotNull(registry.Find(l["plugins/".Length..])));
        // Data only, until their code comes: nothing claimed, no other contract filled, and asked for only what the two read of the sim (K3.4) what finds each program and its logs (K6.1, K6.2), the sites each asks or opens (K7.1), who judges their own sign-in page (K8.1), what Active Sky is read, watched, started and closed with (K12.3), what starts, closes, reads and presses Pegasus (K16, K17), what files on VATSIM (K19), and what presses on the airline's pages (K23). GSX and Any2GSX are closed only. Flightradar24 has a secret (K13.3).
        Assert.All(all, m => Assert.True(m.Claims.IsEmpty));
        Assert.Equal(["activeSky: files.read", "activeSky: install.read", "activeSky: process.watch", "activeSky: program.close", "activeSky: program.start", "adsblol: outside.http", "any2gsx: install.read", "any2gsx: loopback.get", "any2gsx: program.close", "any2gsx: sim.read", "forecast: outside.http", "fr24: outside.http", "fr24: secret", "gsx: install.read", "gsx: program.close", "gsx: sim.read", "pegasus: action.trackerComplete", "pegasus: action.trackerStart", "pegasus: action.trackerSubmit", "pegasus: files.read",
            "pegasus: install.read", "pegasus: program.close", "pegasus: program.start", "pegasus: window.press", "pegasus: window.read", "simbrief: action.makePlan", "simbrief: outside.http", "simbrief: page.window", "vamsys: action.book", "vamsys: action.jumpseat", "vamsys: action.switchAirline", "vamsys: page.window", "vatsim: action.file", "vatsim: outside.http", "vatsim: page.window", "vpilot: action.connect", "vpilot: action.disconnect", "vpilot: install.read", "vpilot: pipe.own", "vpilot: plugin.file", "vpilot: program.close", "vpilot: program.start"], all.SelectMany(m => m.Capabilities.Select(c => $"{m.Id}: {c}")).Order());
        Assert.Equal(["vamsys", "simbrief", "vatsim", "fr24", "adsblol", "forecast", "charts", "gsx", "any2gsx", "activeSky", "vpilot", "pegasus"], registry.Filling<IContract>().Select(p => p.Plugin.Id));
    }
}
