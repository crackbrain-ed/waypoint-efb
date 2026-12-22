using System.ComponentModel;
using System.Diagnostics;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>
/// Opens SimBrief's planning page, the VATSIM filing page, the pilot's own flight on the map of a flying network and the saved
/// airline site in the default browser, and besides
/// those only an https link the pilot clicked in wayPoint's own window.
/// </summary>
public sealed class ShellUrlOpener(Action<string> log) : IUrlOpener
{
    public Func<AirlineSite?> Airline { get; set; } = () => null;

    /// <summary>The plugins, whose links lead to the hosts they declared.</summary>
    public Func<PluginRegistry?> Plugins { get; init; } = () => null;

    public static bool Allowed(Uri address, AirlineSite? site = null, PluginRegistry? plugins = null) =>
        address is { Scheme: "https", Host: "dispatch.simbrief.com", IsDefaultPort: true, UserInfo: "" }
        || FilingAddress.Parse(address.AbsoluteUri) is not null
        || plugins?.Filling<IFlyingNetwork>().Any(n => PluginLink.Of(n.Plugin.Manifest!, address.OriginalString) is not null) == true
        || site?.Covers(address) == true;

    public void Open(Uri address)
    {
        if (!Allowed(address, Airline(), Plugins()))
        {
            // No host is named: it may be the airline's.
            log("Refused to open an address.");
            return;
        }
        Start(address);
    }

    public void OpenClicked(Uri address)
    {
        if (address is not { Scheme: "https", UserInfo: "" })
        {
            log("Refused to open an address.");
            return;
        }
        Start(address);
    }

    private void Start(Uri address)
    {
        try { Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            log($"The browser could not be opened: {e.GetType().Name}");
        }
    }
}
