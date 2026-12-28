using System.IO.Compression;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Routing;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Reset;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>K1.2: the closed lists a tool's own code adds to: what is read, asked, opened, answered and kept.</summary>
public sealed class PinnedListsTests
{
    /// <summary>What the six that plugins declare now were called when the pin was made, and the ones that came since.</summary>
    private static readonly Dictionary<string, string> Before = new()
    {
        ["gsx.refuel"] = "GsxRefuelState", ["gsx.boarding"] = "GsxBoardingState", ["gsx.boarded"] = "GsxBoarded", ["gsx.cargo"] = "GsxCargoPercent",
        ["gsx.catering"] = "gsx.catering", ["gsx.pushback"] = "gsx.pushback",
        ["any2gsx.port"] = "Any2GsxPort", ["fenix-a320.parkingBrakeSwitch"] = "ParkingBrakeSwitch",
        ["a220-300.parkingBrakeSwitch"] = "a220-300.parkingBrakeSwitch", ["a220-300.autopilotMaster"] = "a220-300.autopilotMaster",
    };

    /// <summary>K3.5: as a set, laid beside the pin in the pin's order. The declared ones are asked for after the stock ones now.</summary>
    [Fact]
    public void Every_sim_variable()
    {
        static JsonObject One(string name, string? unit, bool everyFrame, bool optional, double from, double to, string field) => new()
        {
            ["name"] = name, ["unit"] = unit, ["read"] = everyFrame ? "every frame" : "every second", ["optional"] = optional,
            ["from"] = from, ["to"] = to, ["field"] = field,
        };
        var reads = Support.Reads;
        var stock = SimVariables.All.Select(v => One(v.Name, v.Unit, v.Peak, v.Optional, v.Min, v.Max, v.Field.ToString()));
        var declared = reads.Declared.Select(v => One(v.Variable.Name, v.Variable.Unit, false, true, v.Variable.Min, v.Variable.Max, Before[v.Key]));
        var now = stock.Concat(declared).ToList();
        // The list a link asks for is these and no other.
        Assert.Equal(reads.All.Select(r => (r.Name, r.Unit, r.EveryFrame ? "every frame" : "every second")),
            now.Select(v => ((string)v["name"]!, (string?)v["unit"], (string)v["read"]!)));
        var order = JsonNode.Parse(File.ReadAllText(Path.Combine(PinnedFile.Folder, "sim-variables.json")))!.AsArray().Select(v => (string)v!["name"]!).ToList();
        PinnedFile.Check("sim-variables", new JsonArray(now.OrderBy(v => order.IndexOf((string)v["name"]!) is >= 0 and var at ? at : int.MaxValue).ToArray<JsonNode>()));
    }

    [Fact]
    public void The_limits_and_which_address_is_whose()
    {
        string[] addresses =
        [
            "https://www.simbrief.com/api/xml.fetcher.php", "https://dispatch.simbrief.com/options/custom", "https://status.vatsim.net/status.json",
            "https://data.vatsim.net/v3/vatsim-data.json", "https://data.vatsim.net/v3/afv-atis-data.json", "https://api.vatsim.net/v2/members/1/flightplans",
            "https://my.vatsim.net/api/v2/events/latest", "https://auth.vatsim.net/", "https://fr24api.flightradar24.com/api/usage",
            "https://api.adsb.lol/v2/callsign/WPT101", "https://aviationweather.gov/api/data/taf", $"https://{PinnedRun.Site}/",
            WayPoint.Core.Updates.LatestFile.Address.AbsoluteUri, WayPoint.Core.Updates.AppVersionsFile.Address.AbsoluteUri, "https://api.github.com/repos/example/tool/releases/latest", "https://api.github.com/", "https://github.com/", "https://release-assets.githubusercontent.com/file",
            "https://objects.githubusercontent.com/file", "https://identity.api.navigraph.com/", "https://example.com/",
        ];
        PinnedFile.Check("outside-limits", new JsonObject
        {
            ["limits"] = new JsonArray(OutsideSite.All.Select(s => (site: s, limit: OutsideLimits.Of(s))).Select(l => (JsonNode)new JsonObject
            {
                ["site"] = l.site, ["name"] = l.limit.Name, ["gapSeconds"] = l.limit.Gap.TotalSeconds,
                ["perHour"] = l.limit.PerHour, ["perDay"] = l.limit.PerDay,
            }).ToArray()),
            ["addresses"] = new JsonObject(addresses.Select(a => KeyValuePair.Create(a, (JsonNode?)(OutsideLimits.Of(new Uri(a)) ?? "refused")))),
        });
    }

    /// <summary>
    /// Through the one place that makes the sign-in pages, from what the program's own plugins declare. The window host is
    /// a stand-in: no page is opened.
    /// </summary>
    [Fact]
    public void Each_sign_in_page_s_start_and_what_its_window_may_show()
    {
        var airline = AirlineSite.Parse(PinnedRun.Site)!;
        var pages = new ScriptedPages();
        var plugins = Support.BuiltIns();
        var sessions = new SiteSessions(pages, new ManualClock(), new PluginPages(pages, () => plugins) { PilotsHost = _ => airline.Host }.SignIn);
        // Every origin of every page, asked of each page, with an address made to look like it and a plain one.
        var asked = SimBriefAddress.Origins.Concat(new[] { airline.Host, "vamsys.io" }.Select(h => new Uri($"https://{h}"))).Concat(new[] { "my", "auth" }.Select(h => new Uri($"https://{h}.vatsim.net"))).Select(o => o.AbsoluteUri)
            .Append("https://example.com/").Append("http://my.vatsim.net/").Append("https://my.vatsim.net.example.com/").ToList();
        PinnedFile.Check("sign-in-pages", new JsonArray(new[] { ("SimBrief", SessionSite.SimBrief), ("Vamsys", SessionSite.Vamsys), ("Vatsim", SessionSite.Vatsim) }.Select(s =>
        {
            var (site, key) = s;
            sessions.SignIn(key);
            var request = pages.Window.Request;
            return (JsonNode)new JsonObject
            {
                ["site"] = site, ["title"] = request.Title, ["start"] = request.Start.AbsoluteUri,
                ["pages"] = new JsonObject(asked.Select(a => KeyValuePair.Create(a, (JsonNode?)request.Rules.Page(new(a), clicked: true).ToString()))),
            };
        }).ToArray()));
    }

    [Fact]
    public async Task Every_route()
    {
        await using var run = await PinnedRun.Start(null);
        PinnedFile.Check("routes", PinnedFile.Of(run.Routes().SelectMany(e =>
            (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["ANY"]).Select(m => (Path: e.RoutePattern.RawText, Method: m,
                Pc: e.Metadata.Any(x => x.GetType().Name == "PcOnly"), Open: e.Metadata.GetMetadata<OpenWhileLocked>() is not null)))
            .OrderBy(r => r.Path, StringComparer.Ordinal).ThenBy(r => r.Method, StringComparer.Ordinal)
            .Select(r => $"{r.Method} {r.Path}{(r.Pc ? " (this PC only)" : "")}{(r.Open ? " (also while locked)" : "")}")));
    }

    /// <summary>
    /// The pin was read from the built detector, when that called Windows itself. The plugins declare the places now, so the same
    /// list is made of what the detector asks a made-up PC for and of where it finds a file there: each name with the hive or
    /// folder it is right under. The PC's lists of installed programs and what lies deeper in a folder stand alone, as pinned.
    /// </summary>
    [Fact]
    public void What_the_detector_reads()
    {
        HashSet<(string? Under, string? Name)> places = [];
        void Say(params string?[] names) => places.UnionWith(names.Where(n => n is not null).Select(n => ((string?)null, n)));
        void Below(string root, string file, Environment.SpecialFolder? folder = null)
        {
            var parts = Path.GetRelativePath(root, file).Split('\\').Select(p => p.EndsWith(".exe", StringComparison.Ordinal) ? ".exe" : p).ToList();
            if (folder is not null) places.Add(($"folder: {folder}", parts[0]));
            Say([.. folder is null ? parts : parts.Skip(1)]);
        }
        using var pc = new MadeUpPc();
        pc.InstallAll();
        var plugins = Support.BuiltIns();
        var detector = pc.Detector(plugins);
        WayPoint.Core.Plugins.Contracts.ProgramAccess Of(string tool) => plugins.Find(tool)!.Manifest!.Program!;

        Assert.All(detector.Detect(), t => Assert.True(t.Found, t.Id.ToString()));
        Say([.. detector.Detect().Select(t => t.Via)]);
        Assert.NotNull(detector.Executable(ProgramId.ActiveSky));
        Below(pc.InstallFolders[ProgramId.Gsx], detector.Executable(ProgramId.Gsx)!);
        Below(pc.InstallFolders[ProgramId.Pegasus], detector.Executable(ProgramId.Pegasus)!);
        Below(pc.Roaming, detector.Executable(ProgramId.Any2Gsx)!, Environment.SpecialFolder.ApplicationData);
        // The two that are known by a name in the lists.
        Say(Of(ProgramId.Gsx).Record!.Text, Of(ProgramId.ActiveSky).Record!.Text);

        Below(pc.InstallFolders[ProgramId.Pegasus], pc.Finder.ReadFolder(Of(ProgramId.Pegasus))!);
        // An install folder on the network is not looked in: the documented place.
        const string network = @"\\";
        pc.Registry.Set(MadeUpPc.PegasusKey, "InstallLocation", network + @"server\share");
        Below(pc.Local, pc.Finder.ReadFolder(Of(ProgramId.Pegasus))!, Environment.SpecialFolder.LocalApplicationData);
        Say(network);

        // The other copy of the sim, by the beginning of its folder's name.
        const string store = "Microsoft.Limitless";
        pc.Registry.Remove(MadeUpPc.SteamKey);
        pc.Folder(pc.Local, "Packages", store[..^1]);
        Assert.False(detector.Detect()[0].Found);
        pc.Folder(pc.Local, "Packages", store + "_example");
        Assert.True(detector.Detect()[0].Found);
        Say(detector.Detect()[0].Via, store + "*");
        places.Add(("folder: LocalApplicationData", "Packages"));

        foreach (var (root, key, name) in pc.Registry.Asked)
        {
            var hive = $"registry: {(root == WayPoint.Core.Plugins.Contracts.RegistryRoot.User ? "CurrentUser" : "LocalMachine")}";
            var list = MadeUpPc.MachineLists.FirstOrDefault(l => key.StartsWith(l, StringComparison.Ordinal));
            places.Add((hive, list is null ? key : null));
            Say(list, name);
        }
        // Which hive is whose, and which half of the registry: of the one class that opens it. What opens a key names no hive itself.
        Assert.Equal(Microsoft.Win32.RegistryHive.CurrentUser, WindowsRegistry.HiveOf(WayPoint.Core.Plugins.Contracts.RegistryRoot.User));
        Assert.Equal(Microsoft.Win32.RegistryHive.LocalMachine, WindowsRegistry.HiveOf(WayPoint.Core.Plugins.Contracts.RegistryRoot.Machine));
        Assert.Equal([View + "Registry64"], typeof(WindowsRegistry).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.Name != nameof(WindowsRegistry.HiveOf)).SelectMany(Places));
        Say(View + "Registry64");

        PinnedFile.Check("detector", new JsonArray(places.OrderBy(p => p.Under, StringComparer.Ordinal).ThenBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => (JsonNode)new JsonObject { ["under"] = p.Under, ["name"] = p.Name }).ToArray()));
    }

    private const string View = "registry view: ";

    [Fact]
    public void The_other_half_of_the_registry_reads_as_another_place()
    {
        static Microsoft.Win32.RegistryView Wide() => Microsoft.Win32.RegistryView.Registry64;
        static Microsoft.Win32.RegistryView Narrow() => Microsoft.Win32.RegistryView.Registry32;
        Assert.Equal([View + "Registry64"], Places(((Func<Microsoft.Win32.RegistryView>)Wide).Method));
        Assert.Equal([View + "Registry32"], Places(((Func<Microsoft.Win32.RegistryView>)Narrow).Method));
    }

    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(c => c.Value);

    /// <summary>The registry hives and views a method names.</summary>
    private static List<string> Places(MethodBase method)
    {
        List<string> said = [];
        var il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        for (var at = 0; at < il.Length;)
        {
            var code = il[at] == 0xFE ? Codes[(short)(0xFE00 | il[at + 1])] : Codes[il[at]];
            at += code.Size;
            var number = code == OpCodes.Ldc_I4 ? BitConverter.ToInt32(il, at) : code == OpCodes.Ldc_I4_S ? (sbyte)il[at] : 0;
            if (number is unchecked((int)0x80000001) or unchecked((int)0x80000002)) said.Add($"registry: {(Microsoft.Win32.RegistryHive)number}");
            // Which half of the registry is read: an entry of its own.
            if (number is (int)Microsoft.Win32.RegistryView.Registry64 or (int)Microsoft.Win32.RegistryView.Registry32)
                said.Add($"{View}{(Microsoft.Win32.RegistryView)number}");
            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
                _ => 4,
            };
        }
        return said;
    }

    [Fact]
    public void What_a_reset_says_takes_and_copies()
    {
        using var away = new TempFolder();
        string[] names =
        [
            "settings.json", "settings.unreadable.json", "fr24.dat", "pin.dat", "devices.dat", "window.json", "aircraft.json", "vatsim-events.json",
            "pegasus-report.json", "waypoint.sqlite", "waypoint.sqlite-wal", WayPoint.Core.Outside.OutsideCalls.FileName, WayPoint.Core.Booking.BookingPressFile.FileName, WayPoint.Core.Updates.AppVersionsFile.FileName, .. FolderReset.SettingsParts.Where(p => p.EndsWith(".json")),
            "wallpapers/one.jpg", "window-profile/Cookies", "app-profile/Local State", "replay/settings.json",
            "backups/waypoint-20260110T100000Z-v10.sqlite", "logs/waypoint.log", FolderReset.Marker,
        ];
        JsonNode Kind(ResetKind kind)
        {
            using var data = new TempFolder();
            foreach (var name in names.Distinct())
            {
                var path = Path.Combine(data.Path, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "{}");
            }
            var zip = Path.Combine(away.Path, $"{kind}.zip");
            var reset = new FolderReset(data.Path);
            reset.SaveCopy(zip);
            using var copy = ZipFile.OpenRead(zip);
            var held = copy.Entries.Select(e => e.FullName).ToHashSet();
            var says = FolderReset.Outline(kind);
            return new JsonObject
            {
                ["goes"] = PinnedFile.Of(says.Goes), ["stays"] = PinnedFile.Of(says.Stays), ["untouched"] = PinnedFile.Of(says.Untouched),
                ["copyHolds"] = PinnedFile.Of(held.Order(StringComparer.Ordinal)),
                ["copyLeavesOut"] = PinnedFile.Of(names.Distinct().Except(held).Order(StringComparer.Ordinal)),
                ["removes"] = PinnedFile.Of(reset.Run(kind).Removed.Order(StringComparer.Ordinal)),
            };
        }
        PinnedFile.Check("reset", new JsonObject { ["settings"] = Kind(ResetKind.Settings), ["everything"] = Kind(ResetKind.Everything) });
    }

    /// <summary>The names a settings file has when every value is set: a file of today must still be read by a later version.</summary>
    [Fact]
    public void The_names_in_a_settings_file()
    {
        using var folder = new TempFolder();
        var all = PinnedRun.Everything with
        {
            FinishedLater = true, PlannerSkipped = true, Proof = new("XEXA", "XEXB", Support.T0), LastScenario = Tools.JustFly, LastScenarioAt = Support.T0,
            KeepOpen = ["vpilot"], DontStart = ["vpilot"], StartOrder = ["activeSky", "msfs2024"], PhoneAddress = "192.168.0.20",
            Apps = [new("example", "Example Tool", @"C:\ExampleApps\Example Tool\ExampleTool.exe", "AB12", true, AppMoment.BeforeSim, true, "--example")],
            Wallpaper = new("example"), Notifications = new(), SimTablet = true, CommunityFolder = @"C:\ExampleApps\Community", SimTabletPc = "example-pc",
        };
        new JsonSettingsStore(folder.Path, _ => { }).Save(all);
        var written = JsonNode.Parse(File.ReadAllText(Path.Combine(folder.Path, "settings.json")))!;
        List<string> names = [];
        void Walk(JsonNode? node, string at)
        {
            Assert.True(node is not null, $"{at} has no value here: give it one, so its name and what is in it are pinned.");
            if (node is JsonObject o) foreach (var (key, value) in o) Walk(value, at.Length == 0 ? key : $"{at}.{key}");
            else if (node is JsonArray a) Walk(a[0], at + "[]");
            else names.Add($"{at}: {node.GetValueKind() switch { System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => "yes or no", var k => k.ToString().ToLowerInvariant() }}");
        }
        Walk(written, "");
        PinnedFile.Check("settings-names", PinnedFile.Of(names.Order(StringComparer.Ordinal)));
    }
}
