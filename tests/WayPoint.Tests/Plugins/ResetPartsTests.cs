using System.Collections.Immutable;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Reset;
using WayPoint.Plugins;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K25: what a reset takes of the plugins comes from what they declare, whatever has become of them.</summary>
public sealed class ResetPartsTests : IDisposable
{
    /// <summary>The setup of 1.0.12, name by name, and the pilot's answers to newer versions of their apps and the projects they named.</summary>
    private static readonly string[] Of1012 =
    [
        "app-profile", "app-projects.json", "app-versions-told.json", "devices.dat", "fr24.dat", "jumpseat.json", "keys", "pin.dat", "settings.json", "settings.unreadable.json", "simbrief-airframes.json",
        "simbrief-profiles.json", "vamsys-airport.json", "vamsys-lists.json", "wallpapers", "window-profile", "window.json",
    ];

    /// <summary>What stays when the settings are reset.</summary>
    private static readonly string[] Kept = ["waypoint.sqlite", "aircraft.json", "pegasus-report.json", "vatsim-events.json", "outside-calls.json", "booking-presses.json", "app-versions.json", "logs", "backups", "replay"];

    private readonly TempFolder _data = new();
    public void Dispose() => _data.Dispose();

    private string At(string name) => Path.Combine(_data.Path, name);

    private void Fill()
    {
        foreach (var name in Of1012.Concat(Kept))
        {
            var file = Path.HasExtension(name) ? At(name) : Path.Combine(At(name), "example");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "{}");
        }
    }

    private string[] Left() => [.. Directory.EnumerateFileSystemEntries(_data.Path).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal)];

    private sealed class As(PluginManifest manifest) : IPlugin
    {
        public PluginManifest Manifest => manifest;
    }

    [Fact]
    public void The_parts_are_those_of_1_0_12_name_by_name() =>
        Assert.Equal(Of1012, new WayPoint.Core.Reset.FolderReset(_data.Path, BuiltIn.All).SettingsParts.Order(StringComparer.Ordinal));

    /// <summary>No secret, no sign-in and no file of the setup stays, and nothing else goes: not even what only looks like one.</summary>
    [Theory]
    [InlineData("in order")]
    [InlineData("refused")]
    public void The_same_goes_and_stays_whatever_has_become_of_the_plugins(string how)
    {
        IReadOnlyList<Func<IPlugin>> plugins = how switch
        {
            "refused" => [.. BuiltIn.All.Select(make => (Func<IPlugin>)(() => new As(make().Manifest with { Icon = "nobody knows it" })))],
            _ => BuiltIn.All,
        };
        if (how == "refused") Assert.All(Registries.Start(plugins, _ => { }).All, p => Assert.NotNull(p.Failed));
        Fill();
        string[] strays = ["x.dat", "other.dat", "x-profiles.json", "x-airframes.json", "y-airport.json", "y-lists.json", "vamsys-airport.json.txt"];
        foreach (var stray in strays) File.WriteAllText(At(stray), "{}");
        // A crash while the flights were kept.
        const string half = "vamsys-lists.json.tmp";
        File.WriteAllText(At(half), "{}");
        var done = new WayPoint.Core.Reset.FolderReset(_data.Path, plugins).Run(ResetKind.Settings);
        Assert.Empty(done.Failed);
        Assert.Equal(Of1012.Append(half).Order(StringComparer.Ordinal), done.Removed.Order(StringComparer.Ordinal));
        Assert.Equal(Kept.Concat(strays).Order(StringComparer.Ordinal), Left());
        Assert.Empty(done.Unread);
        Assert.Empty(done.Left);
    }

    /// <summary>What a plugin declares can't be read: its files stay, and the reset says so, a key among them by its file. The rest goes.</summary>
    [Fact]
    public void The_files_of_a_plugin_that_can_not_be_read_stay_and_the_reset_says_so()
    {
        IPlugin Instead(IPlugin p) => p.Manifest.Id switch
        {
            "fr24" => throw new InvalidOperationException("an example"),
            "vamsys" or "simbrief" => new As(p.Manifest with { SetupFiles = null! }),
            _ => p,
        };
        var place = BuiltIn.All.Select(make => make().Manifest.Id).ToList().IndexOf("fr24") + 1;
        Func<IPlugin>[] plugins = [.. BuiltIn.All.Select(make => (Func<IPlugin>)(() => Instead(make())))];
        Fill();
        File.WriteAllText(At("Private note.dat"), "{}");
        string[] left = ["fr24.dat", "simbrief-airframes.json", "simbrief-profiles.json", "vamsys-airport.json", "vamsys-lists.json"];
        var reset = new WayPoint.Core.Reset.FolderReset(_data.Path, plugins);
        // The sheet tells it before the press, and only where they stay.
        var told = Assert.Single(reset.Outline(ResetKind.Settings).Stays, l => l.StartsWith("Files of a plugin that can't be read now. One may be a saved key: "));
        Assert.All(left, file => Assert.Contains(file, told));
        Assert.DoesNotContain("Private", told);
        Assert.Empty(reset.Outline(ResetKind.Everything).Stays);
        var done = reset.Run(ResetKind.Settings);
        Assert.Equal(Kept.Concat(left).Append("Private note.dat").Order(StringComparer.Ordinal), Left());
        Assert.Equal(new[] { "SimBrief", "vAMSYS", $"plugin {place}" }.Order(), done.Unread.Order());
        Assert.Equal(left, done.Left.Order());
        Assert.Empty(new WayPoint.Core.Reset.FolderReset(_data.Path, plugins).Run(ResetKind.Everything).Left);
        Assert.Equal(["replay"], Left());
    }

    /// <summary>The slots as wayPoint itself saves them: beside the settings, and in their folder.</summary>
    [Fact]
    public void No_slot_of_a_secret_is_left_by_either_reset()
    {
        var other = Manifested("example", PluginKind.Network, Capability.Secret) with
        {
            Settings = [new("key", SettingKind.Secret, "Example key") { Saved = "exampleKey", Shapes = [new(ShapeKind.Token, 16, 64)] }],
        };
        foreach (var kind in Enum.GetValues<ResetKind>())
        {
            var slots = new SecretSlots(_data.Path, new FakeProtector(), _ => { });
            foreach (var plugin in new[] { BuiltIn.KeyedFlights, other }) Assert.True(slots.For(plugin)!.Save(SecretKey.Parse("tok-abcdefghijklmnop-WXYZ")!));
            Assert.Equal(["fr24.dat", "keys"], Left());
            new WayPoint.Core.Reset.FolderReset(_data.Path, [() => new As(BuiltIn.KeyedFlights), () => new As(other)]).Run(kind);
            Assert.Empty(Left());
        }
    }

    [Theory]
    [InlineData("example-..\\one.json")]
    [InlineData("example-../one.json")]
    [InlineData("..")]
    [InlineData("example")]
    [InlineData("example-one.json\\")]
    [InlineData("C:example-one.json")]
    [InlineData("C:\\example-one.json")]
    [InlineData("\\\\example\\example-one.json")]
    [InlineData("example-one.json:stream")]
    [InlineData("example-one.json ")]
    [InlineData("example-one.json\n")]
    [InlineData("NUL")]
    [InlineData("settings.json")]
    [InlineData("waypoint.sqlite")]
    [InlineData("logs")]
    [InlineData("replay")]
    [InlineData("reset.pending")]
    [InlineData("Example-one.json")]
    // Another plugin's, a report's reminder, a network's events, wayPoint's own count of calls and its list of app versions.
    [InlineData("other-one.json")]
    [InlineData("example-report.json")]
    [InlineData("example-events.json")]
    [InlineData("outside-calls.json", "outside")]
    [InlineData("booking-presses.json", "booking")]
    [InlineData("app-versions.json", "app")]
    [InlineData("app-versions-told.json", "app")]
    [InlineData("app-projects.json", "app")]
    // Windows tells no letter case apart.
    [InlineData("oUtside-calls.json", "oUtside")]
    [InlineData("exAmple-one.json")]
    [InlineData("")]
    [InlineData(null)]
    public void A_file_that_is_not_the_plugins_own_is_refused_at_the_start_and_no_reset_takes_it(string? file, string id = "example")
    {
        var plugin = Manifested(id) with { SetupFiles = ImmutableList.Create(file!) };
        Assert.Equal("it declares a file of its setup that is not valid", ManifestCheck.Refuse(plugin));
        Func<IPlugin>[] all = [() => new As(plugin)];
        Assert.NotNull(Assert.Single(Registries.Start(all, _ => { }).All).Failed);
        Assert.Equal(new WayPoint.Core.Reset.FolderReset(_data.Path, []).SettingsParts, new WayPoint.Core.Reset.FolderReset(_data.Path, all).SettingsParts);
        Assert.Null(ManifestCheck.Refuse(plugin with { SetupFiles = [id + "-one.json"] }));
        Assert.NotNull(ManifestCheck.Refuse(plugin with { SetupFiles = [id + "-one.json", id + "-one.json"] }));
    }

    /// <summary>On Windows one-Two and one-two are one file, so no two plugins may have them.</summary>
    [Fact]
    public void Two_plugins_can_not_declare_one_file_in_two_spellings()
    {
        PluginManifest Of(string id) => Manifested(id) with { SetupFiles = [id + "-one.json"] };
        Func<IPlugin>[] both = [() => new As(Of("example")), () => new As(Of("exAmple"))];
        var all = Registries.Start(both, _ => { }).All;
        Assert.Null(all[0].Failed);
        Assert.Equal("another one has its id", all[1].Failed);
        Assert.Single(new WayPoint.Core.Reset.FolderReset(_data.Path, both).SettingsParts, f => f.EndsWith("-one.json", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What the core writes for a plugin's setup is what the plugin says of it, or the list would be short of it.</summary>
    [Fact]
    public void Each_airline_and_planner_declares_the_files_that_are_kept_for_it()
    {
        var registry = Registries.Start(BuiltIn.All, _ => { });
        foreach (var plugin in registry.All)
            Assert.Equal(plugin.Plugin switch { IAirline => [plugin.Id + "-airport.json", plugin.Id + "-lists.json"], IPlanSource => [plugin.Id + "-profiles.json", plugin.Id + "-airframes.json"], _ => ImmutableList<string>.Empty },
                plugin.Manifest!.SetupFiles);
    }

    [Fact]
    public void The_sheet_names_the_plugins_there_are()
    {
        var one = Manifested("one", PluginKind.Network, Capability.Secret) with
        {
            Name = "Example One", SetupFiles = ["one-profiles.json"],
            Settings = [new("key", SettingKind.Secret, "Key") { Saved = "oneKey" }, new("id", SettingKind.Account, "ID") { Saved = "oneId", Shapes = [new(ShapeKind.Text, 1, 9)] }],
        };
        ResetOutline Says(params PluginManifest[] all) => new WayPoint.Core.Reset.FolderReset(_data.Path, all.Select(m => (Func<IPlugin>)(() => new As(m)))).Outline(ResetKind.Settings);
        var said = Says(one);
        Assert.Contains("The Example One profiles you chose for your aircraft", said.Goes);
        Assert.Contains("The Example One key and Example One ID", said.Goes);
        Assert.Contains(Says(one with { Capabilities = [Capability.MakePlan] }).Untouched, l => l == "Bookings and flight plans on Example One: nothing is cancelled");
        // A name that can't be shown is not, and with no plugin there is no line about one.
        Assert.Equal(Says().Goes, Says(one with { Name = "Example\u202e" }).Goes);
        Assert.DoesNotContain(Says().Goes, l => l.Contains("  ") || l.Contains("profiles") || l.Contains("sign-ins"));
    }
}
