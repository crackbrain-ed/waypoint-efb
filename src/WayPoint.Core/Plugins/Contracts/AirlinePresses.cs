using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What one look at a page of the booking said. Texts are for comparison and for the ask only, never logged or stored.</summary>
/// <param name="Origin">Which document it was, as the page itself tells it.</param>
/// <param name="AdditionalBooking">The page says that a booking is open.</param>
/// <param name="ListRead">There is a list of flights, be it empty.</param>
/// <param name="Departures">The airports its flights leave from.</param>
/// <param name="Matches">How many of its rows are the asked flight.</param>
/// <param name="More">It has a next page.</param>
/// <param name="From">This and those after it are the form's; null where it has no such field.</param>
/// <param name="AircraftOptions">How many of the aircraft offered are the asked one.</param>
/// <param name="TimeKind">time, datetime-local or text: how the form takes the departure.</param>
/// <param name="Zones">What the form says of the time zone: UTC, or UTC with an offset.</param>
/// <param name="NetworkOffered">The form offers the asked network.</param>
/// <param name="ReadyToDispatch">The form says it can be sent.</param>
/// <param name="Buttons">How many different buttons book.</param>
/// <param name="Messages">What the page refuses or asks, in its own words.</param>
/// <param name="PageMark">Another one for other rows.</param>
public sealed record BookingLook(bool Ready, double Origin, string Path, bool SignIn,
    bool AdditionalBooking, bool ListRead, ImmutableList<string> Departures, int Matches, bool More,
    string? From, string? To, string? Aircraft, int AircraftOptions, string? Callsign,
    string? Time, string? TimeKind, ImmutableList<string> Zones, string? Network, bool NetworkOffered,
    bool ReadyToDispatch, int Buttons, ImmutableList<string> Messages, bool Robot = false, bool PageSizeOffered = false,
    string PageMark = "")
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static BookingLook Checking(Uri address) => new(true, 0, address.AbsolutePath, false, false, false, [], 0, false, null, null, null, 0,
        null, null, null, [], null, false, false, 0, [], Robot: true);

    /// <summary>The page that says the airline was switched elsewhere. Nothing is pressed on it.</summary>
    public bool Changed { get; init; }
    /// <summary>Null: not told.</summary>
    public MustRead? Notices { get; init; }
}

/// <summary>What one look at the page of the flights and its jumpseat box said. Texts are for comparison only, never logged or stored.</summary>
/// <param name="Booking">A booking is open, and then no jumpseat is offered.</param>
/// <param name="Buttons">How many buttons open the box.</param>
/// <param name="Box">The jumpseat box is open.</param>
/// <param name="Known">The box holds the known parts and nothing else.</param>
/// <param name="At">Where the box says the pilot is.</param>
/// <param name="Chosen">The airport its picker shows.</param>
/// <param name="Options">How many airports the picker lists now; <paramref name="Mark"/> changes with them.</param>
/// <param name="Matches">Those that are the asked one.</param>
/// <param name="Arrived">The airport the page says the pilot was moved to.</param>
/// <param name="Menu">Where the page's menu has the pilot.</param>
/// <param name="Same">The page is open at the airline it was asked for: the pilot's username there is the one given. The name itself does not leave the page.</param>
public sealed record JumpseatLook(bool Ready, double Origin, string Host, string Path, bool SignIn, bool Robot, bool Booking, int Buttons,
    bool Box, bool Known, string? At, string? Chosen, bool Search, bool Loading, int Options, int Matches, string Mark,
    ImmutableList<string> Messages, string? Arrived, string? Menu, bool Same)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static JumpseatLook Checking(Uri address) =>
        new(true, 0, address.Authority, address.AbsolutePath, false, true, false, 0, false, false, null, null, false, false, 0, 0, "", [], null, null, false);

    /// <summary>The page that says the airline was switched elsewhere. Nothing is pressed on it.</summary>
    public bool Changed { get; init; }
    /// <summary>Null: not told.</summary>
    public MustRead? Notices { get; init; }
}

/// <summary>What is taken of these pages, and no more. The core cuts a longer text and a longer list.</summary>
public static class PressLimits
{
    /// <summary>Of a value on the booking's pages; of a message; of an airport or a mark on the jumpseat's.</summary>
    public const int LongestValue = 60, LongestMessage = 200, LongestAirport = 10, LongestMark = 40, LongestHost = 300;
    public const int MostDepartures = 50, MostZones = 6, MostMessages = 3;
}

/// <summary>
/// Reads the pages of <see cref="PluginBooks"/>. Which page is opened, what is pressed and when is the core's. A pure function; an
/// answer of the page with a wrong shape is "can't tell".
/// </summary>
public interface IBookingPage : IContract
{
    /// <summary>
    /// What the script returned to <c>{"do":"look","from","to","reg","network","row"}</c>, which presses nothing; every value is empty
    /// for a pilot who books. Its other commands also have the <c>origin</c> and <c>path</c> of the look they follow, and do nothing on
    /// another document: <c>pageSize</c> and <c>next</c> turn the list, <c>dispatch</c> opens the form of the one flight, and on the form
    /// <c>search</c>, <c>aircraft</c>, <c>network</c> and <c>time</c> set one value each. They return <c>{"done"}</c>, which the core reads. The one that
    /// books is <see cref="IBooksFlights.BookAsync"/>'s.
    /// </summary>
    Answer<BookingLook> Read(string json);
}

/// <summary>Reads the page of <see cref="PluginJumpseats"/>, as <see cref="IBookingPage"/> does.</summary>
public interface IJumpseatPage : IContract
{
    /// <summary>
    /// What the script returned to <c>{"do":"look","icao","pilot"}</c>, which presses nothing. Its other commands, bound to one document in the
    /// same way: <c>box</c> opens the jumpseat's box, <c>open</c>, <c>search</c> and <c>choose</c> pick the airport in it, and <c>check</c> only says
    /// whether everything still fits. The one that moves the pilot is <see cref="IJumpseats.JumpseatAsync"/>'s.
    /// </summary>
    Answer<JumpseatLook> Read(string json);
}
