using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

/// <summary>The built-in airline's pages, as the core has them from what the plugin declares and reads.</summary>
internal static class VamsysPages
{
    public const string Events = "/phoenix/events", Title = "Sign in to vAMSYS · wayPoint";
    public static PluginRegistry Plugins { get; } = Support.BuiltIns();

    /// <summary>The airline at this address, as if it were the one the pilot saved.</summary>
    public static AirlineSource? At(BookingSite site) => new PluginPages(null, () => Plugins) { PilotsHost = () => site.Start.Host }.Airline(site.Start);

    /// <summary>The same with invented pages in the place of the airline's.</summary>
    public static AirlineSource? On(Uri origin, BookingSite site) => new PluginPages(null, () => Plugins, _ => origin) { PilotsHost = () => site.Start.Host }.Airline(site.Start);

    private static readonly AirlineSource Source = At(BookingSite.For(new("https://airline.example")))!;
    public static AirlinePlace Place => Source.Place!;

    private static PageAnswer Answer(string json, string path) => new(1, new("https://airline.example" + path), json);
    /// <summary>What a script returned, through the plugin and the core's own check.</summary>
    public static AirlineLook? List(string json, string path = "/phoenix/flight-center/routes") => Source.ReadAsync(Answer(json, path)).GetAwaiter().GetResult();
    public static AirlineEventsLook? EventsOf(string json) => Source.ReadEventsAsync(Answer(json, Events)).GetAwaiter().GetResult();

    public static AirlinePaths Paths => Place.Paths;
    /// <summary>The scripts of the windows with a press, as they run there.</summary>
    public static string Booking => Place.Books!.Script;
    public static string Jumpseat => Place.Jumpseats!.Script;
    public static string Switch => Place.Switches!.Script;

    public static BookingLook? BookingOf(string json) => Source.ReadBookingAsync(Answer(json, "/"), default).GetAwaiter().GetResult();
    public static JumpseatLook? JumpseatOf(string json) => Source.ReadJumpseatAsync(Answer(json, "/"), default).GetAwaiter().GetResult();

    public static AirlinePage PageOf(Uri address) => ((IAirlinePages)new WayPoint.Plugins.Vamsys.VamsysPlugin()).Read(address.AbsoluteUri, """
        {"ready":true,"origin":1,"path":"/","signIn":false,"robot":false,"listRead":false,"more":false,"pageSize":false,
         "mark":"","rows":[],"from":null,"passengers":null,"level":null,"alternate":null,"aircraft":[]}
        """).Is(out var look) ? look.Page : throw new InvalidOperationException();
}
