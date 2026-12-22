using System.ComponentModel;
using System.Diagnostics;
using WayPoint.Core.Network;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>
/// Opens SimBrief's planning page, the VATSIM filing page, the pilot's own flight on VATSIM Radar and the saved airline
/// site in the default browser, and besides
/// those only an https link the pilot clicked in wayPoint's own window.
/// </summary>
public sealed class ShellUrlOpener(Action<string> log) : IUrlOpener
{
    public Func<AirlineSite?> Airline { get; set; } = () => null;

    public static bool Allowed(Uri address, AirlineSite? site = null) =>
        address is { Scheme: "https", Host: "dispatch.simbrief.com", IsDefaultPort: true, UserInfo: "" }
        || FilingAddress.Parse(address.AbsoluteUri) is not null
        || VatsimRadar.Is(address)
        || site?.Covers(address) == true;

    public void Open(Uri address)
    {
        if (!Allowed(address, Airline()))
        {
            // No host is named: it may be the airline's.
            log("Refused to open an address.");
            return;
        }
        Start(address);
    }

    public bool OpenClicked(Uri address)
    {
        if (address is { Scheme: "https", UserInfo: "" }) return Start(address);
        log("Refused to open an address.");
        return false;
    }

    private bool Start(Uri address)
    {
        try
        {
            Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            log($"The browser could not be opened: {e.GetType().Name}");
            return false;
        }
    }
}
