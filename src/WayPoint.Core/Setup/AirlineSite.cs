using System.Net;
using System.Text.Json.Serialization;

namespace WayPoint.Core.Setup;

/// <summary>The address of the pilot's airline site (https, a named host). The real opener never logs it; the fake one logs the address it would open.</summary>
public sealed record AirlineSite(string Address)
{
    [JsonIgnore] public Uri Uri => new(Address);

    [JsonIgnore] public string Host => Uri.IdnHost;

    public static AirlineSite? Parse(string? typed)
    {
        var text = (typed ?? "").Trim();
        if (text.Length is 0 or > 300 || text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))) return null;
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0 || !uri.IsDefaultPort) return null;
        var host = uri.IdnHost;
        if (!host.Contains('.') || host.EndsWith('.') || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || IPAddress.TryParse(host.Trim('[', ']'), out _) || uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6) return null;
        var last = host[(host.LastIndexOf('.') + 1)..];
        if (last.All(char.IsAsciiDigit) || last.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return null;
        var path = uri.AbsolutePath == "/" ? "" : uri.AbsolutePath;
        var address = $"https://{host.ToLowerInvariant()}{path}";
        return address.Length > 300 ? null : new(address);
    }

    /// <summary>Only the saved host, over https on the default port, without user info.</summary>
    public bool Covers(Uri address) =>
        address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps && address.IsDefaultPort && address.UserInfo.Length == 0
        && string.Equals(address.IdnHost, Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>What may stand in a log line: the host is not named.</summary>
    public override string ToString() => $"airline site (…{Host.Length})";
}
