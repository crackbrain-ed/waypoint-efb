using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class VatsimRadarTests
{
    private static async Task<TableRig> Flying(TempFolder folder)
    {
        var rig = new TableRig(folder, new ManualClock(), SettingsFile.Readable, TableRig.Content(TableRig.X));
        await rig.Start();
        return rig;
    }

    private static readonly PluginRegistry Plugins = BuiltIns();

    private static Uri For(MemberId id) => Core.NetworkClient.FlightNetwork.Of(Plugins, Roles.Of(Tools.SimBriefVatsim)).MapLink(id)!;

    private static Task<NetworkView> View(TableRig rig) => rig.Do((s, now) => (NetworkView)s.Snapshot(now).Flight!.Network!);

    private static Task<(CommandResult Result, Uri? Address)> Track(TableRig rig) => rig.Do((s, now) => s.Track(s.FlightId!, now));

    [Fact]
    public void The_address_is_the_one_the_sites_copy_link_makes_and_only_that_is_allowed()
    {
        var address = For(MemberId.Parse("9000001")!);
        // No plugin, no link.
        Assert.False(ShellUrlOpener.Allowed(address));
        Assert.Equal("https://vatsim-radar.com/?pilot=9000001", address.OriginalString);
        Assert.True(ShellUrlOpener.Allowed(address, null, Plugins));
        foreach (var other in new[]
        {
            "http://vatsim-radar.com/?pilot=9000001", "https://user@vatsim-radar.com/?pilot=9000001", "https://vatsim-radar.com:444/?pilot=9000001",
            "https://www.vatsim-radar.com/?pilot=9000001", "https://vatsim-radar.com.example/?pilot=9000001", "https://vatsim.net/",
            "https://vatsim-radar.com/?pilot=9000001&x=1", "https://vatsim-radar.com/?pilot=abc", "https://vatsim-radar.com/other?pilot=9000001", "https://vatsim-radar.com/",
            "https://vatsim-radar.com/?pilot=", "https://vatsim-radar.com/?pilot=9000001#x", "https://vatsim-radar.com/?pilot=90000011111", "https://vatsim-radar.com/?pilot=AB1234",
        })
            Assert.False(ShellUrlOpener.Allowed(new Uri(other), null, Plugins), other);
        // An id of another network's makes no link, and a network without a map has none.
        Assert.Null(MapLink.Of(Plugins.Find("vatsim")!.Manifest, new("AB1234")));
        var example = new ExampleNet().Manifest;
        Assert.Null(MapLink.Of(example, new("AB1234")));
        Assert.Equal("https://map.example/AB1234", MapLink.Of(example with { MapStart = "https://map.example/" }, new("AB1234"))!.OriginalString);
    }

    [Fact]
    public async Task The_link_is_there_only_while_VATSIM_shows_the_pilot_online()
    {
        using var folder = new TempFolder();
        await using var rig = await Flying(folder);
        Assert.False((await View(rig)).CanTrack);
        Assert.Equal(CommandResult.NotOnline, (await Track(rig)).Result);

        await rig.Feed(NetFacts.Pilot());
        Assert.True((await View(rig)).CanTrack);
        var (result, address) = await Track(rig);
        Assert.Equal((CommandResult.Ok, For(TableRig.X)), (result, address));
        Assert.Equal(CommandResult.NoFlight, (await rig.Do((s, now) => s.Track("other", now))).Result);

        // The feed goes stale.
        await rig.Wait(600);
        Assert.False((await View(rig)).CanTrack);
        Assert.Null((await Track(rig)).Address);

        await rig.Wait(1);
        await rig.Feed(null);
        Assert.Equal("notConnected", (await View(rig)).State);
        Assert.False((await View(rig)).CanTrack);
    }

    [Fact]
    public async Task An_ID_removed_or_changed_while_online_takes_the_link_away()
    {
        using var folder = new TempFolder();
        await using var rig = await Flying(folder);
        await rig.Feed(NetFacts.Pilot());
        await rig.Save(null);
        Assert.False((await View(rig)).CanTrack);
        await rig.Save(TableRig.Y);
        Assert.False((await View(rig)).CanTrack);
    }

    [Fact]
    public async Task The_id_is_not_in_the_snapshot_while_online()
    {
        using var folder = new TempFolder();
        await using var rig = await Flying(folder);
        await rig.Feed(NetFacts.Pilot());
        var snapshot = await rig.Do((s, now) => System.Text.Json.JsonSerializer.Serialize(s.Snapshot(now), Snapshot.Json));
        Assert.Contains("\"canTrack\":true", snapshot);
        Assert.DoesNotContain(TableRig.X.Value, snapshot);
    }
}
