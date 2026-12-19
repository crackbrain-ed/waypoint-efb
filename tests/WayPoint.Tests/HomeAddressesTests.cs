using System.Net;
using WayPoint.Core.Lock;

namespace WayPoint.Tests;

public class HomeAddressesTests
{
    private static NicAddress Nic(string name, string ip, bool up = true, bool loop = false, bool tunnel = false, bool gw = false) =>
        new(name, IPAddress.Parse(ip), up, loop, tunnel, gw);

    [Fact]
    public void Only_private_IPv4_of_up_interfaces()
    {
        var ranked = HomeAddresses.Rank([
            Nic("Wi-Fi", "192.168.0.20"), Nic("Eth", "10.1.2.3"), Nic("Auto", "169.254.1.1"), Nic("Cgnat", "100.64.0.9"),
            Nic("Pub", "8.8.8.8"), Nic("Lo", "127.0.0.1", loop: true), Nic("Vpn", "10.9.9.9", tunnel: true),
            Nic("Six", "fd00::1"), Nic("Down", "192.168.5.5", up: false)]);
        Assert.Equal(["10.1.2.3", "192.168.0.20"], ranked.Select(r => r.Address));
    }

    [Fact]
    public void The_172_range_is_16_to_31_only()
    {
        Assert.False(HomeAddresses.IsPrivate(IPAddress.Parse("172.15.0.1")));
        Assert.True(HomeAddresses.IsPrivate(IPAddress.Parse("172.16.0.1")));
        Assert.True(HomeAddresses.IsPrivate(IPAddress.Parse("172.31.255.1")));
        Assert.False(HomeAddresses.IsPrivate(IPAddress.Parse("172.32.0.1")));
    }

    [Fact]
    public void The_interface_with_a_gateway_is_preferred()
    {
        var ranked = HomeAddresses.Rank([Nic("A-lan", "10.0.0.2"), Nic("Z-wifi", "192.168.1.9", gw: true)]);
        Assert.Equal("192.168.1.9", ranked[0].Address);
        Assert.True(ranked[0].Preferred);
        Assert.False(ranked[1].Preferred);
    }

    [Fact]
    public void Several_addresses_keep_a_stable_order()
    {
        var nics = new[] { Nic("Wi-Fi", "192.168.0.30"), Nic("Wi-Fi", "192.168.0.20"), Nic("Eth", "10.0.0.7") };
        var one = HomeAddresses.Rank(nics).Select(r => r.Address).ToList();
        var two = HomeAddresses.Rank(nics.Reverse()).Select(r => r.Address).ToList();
        Assert.Equal(["10.0.0.7", "192.168.0.20", "192.168.0.30"], one);
        Assert.Equal(one, two);
    }

    [Fact]
    public void None_gives_an_empty_list() => Assert.Empty(HomeAddresses.Rank([]));
}
