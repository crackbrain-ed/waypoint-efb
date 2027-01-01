using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// For an airline whose lists are on pages the pilot signs in to: where they are, at the address the pilot gave
/// (<see cref="SiteUse.PilotsPages"/>). It is data: the core opens these pages and no others, and says when.
/// </summary>
/// <param name="Flights">The flights from where the airline has the pilot. The window starts here.</param>
/// <param name="Events">The list of the airline's events; each event's own page is at the same host.</param>
/// <param name="Script">The name of the lists' file, as <see cref="PluginSignIn.Script"/> is; it takes the commands of <see cref="IAirlinePages.Read"/>.</param>
/// <param name="EventsScript">The same for the events, with the commands of <see cref="IAirlinePages.ReadEvents"/>.</param>
public sealed record PluginAirline(string Flights, string Events, string Script, string EventsScript)
{
    /// <summary>Where the pilot chooses one of the airlines of one account; null when an account has one.</summary>
    public string? Choice { get; init; }
    /// <summary>The page of the open booking, for its route; null without one.</summary>
    public string? Booking { get; init; }
    /// <summary>It books a flight on its pages; null: the pilot books.</summary>
    public PluginBooks? Books { get; init; }
    /// <summary>It moves the pilot to another airport on its pages; null: it does not.</summary>
    public PluginJumpseats? Jumpseats { get; init; }
    /// <summary>The file with the one press on the choice page; null: the pilot chooses there.</summary>
    public string? SwitchScript { get; init; }
}

/// <summary>How a flight is booked: on the page of the flights, then on the flight's own form.</summary>
/// <param name="Script">The file of the pages' looks and presses, with the commands of <see cref="IBookingPage"/>.</param>
/// <param name="Site">The key of the <see cref="SiteUse.Presses"/> site with the limit of this press.</param>
/// <param name="Form">The path every flight's form begins with; <paramref name="FormParts"/> more parts follow.</param>
/// <param name="Button">What the page calls the button that books, for sentences.</param>
/// <param name="Offline">What its form calls a flight on no network.</param>
public sealed record PluginBooks(string Script, string Site, string Form, int FormParts, string Button, string Offline);

/// <param name="Script">The same for the jumpseat, with the commands of <see cref="IJumpseatPage"/>. It works on the page of the flights.</param>
/// <param name="Site">The key of the <see cref="SiteUse.Presses"/> site with the limit of this press: not the booking's.</param>
public sealed record PluginJumpseats(string Script, string Site);

public enum AirlinePage { Other, Flights, Aircraft, Choice }

/// <summary>What is taken of an airline's pages, and no more. The core cuts a longer text and a longer list; only of an answer over <see cref="LongestAnswer"/> nothing is read.</summary>
public static class AirlineLimits
{
    /// <summary>Notices to read: a higher number is no count.</summary>
    public const int MostNotices = 1_000;
    /// <summary>Of any text of a list, and of a page's path.</summary>
    public const int LongestText = 60, LongestPath = 500;
    /// <summary>Of one page of the list; the airlines of one account; the aircraft of one flight, and its types.</summary>
    public const int MostRows = 200, MostZones = 6, MostAirlines = 50, MostAircraft = 300, MostTypes = 50;
    /// <summary>Of the events: the cards of one page, the airports of one event, its name and its flight time.</summary>
    public const int MostCards = 100, MostAirports = 5_000, MostNetworks = 20, LongestName = 120, LongestTime = 80;
    /// <summary>Of what a page's script returned, in characters: a page full of events is far longer than a sign-in.</summary>
    public const int LongestAnswer = 8 * 1024 * 1024;
}

/// <summary>
/// One of the airlines of the pilot's account. <paramref name="Pilot"/> is the pilot's username there: personal, held in
/// memory to compare and never in a view, log or file, nor in <see cref="ToString"/>.
/// </summary>
public sealed partial record AirlineCard(string Id, string Name, string Prefix, string Pilot)
{
    [GeneratedRegex(@"^[A-Za-z0-9-]{1,32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[A-Za-z]+[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();

    public static bool IsId(string id) => IdPattern().IsMatch(id);
    public static bool IsUsername(string name) => name.Length <= 20 && UsernamePattern().IsMatch(name);

    public override string ToString() => nameof(AirlineCard);
}

/// <summary>One flight as the page wrote it; null for what it does not have.</summary>
/// <param name="Types">Divided by a comma, a slash or a semicolon.</param>
/// <param name="Departs">With a clock time in it, such as 10:05.</param>
/// <param name="Days">"Daily", or weekdays by their English names. Anything else can't be told.</param>
/// <param name="Zones">What the page says of the departure's time zone: UTC, or UTC with an offset.</param>
public sealed record AirlineRow(string To, string? From, string? Flight, string? Operator, string? Types, string? Departs, string? Arrives,
    string? Duration, string? Days, ImmutableList<string> Zones);

/// <summary>Notices the airline wants the pilot to read before its site goes on. Reading them is the pilot's alone.</summary>
/// <param name="Said">The page itself says that they stand in the way, whatever its address.</param>
/// <param name="Listed">It is the airline's page of notices. That they stand in the way is then told only by another page having been asked for.</param>
/// <param name="Unread">How many; null when that was not read for sure.</param>
public sealed record MustRead(bool Said, bool Listed, int? Unread)
{
    /// <summary>The page is one of the notices. The pilot may be reading it, so wayPoint opens nothing in its place.</summary>
    public bool Reading { get; init; }
    /// <summary>The list marks unread ones, also where their number is not sure.</summary>
    public bool Marked { get; init; }
    /// <summary>The page itself tells that some are still to be read.</summary>
    public bool Stand => Said || (Listed && (Marked || Unread is not null));
    /// <param name="otherAsked">The page was opened for something else than the notices.</param>
    public bool InTheWay(bool otherAsked) => Said || (Listed && otherAsked);
}

/// <summary>What one look at a page of the lists said.</summary>
/// <param name="Origin">Which document it was, as the page itself tells it.</param>
/// <param name="ListRead">There is a list of flights, be it empty.</param>
/// <param name="More">It has a next page.</param>
/// <param name="PageSizeOffered">It can show more rows on a page than it does.</param>
/// <param name="Mark">Another one for other rows.</param>
/// <param name="From">Where the flight, or the list, leaves from.</param>
public sealed record AirlineLook(bool Ready, double Origin, string Path, bool SignIn, bool Robot, bool ListRead, bool More, bool PageSizeOffered,
    string Mark, ImmutableList<AirlineRow> Rows, string? From, string? Passengers, string? Level, string? Alternate, ImmutableList<AirlineAircraft> Aircraft)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static AirlineLook Checking(Uri address) =>
        new(true, 0, address.AbsolutePath, false, true, false, false, false, "", [], null, null, null, null, []);

    public AirlinePage Page { get; init; }
    /// <summary>How many aircraft the page offers, those that can't be read and those past <see cref="AirlineLimits.MostAircraft"/> too.</summary>
    public int Offered { get; init; }
    /// <summary>The pilot's airlines on the choice page, whole; null away from it or when they can't be read.</summary>
    public ImmutableList<AirlineCard>? Airlines { get; init; }
    /// <summary>Why the choice page's airlines can't be read: one of <see cref="Whys"/>.</summary>
    public string? AirlinesWhy { get; init; }
    /// <summary>No card, a card without its values, a card without a known pick, or no choice page.</summary>
    public static ImmutableList<string> Whys { get; } = ["noCards", "badCard", "noPick", "notShown"];
    /// <summary>The page that says the airline was switched elsewhere.</summary>
    public bool Changed { get; init; }
    /// <summary>Null: not told.</summary>
    public MustRead? Notices { get; init; }
    /// <summary>The pilot's username at this airline. Personal: for comparing in memory, never logged, stored or shown.</summary>
    public string? Pilot { get; init; }
    /// <summary>The menu says that a booking is open; then also the list's name of its airport.</summary>
    public bool BookingOpen { get; init; }
    public string? ListName { get; init; }
    /// <summary>The airports of the booking page; null away from it.</summary>
    public string? BookedFrom { get; init; }
    public string? BookedTo { get; init; }
    /// <summary>The planner's id of the plan the booking page links to; null when it links none, or several.</summary>
    public string? BookedPlan { get; init; }
    /// <summary>Not the username, also where a look ends up in a text.</summary>
    public override string ToString() => $"{nameof(AirlineLook)} {Path}";
}

public enum AirlineEventKind { Event, Focus, Tour }

/// <summary>What a card or a page says of an event; null or empty for what it does not say.</summary>
public sealed record AirlineEventText
{
    public AirlineEventKind? Kind { get; init; }
    public int? Points { get; init; }
    public DateTimeOffset? Start { get; init; }
    public DateTimeOffset? End { get; init; }
    public string? FlightTime { get; init; }
    /// <summary>The airports it is flown from or to, and those with routes to or from them.</summary>
    public ImmutableList<string> Airports { get; init; } = [];
    public ImmutableList<string> Connected { get; init; } = [];
    /// <summary>The flying networks it counts on, in the airline's own words.</summary>
    public ImmutableList<string> Networks { get; init; } = [];
}

/// <param name="Href">Its own page. The core opens it on the airline's host alone.</param>
public sealed record AirlineEventCard(string Id, string Href, string Name, AirlineEventText Says);

/// <summary>What one look at a page of the events said.</summary>
/// <param name="Mark">Another one for other cards.</param>
/// <param name="Length">How much the event's own page shows: it grows while the page still fills.</param>
/// <param name="Says">The event's own page; null while it shows nothing, and on any other.</param>
public sealed record AirlineEventsLook(bool Ready, string Path, bool SignIn, bool Robot, ImmutableList<AirlineEventCard> Cards, bool More, string Mark,
    int Length, AirlineEventText? Says)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static AirlineEventsLook Checking(Uri address) => new(true, address.AbsolutePath, false, true, [], false, "", 0, null);

    /// <summary>Null: not told.</summary>
    public MustRead? Notices { get; init; }
}

/// <summary>
/// Reads the pages of <see cref="PluginManifest.Airline"/>. Which page is opened, when and how often is the core's, and so is what
/// is made of it. Both are pure functions; an answer of the page with a wrong shape is "can't tell".
/// </summary>
public interface IAirlinePages : IContract
{
    /// <summary>
    /// What the lists' script returned. Its commands are the core's own values. Two look and press nothing:
    /// <c>{"do":"list"}</c>, and <c>{"do":"aircraftList"}</c> for the page of one flight. The others are what a pilot who only looks
    /// presses, each with the <c>origin</c> and <c>path</c> of the look it follows: <c>pageSize</c>, <c>next</c>, <c>openAircraft</c>, and
    /// <c>dispatch</c>, which opens the page of the one flight that <c>from</c>, <c>to</c> and <c>row</c> name. Nothing is booked or sent.
    /// </summary>
    Answer<AirlineLook> Read(string address, string json);

    /// <summary>What the events' script returned to <c>{"do":"look"}</c>. Its only other command is <c>next</c>, the list's next page.</summary>
    Answer<AirlineEventsLook> ReadEvents(string address, string json);
}
