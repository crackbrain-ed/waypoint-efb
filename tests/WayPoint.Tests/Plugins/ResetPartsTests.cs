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
    /// <summary>The setup of 1.0.12, name by name.</summary>
    private static readonly string[] Of1012 =
    [
        "app-profile", "devices.dat", "fr24.dat", "jumpseat.json", "keys", "pin.dat", "settings.json", "settings.unreadable.json", "simbrief-airframes.json",
        "simbrief-profiles.json", "vamsys-airport.json", "wallpapers", "window-profile", "window.json",
    ];

    /// <summary>What stays when the settings are reset.</summary>
    private static readonly string[] Kept = ["waypoint.sqlite", "aircraft.json", "pegasus-report.json", "vatsim-events.json", "outside-calls.json", "logs", "backups", "replay"];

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

    /// <summary>No secret, no sign-in and no file of the setup stays, and nothing else goes.</summary>
    [Theory]
    [InlineData("in order")]
    [InlineData("refused")]
    [InlineData("throws")]
    [InlineData("missing")]
    public void The_same_goes_and_stays_whatever_has_become_of_the_plugins(string how)
    {
        IReadOnlyList<Func<IPlugin>> plugins = how switch
        {
            "refused" => [.. BuiltIn.All.Select(make => (Func<IPlugin>)(() => new As(make().Manifest with { Icon = "nobody knows it" })))],
            "throws" => [.. BuiltIn.All.Select(_ => (Func<IPlugin>)(() => throw new InvalidOperationException()))],
            "missing" => [],
            _ => BuiltIn.All,
        };
        if (how == "refused") Assert.All(Registries.Start(plugins, _ => { }).All, p => Assert.NotNull(p.Failed));
        Fill();
        var done = new WayPoint.Core.Reset.FolderReset(_data.Path, plugins).Run(ResetKind.Settings);
        Assert.Empty(done.Failed);
        Assert.Equal(Kept.Order(StringComparer.Ordinal), Left());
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
            new WayPoint.Core.Reset.FolderReset(_data.Path, []).Run(kind);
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
    // Another plugin's, a report's reminder, a network's events and wayPoint's own count of calls.
    [InlineData("other-one.json")]
    [InlineData("example-report.json")]
    [InlineData("example-events.json")]
    [InlineData("outside-calls.json", "outside")]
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

    /// <summary>What the core writes for a plugin's setup is what the plugin says of it, or the list would be short of it.</summary>
    [Fact]
    public void Each_airline_and_planner_declares_the_files_that_are_kept_for_it()
    {
        var registry = Registries.Start(BuiltIn.All, _ => { });
        foreach (var plugin in registry.All)
            Assert.Equal(plugin.Plugin switch { IAirline => [plugin.Id + "-airport.json"], IPlanSource => [plugin.Id + "-profiles.json", plugin.Id + "-airframes.json"], _ => ImmutableList<string>.Empty },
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
        Assert.Contains(Says(one with { Capabilities = [Capability.MakePlan] }).Untouched, l => l == "Bookings, plans and filings on Example One: nothing is cancelled");
        // A name that can't be shown is not, and with no plugin there is no line about one.
        Assert.Equal(Says().Goes, Says(one with { Name = "Example\u202e" }).Goes);
        Assert.DoesNotContain(Says().Goes, l => l.Contains("  ") || l.Contains("profiles") || l.Contains("sign-ins"));
    }
}
