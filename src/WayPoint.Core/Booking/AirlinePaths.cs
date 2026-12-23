using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Booking;

public enum BookingPageKind { Routes, Dispatch, Booking, AirlineChoice, Other }

/// <summary>Which page of the airline's an address is, by the paths its plugin declared and by nothing on the page.</summary>
/// <param name="Routes">The list of flights.</param>
/// <param name="Form">What every flight's form begins with; <paramref name="FormParts"/> more parts follow.</param>
public sealed partial record AirlinePaths(string Routes, string? Choice = null, string? Booking = null, string? Form = null, int FormParts = 0)
{
    public static AirlinePaths Of(PluginAirline a) => new(a.Flights, a.Choice, a.Booking, a.Books?.Form, a.Books?.FormParts ?? 0);

    [GeneratedRegex(@"^[A-Za-z0-9-]{1,32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    private static string Path(Uri address) => address.AbsolutePath.Length > 1 && address.AbsolutePath.EndsWith('/')
        ? address.AbsolutePath[..^1] : address.AbsolutePath;

    /// <summary>By the path alone.</summary>
    public BookingPageKind Kind(Uri address)
    {
        var path = Path(address);
        if (path == Routes) return BookingPageKind.Routes;
        if (path == Choice) return BookingPageKind.AirlineChoice;
        if (Form is not null && path.StartsWith(Form + "/", StringComparison.Ordinal) && path[(Form.Length + 1)..].Split('/') is var parts
            && parts.Length == FormParts && parts.All(p => p.Length > 0)) return BookingPageKind.Dispatch;
        return Number(address) is null ? BookingPageKind.Other : BookingPageKind.Booking;
    }

    /// <summary>The booking's number on a booking page, or null.</summary>
    public string? Number(Uri address)
    {
        var path = Path(address);
        return Booking is not null && path.StartsWith(Booking + "/", StringComparison.Ordinal) && NumberPattern().IsMatch(path[(Booking.Length + 1)..])
            ? path[(Booking.Length + 1)..] : null;
    }

    /// <summary>What may stand in a log line: no host and no id.</summary>
    public string Shown(Uri address) => Kind(address) switch
    {
        BookingPageKind.Routes => Routes,
        BookingPageKind.Dispatch => Form + string.Concat(Enumerable.Repeat("/…", FormParts)),
        BookingPageKind.Booking => Booking + "/…",
        BookingPageKind.AirlineChoice => Choice!,
        _ => "another page",
    };
}

/// <summary>The airline's site as the pilot saved it. Which of its pages are opened, and all they may show, is what its plugin declared for it.</summary>
public sealed record BookingSite(Uri Start)
{
    /// <summary>The plugin whose site it is; null: the pilot's airline.</summary>
    public string? Airline { get; init; }

    public static BookingSite For(AirlineSite site, string? airline = null) => new(new Uri($"https://{site.Host}")) { Airline = airline };
}
