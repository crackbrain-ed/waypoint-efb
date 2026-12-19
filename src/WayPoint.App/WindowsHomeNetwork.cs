using System.Net.NetworkInformation;
using System.Net.Sockets;
using WayPoint.Core.Lock;

namespace WayPoint.App;

/// <summary>Reads this PC's network interfaces. Nothing is sent anywhere.</summary>
public sealed class WindowsHomeNetwork : IHomeNetwork
{
    public IReadOnlyList<NicAddress> Read()
    {
        var found = new List<NicAddress>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                var props = nic.GetIPProperties();
                var gateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any));
                var tunnel = nic.NetworkInterfaceType is NetworkInterfaceType.Tunnel;
                var loopback = nic.NetworkInterfaceType is NetworkInterfaceType.Loopback;
                foreach (var unicast in props.UnicastAddresses)
                    found.Add(new NicAddress(nic.Name, unicast.Address, nic.OperationalStatus == OperationalStatus.Up, loopback, tunnel, gateway));
            }
        }
        catch (Exception e) when (e is NetworkInformationException or InvalidOperationException) { }
        return found;
    }
}
