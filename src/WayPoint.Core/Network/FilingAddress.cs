using WayPoint.Core.Pages;
using WayPoint.Core.Plans;

namespace WayPoint.Core.Network;

/// <summary>The one filing address wayPoint opens. The plan's link is untrusted input.</summary>
public static class FilingAddress
{
    private const int MaxLength = 8192;

    /// <summary>VATSIM's own site.</summary>
    public const string Host = "my.vatsim.net";

    /// <summary>The site its plugin declares for the events, which live on the same host.</summary>
    public const string EventsSite = "VatsimEvents";

    /// <summary>Where VATSIM signs the member in. An assumption: not seen on the real site.</summary>
    public const string SignInHost = "auth.vatsim.net";

    /// <summary>All the window may show.</summary>
    public static IReadOnlyList<Uri> Origins { get; } = [new("https://" + Host), new("https://" + SignInHost)];

    public static PlanSite Site { get; } = new(new PageRules(Origins), address => address);

    public static Uri? Parse(string? link) =>
        link is { Length: <= MaxLength } && Uri.TryCreate(link, UriKind.Absolute, out var address)
        && address is { Scheme: "https", Host: Host, IsDefaultPort: true, UserInfo: "", AbsolutePath: "/pilots/flightplan" }
            ? address : null;
}
