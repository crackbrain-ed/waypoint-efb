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
public sealed record AirlinePlace(string Name, string Title, PageRules Rules, Uri Flights, Uri Events, string Script, string EventsScript, Uri? Choice, Uri? Booking)
{
    /// <summary>Which of its pages an address is.</summary>
    public required AirlinePaths Paths { get; init; }
    /// <summary>How the airline books, moves the pilot and switches to another of the pilot's airlines; null for what it does not do.</summary>
    public PressPlace? Books { get; init; }
    public PressPlace? Jumpseats { get; init; }
    public PressPlace? Switches { get; init; }
    /// <summary>What the pilot calls the account signed in to there; null when the address is the airline's own.</summary>
    public string? Account { get; init; }
}

/// <summary>A window that has a press: its title and the script it runs. Its pages and where it starts are the airline's.</summary>
public sealed record PressPlace(string Title, string Script);

/// <summary>What one reading by calls gave: the value, or why there is none.</summary>
/// <param name="Held">With Limited: whose limit it is, and until when.</param>
public sealed record AirlineRead<T>(ListsAt At, T? Value = null, OutsideHold? Held = null) where T : class;

/// <param name="Rows">Without a day: <see cref="On"/> says which fly then.</param>
public sealed record CalledFlights(string From, IReadOnlyList<FlightRow> Rows, bool Cut)
{
    public IReadOnlyList<FlightRow> On(DateTimeOffset day) => [.. Rows.Select(r => r with { Today = r.ScheduledAt is { } at ? at.UtcDateTime.Date == day.UtcDateTime.Date : null })];
}

/// <summary>
/// The airline as its plugin reads it: from pages, in a window the core opens, or by calls. The core decides what is read, when and
/// how often, and holds every value to <see cref="AirlineLimits"/>: the plugin and the page behind it are not trusted.
/// </summary>
public sealed partial class AirlineSource(Filled<IAirline> airline, Filled<IAirlinePages>? pages, AirlinePlace? place)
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
            Page = Same(answer.Address, place?.Choice) ? AirlinePage.Choice : Same(answer.Address, place?.Flights) ? AirlinePage.Flights : AirlinePage.Other,
        };
        if (pages is null || answer?.Json is not { Length: <= AirlineLimits.LongestAnswer } json) return null;
        return (await pages.AskAsync((p, _) => Task.FromResult(p.Read(PluginPages.PageOf(answer.Address), json)), CancellationToken.None)).Is(out var look) ? Held(look) : null;
    }

    public async Task<AirlineEventsLook?> ReadEventsAsync(PageAnswer? answer)
    {
        if (answer is { Check: true }) return AirlineEventsLook.Checking(answer.Address);
        if (pages is null || answer?.Json is not { Length: <= AirlineLimits.LongestAnswer } json) return null;
        return (await pages.AskAsync((p, _) => Task.FromResult(p.ReadEvents(PluginPages.PageOf(answer.Address), json)), CancellationToken.None)).Is(out var look) ? Held(look) : null;
    }

    /// <summary>By the path alone, with or without a slash at the end.</summary>
    private static bool Same(Uri at, Uri? page) => page is not null && PathOf(at) == PathOf(page);
    private static string PathOf(Uri address) => address.AbsolutePath is { Length: > 1 } path && path.EndsWith('/') ? path[..^1] : address.AbsolutePath;

    private static string Text(string text) => OutsideText.Cut(text, AirlineLimits.LongestText);
    private static string? Maybe(string? text) => text is null ? null : Text(text);

    private static AirlineLook? Held(AirlineLook look)
    {
        if (!double.IsFinite(look.Origin) || look is not { Path: { } path, Mark: { } mark, Rows: { } rows, Aircraft: { } aircraft }
            || !Enum.IsDefined(look.Page)) return null;
        // One that can't be read takes none of the others away; when none can, the list is not an empty one.
        var read = rows.Take(AirlineLimits.MostRows).Where(r => r is { To: not null, Zones: not null }).ToList();
        if (read.Count == 0 && rows.Count > 0) return null;
        var (cards, why) = Cards(look.Airlines, look.AirlinesWhy);
        return look with
        {
            Path = OutsideText.Cut(path, AirlineLimits.LongestPath), Mark = Text(mark), From = Maybe(look.From), Passengers = Maybe(look.Passengers), Level = Maybe(look.Level),
            Alternate = Maybe(look.Alternate), Offered = Math.Max(look.Offered, aircraft.Count),
            Aircraft = [.. aircraft.Where(IsAircraft).Take(AirlineLimits.MostAircraft).Select(a => a with { AircraftType = Maybe(a.AircraftType) })],
            Rows = [.. read.Select(r => new AirlineRow(Text(r.To), Maybe(r.From), Maybe(r.Flight), Maybe(r.Operator), Maybe(r.Types), Maybe(r.Departs), Maybe(r.Arrives),
                Maybe(r.Duration), Maybe(r.Days), [.. r.Zones.OfType<string>().Take(AirlineLimits.MostZones).Select(Text)]))],
            Airlines = cards, AirlinesWhy = why, Pilot = look.Pilot is { } pilot && AirlineCard.IsUsername(pilot) ? pilot : null,
            ListName = Maybe(look.ListName)?.Trim() is { Length: > 0 } name ? name : null, BookedFrom = Code(look.BookedFrom), BookedTo = Code(look.BookedTo),
            Notices = Held(look.Notices), BookedPlan = look.BookedPlan is { Length: > 0 and <= 32 } plan && plan.All(char.IsAsciiLetterOrDigit) ? plan : null,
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

    /// <summary>One that tells of nothing is none, and a number past all sense is not told.</summary>
    private static MustRead? Held(MustRead? notices) => notices is not ({ Said: true } or { Listed: true } or { Reading: true }) ? null
        : notices.Unread is > 0 and <= AirlineLimits.MostNotices ? notices : notices with { Unread = null };

    private static AirlineEventsLook? Held(AirlineEventsLook look)
    {
        if (look is not { Path: not null, Mark: not null, Length: >= 0, Cards: { } cards }) return null;
        var read = cards.Take(AirlineLimits.MostCards)
            .Where(c => c is { Id.Length: > 0 and <= AirlineLimits.LongestPath, Href.Length: <= AirlineLimits.LongestPath, Name: not null, Says: not null }).ToList();
        return read.Count == 0 && cards.Count > 0 ? null
            : look with { Notices = Held(look.Notices), Says = Held(look.Says), Cards = [.. read.Select(c => c with { Name = NameOf(c.Name), Says = Held(c.Says)! })] };
    }

    // Joiners in a name are part of it, such as in a flag.
    private static string NameOf(string name) => name.Length <= AirlineLimits.LongestName ? name : name[..AirlineLimits.LongestName];

    private static AirlineEventText? Held(AirlineEventText? e) => e is null ? null : e with
    {
        Kind = e.Kind is { } kind && Enum.IsDefined(kind) ? kind : null, FlightTime = e.FlightTime is { Length: <= AirlineLimits.LongestTime } time ? time : null,
        Airports = Codes(e.Airports), Connected = Codes(e.Connected),
        Networks = [.. (e.Networks ?? []).Where(n => n is { Length: > 0 and <= AirlineLimits.LongestText }).Take(AirlineLimits.MostNetworks)],
    };

    private static ImmutableList<string> Codes(ImmutableList<string>? codes) => [.. (codes ?? []).Where(IsCode).Take(AirlineLimits.MostAirports)];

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
    public async Task<AirlineRead<CalledFlights>> FlightsAsync(CancellationToken ct)
    {
        var place = await Ask((p, stop) => p.PlaceAsync(stop), at => Code(at), ct);
        if (place.Value is not { } from) return new(place.At, Held: place.Held);
        return await Ask((p, stop) => p.FlightsAsync(from, stop), flights => Some(flights, f => f is { AircraftTypes: not null } && IsCode(f.To) && f.From == from) is { } read
            ? new CalledFlights(from, [.. read.Take(ListText.MostFlights).Select(Row)], read.Count > ListText.MostFlights) : null, ct);
    }

    /// <summary>Those that can be read; null when there are some and none can.</summary>
    private static List<T>? Some<T>(ImmutableList<T> all, Func<T, bool> read) => all.Where(read).ToList() is { } some && (some.Count > 0 || all.Count == 0) ? some : null;

    private static FlightRow Row(AirlineFlight f) => new(f.To, f.From, Maybe(f.Callsign), null, [.. f.AircraftTypes.OfType<string>().Take(AirlineLimits.MostTypes).Select(Text)],
        f.DepartsAt?.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture), null, null, null, null, f.DepartsAt?.ToUniversalTime());

    /// <summary>The aircraft of one of these flights.</summary>
    public Task<AirlineRead<ImmutableList<AirlineAircraft>>> AircraftAsync(FlightRow of, CancellationToken ct) =>
        Ask((p, stop) => p.AircraftAsync(new(of.Callsign, of.From ?? "", of.To, [.. of.Types], of.ScheduledAt), stop),
            all => Some(all, IsAircraft)?.Take(AirlineLimits.MostAircraft).Select(a => a with { AircraftType = Maybe(a.AircraftType) }).ToImmutableList(), ct);

    private static string Clean(string? name) => string.Concat((name ?? "").Where(c => !char.IsControl(c))).Trim();

    /// <summary>The events, each with a link only where it leads to a host the plugin declared.</summary>
    public Task<AirlineRead<ImmutableList<AirlineEvent>>> EventsAsync(CancellationToken ct) =>
        Ask((p, stop) => p.EventsAsync(stop), all => Some(all, e => e is { Airports: not null } && Clean(e.Name) != "" && !(e.EndsAt < e.StartsAt))?.Take(NetworkLimits.MostEvents).Select((e, i) => new AirlineEvent(e.Id is { } id ? $"{id}" : $"n{i}", NameOf(Clean(e.Name)), Enum.TryParse<AirlineEventKind>(e.Type, true, out var kind) && Enum.IsDefined(kind) ? kind : null, null,
                e.StartsAt, e.EndsAt, Codes(e.Airports), [], e.Network is { Length: > 0 and <= AirlineLimits.LongestText } on ? [on] : [], null,
                e.Link is { } link ? PluginLink.Of(airline.Plugin.Manifest!, link) : null)).ToImmutableList(), ct);
}
