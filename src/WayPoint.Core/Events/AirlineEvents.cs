using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Events;

/// <summary>vAMSYS's three kinds of airline event.</summary>
public enum AirlineEventKind { Event, Focus, Tour }

/// <summary>
/// One of the airline's own events on vAMSYS (Phoenix, /phoenix/events). A value the pages do not show is null or
/// empty: never a guess.
/// </summary>
/// <param name="Airports">"Arrive or Depart from this airport".</param>
/// <param name="Connected">"Airports with routes to or from Focus Airport".</param>
/// <param name="Networks">The networks the flights must be flown on: "Restrictions: Networks VATSIM".</param>
public sealed record AirlineEvent(string Id, string Name, AirlineEventKind? Kind, int? Points, DateTimeOffset? Start, DateTimeOffset? End,
    IReadOnlyList<string> Airports, IReadOnlyList<string> Connected, IReadOnlyList<string> Networks, string? FlightTime, string? Link)
{
    /// <summary>Only VATSIM counts: an offline flight earns nothing.</summary>
    public bool VatsimRequired => Networks is ["VATSIM"];
}

/// <summary>One card of the events list, as read.</summary>
public sealed record EventCard(string Id, string Href, string? Name, IReadOnlyList<string> Lines);

/// <summary>What one look at an events page said. The lines are the page's words, for parsing only: never logged or stored.</summary>
public sealed record EventsLook(bool Ready, string Path, bool SignIn, bool Robot, IReadOnlyList<EventCard> Cards, bool More, string Mark,
    IReadOnlyList<string> Lines)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static EventsLook Checking(Uri address) => new(true, address.AbsolutePath, false, true, [], false, "", []);
}

/// <param name="At">How the latest reading ended. A failed one keeps the events read before, with their time.</param>
public sealed record AirlineEventsView(EventsAt At, DateTimeOffset? ReadAt, IReadOnlyList<AirlineEvent> Events)
{
    /// <summary>What wayPoint's own limit held back, and until when.</summary>
    public string? Limit { get; init; }
    /// <summary>How long that still is.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? LimitSeconds { get; init; }
}

/// <summary>The words of the events pages turned into values. Pure.</summary>
public static partial class EventText
{
    [GeneratedRegex(@"\|\s*([A-Z0-9]{4})\s*(?:/|$)")]
    private static partial Regex Listed();

    [GeneratedRegex(@"(?:–|—|-)\s*([A-Z]{4})\b")]
    private static partial Regex Dashed();

    [GeneratedRegex(@"(\d{1,2})(?:st|nd|rd|th)?\s+([A-Za-z]{3,9})\.?\s+(\d{4}|\d{2})\s+(\d{1,2}):(\d{2})")]
    private static partial Regex Moment();

    [GeneratedRegex(@"(?<![\d.,])(\d{1,3}(?:,\d{3})+|\d{1,7})\s*(?:points?|pts)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PointsAfter();

    [GeneratedRegex(@"^\+?(\d{1,3}(?:,\d{3})+|\d{1,7})$")]
    private static partial Regex Number();

    private static readonly string[] Labels =
        ["Details", "Type", "Points", "Start", "End", "Airports", "Connected Airports", "Restrictions", "Networks", "Logbook", "Description", "Registrations",
            "You're Not Registered", "You're Registered"];

    private static readonly string[] KnownNetworks = ["VATSIM", "IVAO", "PilotEdge", "POSCON", "Offline"];

    /// <summary>"Amsterdam Schiphol Airport | EHAM / AMS": the ICAO between the bar and the slash.</summary>
    public static string? Icao(string line) => Listed().Match(line) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Airports written in a description, "Oslo – ENGM": read only when the Airports block is empty.</summary>
    public static IReadOnlyList<string> FromDescription(IEnumerable<string> lines) =>
        lines.SelectMany(l => Dashed().Matches(l).Select(m => m.Groups[1].Value)).Distinct().ToList();

    public static AirlineEventKind? Kind(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "focus airport" or "focus" => AirlineEventKind.Focus,
        "tour" => AirlineEventKind.Tour,
        "event" => AirlineEventKind.Event,
        _ => null,
    };

    /// <summary>"1st December 26 09:00", in UTC. Anything else can't be told.</summary>
    public static DateTimeOffset? Time(string? text)
    {
        if (text is null || Moment().Match(text) is not { Success: true } m) return null;
        var month = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames,
            n => n.Length > 0 && m.Groups[2].Value.StartsWith(n, StringComparison.OrdinalIgnoreCase)) + 1;
        if (month == 0) return null;
        var year = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        if (year < 100) year += 2000;
        var (day, hour, minute) = (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture),
            int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture));
        if (day < 1 || day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59) return null;
        return new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero);
    }

    /// <summary>"1st December 26 09:00 to 1st January 27 09:00 UTC": both ends, or neither.</summary>
    public static (DateTimeOffset Start, DateTimeOffset End)? Period(string text)
    {
        var at = text.IndexOf(" to ", StringComparison.OrdinalIgnoreCase);
        if (at < 0 || !text.Contains("UTC", StringComparison.Ordinal)) return null;
        return Time(text[..at]) is { } start && Time(text[(at + 4)..]) is { } end && end > start ? (start, end) : null;
    }

    private static int? Points(string text) =>
        Number().Match(text.Trim()) is { Success: true } n ? Parse(n.Groups[1].Value)
        : PointsAfter().Match(text) is { Success: true } m ? Parse(m.Groups[1].Value) : null;

    private static int? Parse(string digits) => int.TryParse(digits.Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>The value of a label: the rest of its line, or the next line.</summary>
    private static string? After(IReadOnlyList<string> lines, string label)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Equals(label, StringComparison.OrdinalIgnoreCase)) return i + 1 < lines.Count && !IsLabel(lines[i + 1]) ? lines[i + 1] : null;
            if (line.StartsWith(label + ":", StringComparison.OrdinalIgnoreCase) || line.StartsWith(label + " ", StringComparison.OrdinalIgnoreCase))
            {
                var rest = line[label.Length..].TrimStart(':', ' ');
                if (rest.Length > 0) return rest;
            }
        }
        return null;
    }

    private static bool IsLabel(string line) => Labels.Any(l => line.Equals(l, StringComparison.OrdinalIgnoreCase));

    /// <summary>The lines of a block: from its label to the next label.</summary>
    private static IEnumerable<string> Block(IReadOnlyList<string> lines, string label)
    {
        var start = -1;
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].Equals(label, StringComparison.OrdinalIgnoreCase)) { start = i; break; }
        if (start < 0) yield break;
        for (var i = start + 1; i < lines.Count && !IsLabel(lines[i]); i++) yield return lines[i];
    }

    private static string? FlightTime(IEnumerable<string> lines) =>
        lines.FirstOrDefault(l => l.StartsWith("Flight time", StringComparison.OrdinalIgnoreCase)) is { } t && t.Length <= 80 ? t : null;

    /// <summary>A card of the list: what it shows. The detail page fills in the airports.</summary>
    public static AirlineEvent Card(EventCard card, Uri origin)
    {
        var lines = card.Lines;
        var kind = lines.Select(Kind).FirstOrDefault(k => k is not null);
        var period = Period(string.Join(' ', lines));
        var name = card.Name is { Length: > 0 } n && !IsLabel(n) && Kind(n) is null ? n : lines.FirstOrDefault(l => Kind(l) is null && !IsLabel(l));
        // Only "2500 points": a bare number on a card may be the registrations.
        var points = lines.Select(l => PointsAfter().Match(l)).FirstOrDefault(m => m.Success) is { } hit ? Parse(hit.Groups[1].Value) : null;
        return new(card.Id, Cut(name ?? card.Id, 120), kind, points, period?.Start, period?.End, [], [], [], FlightTime(lines), Link(card.Href, origin));
    }

    /// <summary>The detail page's Details block over what the card showed.</summary>
    public static AirlineEvent Detail(AirlineEvent card, IReadOnlyList<string> page)
    {
        // The Details block only, when the page has one: the words above it are the description.
        var lines = page.SkipWhile(l => !l.Equals("Details", StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } block ? block : page;
        var airports = Block(lines, "Airports").Select(Icao).OfType<string>().Distinct().ToList();
        var connected = Block(lines, "Connected Airports").Select(Icao).OfType<string>().Distinct().ToList();
        if (airports.Count == 0) airports = FromDescription(page.TakeWhile(l => !l.Equals("Details", StringComparison.OrdinalIgnoreCase))).ToList();
        var networks = Block(lines, "Restrictions").Concat(Block(lines, "Networks")).Append(After(lines, "Networks") ?? "")
            .SelectMany(l => KnownNetworks.Where(n => Regex.IsMatch(l, $@"\b{n}\b", RegexOptions.IgnoreCase))).Distinct().ToList();
        var start = Time(After(lines, "Start")) ?? card.Start;
        var end = Time(After(lines, "End")) ?? card.End;
        if (start is { } s && end is { } e && e <= s) (start, end) = (card.Start, card.End);
        return card with
        {
            Kind = Kind(After(lines, "Type")) ?? card.Kind,
            Points = After(lines, "Points") is { } p ? Points(p) ?? card.Points : card.Points,
            Start = start, End = end, Airports = airports, Connected = connected, Networks = networks,
            FlightTime = card.FlightTime ?? FlightTime(page),
        };
    }

    /// <summary>The event's page, on the airline's own host only.</summary>
    private static string? Link(string href, Uri origin) =>
        Uri.TryCreate(origin, href, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.IsLoopback) && u is { UserInfo: "" } && u.Host == origin.Host ? u.GetLeftPart(UriPartial.Path) : null;

    private static string Cut(string text, int most) => text.Length <= most ? text : text[..most];
}

/// <summary>The one script wayPoint runs on the events pages. It reads, and presses only the list's next page.</summary>
public static class EventsPageScript
{
    public const string ListPath = "/phoenix/events";
    public static string Look { get; } = JsonSerializer.Serialize(new { @do = "look" });
    public static string Next { get; } = JsonSerializer.Serialize(new { @do = "next" });

    public const string Source = """
        function (command) {
          if (document.readyState !== 'complete') return { ready: false };
          var lines = function (el) {
            return ((el && (el.innerText || el.textContent)) || '').split(/\n+/).map(function (s) { return s.trim().slice(0, 200); })
              .filter(function (s) { return s.length > 0; }).slice(0, 400);
          };
          var idOf = function (a) {
            var m = /^\/phoenix\/events\/([A-Za-z0-9-]+)\/?$/.exec(a.pathname || '');
            return m && a.host === location.host ? m[1] : null;
          };
          var ids = function (el) {
            var seen = {};
            Array.prototype.forEach.call(el.querySelectorAll('a[href]'), function (a) { var id = idOf(a); if (id) seen[id] = true; });
            return Object.keys(seen).length;
          };
          var next = function () {
            var all = Array.prototype.slice.call(document.querySelectorAll('a, button'));
            return all.filter(function (b) {
              if (b.disabled || b.getAttribute('aria-disabled') === 'true') return false;
              var click = b.getAttribute('wire:click') || '';
              var words = (b.getAttribute('aria-label') || b.textContent || '').trim();
              return b.getAttribute('rel') === 'next' || /nextPage/.test(click) || /^(next|next page|›|»|next ›|next »)$/i.test(words);
            })[0] || null;
          };
          if (command && command.do === 'next') {
            var button = next();
            if (button) button.click();
            return { done: !!button };
          }
          var cards = [], seen = {};
          if (/^\/phoenix\/events\/?$/.test(location.pathname)) {
            Array.prototype.forEach.call(document.querySelectorAll('a[href]'), function (a) {
              var id = idOf(a);
              if (!id || seen[id] || cards.length >= 100) return;
              seen[id] = true;
              var card = a;
              while (card.parentElement && card.parentElement !== document.body && ids(card.parentElement) === 1) card = card.parentElement;
              cards.push({ id: id, href: a.pathname, name: (a.textContent || '').trim().slice(0, 200), lines: lines(card).slice(0, 40) });
            });
          }
          var robot = !!document.querySelector('iframe[src*="challenges"], iframe[src*="captcha"], .cf-turnstile, #challenge-form, .g-recaptcha');
          var detail = /^\/phoenix\/events\/[A-Za-z0-9-]+\/?$/.test(location.pathname);
          return {
            ready: true, path: location.pathname, signIn: !!document.querySelector('input[type=password]'), robot: robot,
            cards: cards, more: !!next(), mark: Object.keys(seen).join(','),
            lines: detail ? lines(document.querySelector('main') || document.body) : []
          };
        }
        """;

    public static EventsLook? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (!r.GetProperty("ready").GetBoolean()) return new(false, "", false, false, [], false, "", []);
            static IReadOnlyList<string> Lines(JsonElement e, int most) =>
                e.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Take(most).Select(x => x.GetString()!).ToList();
            var cards = r.GetProperty("cards").EnumerateArray().Take(100).Select(c => new EventCard(
                c.GetProperty("id").GetString()!, c.GetProperty("href").GetString()!, c.GetProperty("name").GetString(),
                Lines(c.GetProperty("lines"), 40))).ToList();
            return new(true, r.GetProperty("path").GetString()!, r.GetProperty("signIn").GetBoolean(), r.GetProperty("robot").GetBoolean(),
                cards, r.GetProperty("more").GetBoolean(), r.GetProperty("mark").GetString() ?? "", Lines(r.GetProperty("lines"), 400));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or NullReferenceException) { return null; }
    }
}
