using System.Net;
using System.Net.Sockets;

namespace WayPoint.Core.Lock;

public sealed record NicAddress(string Interface, IPAddress Address, bool Up, bool Loopback, bool Tunnel, bool HasIpv4Gateway);

public sealed record HomeAddress(string Address, string Name, bool Preferred);

public interface IHomeNetwork
{
    IReadOnlyList<NicAddress> Read();
}

/// <summary>Which of this PC's addresses a phone on the home network could reach.</summary>
public static class HomeAddresses
{
    /// <summary>The private IPv4 addresses of interfaces that are up. The one with a default gateway comes first and is preferred.</summary>
    public static IReadOnlyList<HomeAddress> Rank(IEnumerable<NicAddress> nics)
    {
        var usable = nics
            .Where(n => n is { Up: true, Loopback: false, Tunnel: false } && IsPrivate(n.Address))
            .DistinctBy(n => n.Address.ToString())
            .OrderByDescending(n => n.HasIpv4Gateway)
            .ThenBy(n => n.Interface, StringComparer.OrdinalIgnoreCase)
            .ThenBy(n => n.Address.GetAddressBytes(), Comparer<byte[]>.Create((a, b) => a.AsSpan().SequenceCompareTo(b)))
            .ToList();
        return usable.Select((n, i) => new HomeAddress(n.Address.ToString(), n.Interface, i == 0 && n.HasIpv4Gateway)).ToList();
    }

    /// <summary>10/8, 172.16/12 and 192.168/16: IPv4 only. Not link-local, not 100.64/10, not public.</summary>
    public static bool IsPrivate(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
