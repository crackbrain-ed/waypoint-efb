using System.Collections.Immutable;
using System.Globalization;
using WayPoint.Core.Events;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking.Lists;

/// <summary>The airline's pages, checked: where the windows start, all they may show, and the scripts they run.</summary>
/// <param name="Name">What sentences call the site.</param>
/// <param name="Title">Of a window that is not for choosing the airline.</param>
/// <param name="Choice">Null when an account has one airline.</param>
/// <param name="Booking">The open booking's page; null without one.</param>
public sealed record AirlinePlace(string Name, string Title, PageRules Rules, Uri Flights, Uri Events, string Script, string EventsScript, Uri? Choice, Uri? Booking);

/// <summary>What one reading by calls gave: the value, or why there is none.</summary>
/// <param name="Held">With Limited: whose limit it is, and until when.</param>
public sealed record AirlineRead<T>(ListsAt At, T? Value = null, OutsideHold? Held = null) where T : class;

public sealed record CalledFlights(string From, IReadOnlyList<FlightRow> Rows, bool Cut);

/// <summary>
/// The airline as its plugin reads it: from pages, in a window the core opens, or by calls. The core decides what is read, when and
/// how often, and holds every value to <see cref="AirlineLimits"/>: the plugin and the page behind it are not trusted.
/// </summary>
public sealed class AirlineSource(Filled<IAirline> airline, Filled<IAirlinePages>? pages, AirlinePlace? place)
{
    public string Plugin => airline.Plugin.Id;

    /// <summary>What sentences call where it is read.</summary>
    public string Name => place?.Name ?? airline.Plugin.Name;

    /// <summary>Null for an airline that is asked by calls: no window is opened for it.</summary>
    public AirlinePlace? Place => place;

    // The pages. Null, as for a page that says nothing yet, when a look can't be told.

    public async Task<AirlineLook?> ReadAsync(PageAnswer? answer)
    {
        if (answer is { Check: true }) return AirlineLook.Checking(answer.Address) with
        {
            Page = answer.Address.AbsolutePath == place?.Choice?.AbsolutePath ? AirlinePage.Choice : answer.Address.AbsolutePath == place?.Flights.AbsolutePath ? AirlinePage.Flights : AirlinePage.Other,
        };
        if (pages is null || answer?.Json is not { Length: <= AirlineLimits.LongestAnswer } json) return null;
        return (await pages.AskAsync((p, _) => Task.FromResult(p.Read(answer.Address.AbsoluteUri, json)), CancellationToken.None)).Is(out var look) ? Held(look) : null;
    }

    public async Task<AirlineEventsLook?> ReadEventsAsync(PageAnswer? answer)
    {
        if (answer is { Check: true }) return AirlineEventsLook.Checking(answer.Address);
        if (pages is null || answer?.Json is not { Length: <= AirlineLimits.LongestAnswer } json) return null;
        return (await pages.AskAsync((p, _) => Task.FromResult(p.ReadEvents(answer.Address.AbsoluteUri, json)), CancellationToken.None)).Is(out var look) ? Held(look) : null;
    }

    private static string Text(string text) => OutsideText.Cut(text, AirlineLimits.LongestText);
    private static string? Maybe(string? text) => text is null ? null : Text(text);

    private static AirlineLook? Held(AirlineLook look)
    {
        if (!double.IsFinite(look.Origin) || look is not { Path: { } path, Mark: { } mark, Rows: { Count: <= AirlineLimits.MostRows } rows, Offered: >= 0,
            Aircraft: { Count: <= AirlineLimits.MostAircraft } aircraft } || !Enum.IsDefined(look.Page)
            || rows.Any(r => r is not { To: not null, Zones.Count: <= AirlineLimits.MostZones } || r.Zones.Contains(null!)) || !aircraft.All(IsAircraft)) return null;
        var (cards, why) = Cards(look.Airlines, look.AirlinesWhy);
        return look with
        {
            Path = OutsideText.Cut(path, AirlineLimits.LongestPath), Mark = Text(mark), From = Maybe(look.From), Passengers = Maybe(look.Passengers), Level = Maybe(look.Level),
            Alternate = Maybe(look.Alternate), Aircraft = [.. aircraft.Select(a => a with { AircraftType = Maybe(a.AircraftType) })],
            Rows = [.. rows.Select(r => new AirlineRow(Text(r.To), Maybe(r.From), Maybe(r.Flight), Maybe(r.Operator), Maybe(r.Types), Maybe(r.Departs), Maybe(r.Arrives),
                Maybe(r.Duration), Maybe(r.Days), [.. r.Zones.Select(Text)]))],
            Airlines = cards, AirlinesWhy = why, Pilot = look.Pilot is { } pilot && AirlineCard.IsUsername(pilot) ? pilot : null,
            ListName = Maybe(look.ListName)?.Trim() is { Length: > 0 } name ? name : null, BookedFrom = Code(look.BookedFrom), BookedTo = Code(look.BookedTo),
        };
    }

    private static string? Code(string? code) => IsCode(code) && char.IsAsciiLetter(code![0]) ? code : null;
    private static bool IsCode(string? code) => code is { Length: 4 } && EventsDocument.IsIcao(code);

    private static bool IsAircraft(AirlineAircraft? a) => a is { Registration: { Length: >= 2 and <= 10 } name } && name.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-');

    /// <summary>The pilot's airlines: every card, or none and why. A card is taken only whole; the names are cut and cleaned.</summary>
    private static (ImmutableList<AirlineCard>? Cards, string? Why) Cards(ImmutableList<AirlineCard>? given, string? why)
    {
        if (given is null) return (null, why is null || AirlineLook.Whys.Contains(why) ? why : "badCard");
        if (given.Count == 0) return (null, "noCards");
        if (given.Count > AirlineLimits.MostAirlines || given.Any(c => c is not { Id: not null, Name: not null, Prefix: not null, Pilot: not null })) return (null, "badCard");
        var cards = given.Select(c => new AirlineCard(c.Id, Text(c.Name).Trim(), Text(c.Prefix).Trim(), c.Pilot)).ToImmutableList();
        // The same id twice, or the same username at two airlines: which one is current can't be told.
        return cards.All(c => AirlineCard.IsId(c.Id) && c.Name.Length > 0 && c.Prefix.Length > 0 && AirlineCard.IsUsername(c.Pilot))
            && cards.DistinctBy(c => c.Id, StringComparer.Ordinal).Count() == cards.Count
            && cards.DistinctBy(c => c.Pilot, StringComparer.Ordinal).Count() == cards.Count ? (cards, null) : (null, "badCard");
    }

    private static AirlineEventsLook? Held(AirlineEventsLook look) =>
        look is not { Path: not null, Mark: not null, Length: >= 0, Cards: { Count: <= AirlineLimits.MostCards } cards } || (look.Says is { } says && !Holds(says))
            || !cards.All(c => c is { Id.Length: > 0 and <= AirlineLimits.LongestPath, Href.Length: <= AirlineLimits.LongestPath, Name: not null, Says: not null } && Holds(c.Says)) ? null
            : look with { Cards = [.. cards.Select(c => c with { Name = NameOf(c.Name) })] };

    private static string NameOf(string name) => name.Length <= AirlineLimits.LongestName ? name : name[..AirlineLimits.LongestName];

    private static bool Holds(AirlineEventText e) => (e.Kind is not { } kind || Enum.IsDefined(kind)) && e.FlightTime is null or { Length: <= AirlineLimits.LongestTime }
        && new[] { e.Airports, e.Connected }.All(l => l is { Count: <= AirlineLimits.MostAirports } && l.All(IsCode))
        && e.Networks is { Count: <= AirlineLimits.MostNetworks } networks && networks.All(n => n is { Length: > 0 and <= AirlineLimits.LongestText });

    // By calls. Whatever goes wrong is said as why nothing was read; it is never an empty list.

    private async Task<AirlineRead<TRead>> Ask<T, TRead>(Func<IAirline, CancellationToken, Task<Answer<T>>> call, Func<T, TRead?> hold, CancellationToken ct)
        where T : notnull where TRead : class
    {
        var answer = await airline.AskAsync(call, ct, outsideCalls: 1);
        if (answer.Is(out var value)) return hold(value) is { } held ? new(ListsAt.Ready, held) : new(ListsAt.Unreadable);
        return answer.Miss is { Held: { } limit } ? new(ListsAt.Limited, Held: limit)
            : new(!answer.Given || answer.Miss?.Why == NoAnswerReason.BadAnswer ? ListsAt.Unreadable : ListsAt.NoAnswer);
    }

    /// <summary>The flights from where the airline has the pilot.</summary>
    /// <param name="day">The flight's own day.</param>
    public async Task<AirlineRead<CalledFlights>> FlightsAsync(DateTimeOffset day, CancellationToken ct)
    {
        var place = await Ask((p, stop) => p.PlaceAsync(stop), at => Code(at), ct);
        if (place.Value is not { } from) return new(place.At, Held: place.Held);
        return await Ask((p, stop) => p.FlightsAsync(from, stop), flights => flights.All(f => f is { AircraftTypes.Count: <= AirlineLimits.MostRows } && IsCode(f.To) && f.From == from)
            ? new CalledFlights(from, [.. flights.Take(ListText.MostFlights).Select(f => Row(f, day))], flights.Count > ListText.MostFlights) : null, ct);
    }

    private static FlightRow Row(AirlineFlight f, DateTimeOffset day) => new(f.To, f.From, Maybe(f.Callsign), null, [.. f.AircraftTypes.OfType<string>().Select(Text)],
        f.DepartsAt?.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture), null, null, null, f.DepartsAt is { } at ? at.UtcDateTime.Date == day.UtcDateTime.Date : null, f.DepartsAt?.ToUniversalTime());

    /// <summary>The aircraft of one of these flights.</summary>
    public Task<AirlineRead<ImmutableList<AirlineAircraft>>> AircraftAsync(FlightRow of, CancellationToken ct) =>
        Ask((p, stop) => p.AircraftAsync(new(of.Callsign, of.From ?? "", of.To, [.. of.Types], of.ScheduledAt), stop),
            all => all.Count <= AirlineLimits.MostAircraft && all.All(IsAircraft) ? all.Select(a => a with { AircraftType = Maybe(a.AircraftType) }).ToImmutableList() : null, ct);

    /// <summary>The events, each with a link only where it leads to a host the plugin declared.</summary>
    public Task<AirlineRead<ImmutableList<AirlineEvent>>> EventsAsync(CancellationToken ct) =>
        Ask((p, stop) => p.EventsAsync(stop), all => all.Count <= NetworkLimits.MostEvents && all.All(e => e is { Name.Length: > 0, Airports.Count: <= AirlineLimits.MostAirports })
            ? all.Select((e, i) => new AirlineEvent($"{e.Id ?? i}", NameOf(e.Name), Enum.TryParse<AirlineEventKind>(e.Type, true, out var kind) && Enum.IsDefined(kind) ? kind : null, null,
                e.StartsAt, e.EndsAt, [.. e.Airports.Where(IsCode)], [], e.Network is { Length: > 0 and <= AirlineLimits.LongestText } on ? [on] : [], null,
                e.Link is { } link ? PluginLink.Of(airline.Plugin.Manifest!, link) : null)).ToImmutableList() : null, ct);
}
