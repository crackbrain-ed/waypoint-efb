using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>The one VATSIM Radar address wayPoint opens: a pilot's own flight, as the site's "copy link" gives it.</summary>
public static class VatsimRadar
{
    private const string Start = "https://vatsim-radar.com/?pilot=";

    public static Uri For(VatsimId id) => new(Start + id.Value);

    public static bool Is(Uri address) =>
        address.OriginalString.StartsWith(Start, StringComparison.Ordinal)
        && VatsimId.Parse(address.OriginalString[Start.Length..]) is { } id && address.OriginalString == Start + id.Value;
}
