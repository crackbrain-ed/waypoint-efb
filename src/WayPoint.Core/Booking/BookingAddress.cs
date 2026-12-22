using System.Text.RegularExpressions;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Booking;

public enum BookingPageKind { Routes, Dispatch, Booking, AirlineChoice, Other }

/// <summary>
/// The only addresses of vAMSYS. The paths are as the integration notes give them; that an airline's own domain serves
/// the same ones, and that sign-in runs on the airline's host or vamsys.io, is not proven.
/// </summary>
public static partial class BookingAddress
{
    public const string RoutesPath = "/phoenix/flight-center/routes";
    public const string SignInHost = "vamsys.io";
    /// <summary>The sites its plugin declares for the two presses, each with a line of its own.</summary>
    public const string PressSite = "VamsysBooking", JumpseatSite = "VamsysJumpseat";
    private const string DispatchPath = "/phoenix/flight-center/dispatch/";
    private const string BookingPath = "/phoenix/flight-center/booking/";
    private const string ChoicePath = "/select";

    [GeneratedRegex(@"^[A-Za-z0-9-]{1,32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    /// <summary>The pages wayPoint's own window may show.</summary>
    public static IReadOnlyList<Uri> Origins(AirlineSite site) =>
        new[] { new Uri($"https://{site.Host}"), new Uri($"https://{SignInHost}") }.Distinct().ToList();

    private static string Path(Uri address) => address.AbsolutePath.Length > 1 && address.AbsolutePath.EndsWith('/')
        ? address.AbsolutePath[..^1] : address.AbsolutePath;

    /// <summary>By the path alone.</summary>
    public static BookingPageKind Kind(Uri address)
    {
        var path = Path(address);
        if (path == RoutesPath) return BookingPageKind.Routes;
        if (path == ChoicePath) return BookingPageKind.AirlineChoice;
        if (path.StartsWith(DispatchPath, StringComparison.Ordinal) && path[DispatchPath.Length..].Split('/') is [{ Length: > 0 }, { Length: > 0 }])
            return BookingPageKind.Dispatch;
        return Number(address) is null ? BookingPageKind.Other : BookingPageKind.Booking;
    }

    /// <summary>The airline choice page on the host of a start address.</summary>
    public static Uri Choice(Uri start) => new(start, ChoicePath);

    /// <summary>The open booking, on the host of a start address: the menu's "View Booking".</summary>
    public static Uri Open(Uri start) => new(start, BookingPath.TrimEnd('/'));

    /// <summary>The booking's number on a booking page, or null.</summary>
    public static string? Number(Uri address)
    {
        var path = Path(address);
        return path.StartsWith(BookingPath, StringComparison.Ordinal) && NumberPattern().IsMatch(path[BookingPath.Length..])
            ? path[BookingPath.Length..] : null;
    }

    /// <summary>What may stand in a log line: no host and no id.</summary>
    public static string Shown(Uri address) => Kind(address) switch
    {
        BookingPageKind.Routes => RoutesPath,
        BookingPageKind.Dispatch => DispatchPath + "…/…",
        BookingPageKind.Booking => BookingPath + "…",
        BookingPageKind.AirlineChoice => ChoicePath,
        _ => "another page",
    };
}

/// <summary>Where the window goes for one airline.</summary>
public sealed record BookingSite(PageRules Rules, Uri Start)
{
    public static BookingSite For(AirlineSite site) =>
        new(new PageRules(BookingAddress.Origins(site)), new Uri($"https://{site.Host}{BookingAddress.RoutesPath}"));
}
