using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Events;

/// <summary>One of the airline's own events. A value it does not say is null or empty: never a guess.</summary>
/// <param name="Airports">Those it is flown from or to.</param>
/// <param name="Connected">Those with routes to or from them.</param>
/// <param name="Networks">The networks the flights must be flown on, in the airline's own words.</param>
public sealed record AirlineEvent(string Id, string Name, AirlineEventKind? Kind, int? Points, DateTimeOffset? Start, DateTimeOffset? End,
    IReadOnlyList<string> Airports, IReadOnlyList<string> Connected, IReadOnlyList<string> Networks, string? FlightTime, string? Link)
{
    /// <summary>It counts on the pilot's network alone: an offline flight earns nothing. Its name in the answer is the one every page knows.</summary>
    [System.Text.Json.Serialization.JsonPropertyName(OldNames.NetworkRequired)]
    public bool NetworkRequired { get; init; }

    /// <param name="names">The names the pilot's network declares that others know it by.</param>
    public AirlineEvent For(IReadOnlyCollection<string> names) =>
        this with { NetworkRequired = Networks is [var only] && names.Contains(only, StringComparer.OrdinalIgnoreCase) };

    /// <summary>What a card of the list says. The event's own page fills in the airports.</summary>
    public static AirlineEvent Of(AirlineEventCard card, Uri site) =>
        new(card.Id, card.Name, card.Says.Kind, card.Says.Points, card.Says.Start, card.Says.End, [], [], [], card.Says.FlightTime, LinkOf(card.Href, site));

    /// <summary>What the event's own page says, over what the card did.</summary>
    public AirlineEvent With(AirlineEventText page)
    {
        var (start, end) = (page.Start ?? Start, page.End ?? End);
        if (start is { } s && end is { } e && e <= s) (start, end) = (Start, End);
        return this with
        {
            Kind = page.Kind ?? Kind, Points = page.Points ?? Points, Start = start, End = end, Airports = page.Airports, Connected = page.Connected, Networks = page.Networks,
            FlightTime = FlightTime ?? page.FlightTime,
        };
    }

    /// <summary>The event's page, on the airline's own host only.</summary>
    private static string? LinkOf(string href, Uri site) =>
        Uri.TryCreate(site, href, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.IsLoopback) && u is { UserInfo: "" } && u.Host == site.Host ? u.GetLeftPart(UriPartial.Path) : null;
}

/// <param name="At">How the latest reading ended. A failed one keeps the events read before, with their time.</param>
public sealed record AirlineEventsView(EventsAt At, DateTimeOffset? ReadAt, IReadOnlyList<AirlineEvent> Events)
{
    /// <summary>What wayPoint's own limit held back, and until when.</summary>
    public string? Limit { get; init; }
    /// <summary>How long that still is.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? LimitSeconds { get; init; }
    /// <summary>With <see cref="EventsAt.NotInUse"/>: the airline's plugin does not work, and why.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Off { get; init; }

    /// <summary>What was read stays, with its time.</summary>
    public AirlineEventsView With(string? off) => off is null ? this : this with { At = EventsAt.NotInUse, Limit = null, LimitSeconds = null, Off = off };
}
