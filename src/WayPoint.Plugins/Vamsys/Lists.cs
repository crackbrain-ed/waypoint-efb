using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vamsys;

/// <summary>
/// The airline's flights, one flight's aircraft and the choice of an airline, as list.js reads them on the site. That an airline's
/// own domain serves the same paths is not proven.
/// </summary>
public sealed partial class VamsysPlugin : IAirline, IAirlinePages
{
    private const string OpenBooking = "/phoenix/flight-center/booking";

    /// <summary>All of it is read on the pages the pilot signs in to. A booking's plan is made by the site and carries its tag.</summary>
    AirlineFacts IAirline.Facts { get; } = new() { PlanOfBooking = PlanMatch.Tag, PlanTag = "vamsys-", SendsPlans = true };

    [GeneratedRegex(@"^[A-Z][A-Z0-9]{3}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Code();

    [GeneratedRegex(@"\bbooked\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Booked();

    [GeneratedRegex(@"^[A-Za-z0-9-]{2,10}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Registration();

    Answer<AirlineLook> IAirlinePages.Read(string address, string json) => PageJson.Read(json, r => List(r, PageOf(address))) is { } look
        ? Answer.Of(look) : Answer.CantTell<AirlineLook>("the page's answer has another shape");

    /// <summary>By the path alone.</summary>
    private static AirlinePage PageOf(string address)
    {
        var path = new Uri(address).AbsolutePath;
        if (path.Length > 1 && path.EndsWith('/')) path = path[..^1];
        return path switch { Routes => AirlinePage.Flights, Choice => AirlinePage.Choice, _ => IsDispatch(path) ? AirlinePage.Aircraft : AirlinePage.Other };
    }

    private static AirlineLook List(JsonElement r, AirlinePage page)
    {
        var options = Of(r, "aircraft").EnumerateArray().Select(a => OutsideText.Cut(Said(a), AirlineLimits.LongestText)).ToList();
        var rows = Of(r, "rows").EnumerateArray().Take(AirlineLimits.MostRows).Select(Row).ToList();
        // Rows and no flight among them: that is no empty list.
        if (rows.Count > 0 && rows.All(x => x is null)) throw new InvalidOperationException();
        var (cards, why) = Airlines(r);
        // The rest came later: an answer without it says nothing of it.
        return new(Of(r, "ready").GetBoolean(), Of(r, "origin").GetDouble(), Said(Of(r, "path")), Of(r, "signIn").GetBoolean(), Of(r, "robot").GetBoolean(),
            Of(r, "listRead").GetBoolean(), Of(r, "more").GetBoolean(), Of(r, "pageSize").GetBoolean(), Maybe(r, "mark") ?? "",
            [.. rows.OfType<AirlineRow>()], Maybe(r, "from"), Maybe(r, "passengers"), Maybe(r, "level"), Maybe(r, "alternate"),
            [.. options.Take(AirlineLimits.MostAircraft).Select(Aircraft).OfType<AirlineAircraft>()])
        {
            Page = page, Offered = options.Count, Airlines = cards, AirlinesWhy = why, Changed = r.Bool("changed") == true, Notices = Notices(r), Pilot = r.Text("pilot"),
            BookingOpen = r.Bool("open") == true, ListName = r.Text("listName"), BookedFrom = Airport(r, "bookedFrom"), BookedTo = Airport(r, "bookedTo"), BookedPlan = r.Text("bookedPlan"),
        };
    }

    /// <summary>Null for a row that names no destination: it is no flight, and the others are.</summary>
    private static AirlineRow? Row(JsonElement x) => Maybe(x, "to") is not { } to ? null : new(to, Maybe(x, "from"), Maybe(x, "flight"), Maybe(x, "operator"), Maybe(x, "types"),
        Maybe(x, "departs"), Maybe(x, "arrives"), Maybe(x, "duration"), Maybe(x, "days"), [.. Of(x, "zones").EnumerateArray().Take(AirlineLimits.MostZones).Select(Said)]);

    /// <summary>"X-EXMP | Example type": registration and type name, split at the bar. "booked" only when the option says so.</summary>
    public static AirlineAircraft? Aircraft(string option)
    {
        var parts = option.Split('|', StringSplitOptions.TrimEntries);
        var registration = parts[0].Split(' ')[0];
        if (!Registration().IsMatch(registration)) return null;
        return new(registration.ToUpperInvariant(), parts.Length > 1 && parts[1].Length > 0 && !Booked().IsMatch(parts[1]) ? parts[1] : null, Booked().IsMatch(option));
    }

    /// <summary>The choice page's airlines, or why they can't be read. Absent away from it, and in an older answer.</summary>
    private static (ImmutableList<AirlineCard>? Cards, string? Why) Airlines(JsonElement r)
    {
        if (!r.TryGetProperty("airlines", out var a) || a.ValueKind != JsonValueKind.Object) return (null, null);
        if (a.TryGetProperty("why", out _)) return (null, a.Text("why") is { } why && AirlineLook.Whys.Contains(why) ? why : "badCard");
        if (!a.TryGetProperty("cards", out var c) || c.ValueKind != JsonValueKind.Array) return (null, "badCard");
        var cards = c.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Object && x.Text("id") is { } id && x.Text("name") is { } name
            && x.Text("prefix") is { } prefix && x.Text("pilot") is { } pilot ? new AirlineCard(id, name, prefix, pilot) : null).ToList();
        return cards.Contains(null) ? (null, "badCard") : ([.. cards.OfType<AirlineCard>()], null);
    }

    /// <summary>As every script of the pages tells them, in the same words.</summary>
    private static MustRead? Notices(JsonElement r)
    {
        var reading = r.Text("path")?.StartsWith("/phoenix/notams/", StringComparison.Ordinal) == true && r.Text("path") != "/phoenix/notams/";
        return r.TryGetProperty("notices", out var n) && n.ValueKind == JsonValueKind.Object ? new(n.Bool("said") == true, n.Bool("listed") == true, n.Whole("unread")) { Reading = reading, Marked = n.Bool("marked") == true }
            : reading ? new(false, false, null) { Reading = true } : null;
    }

    /// <summary>An airport's code as it must be; any other text of the page is none.</summary>
    private static string? Airport(JsonElement of, string name) => of.Text(name) is { } code && Code().IsMatch(code) ? code : null;

    // A value that is missing or of another kind: the shape is wrong, and nothing of the answer counts.
    private static JsonElement Of(JsonElement root, string name) => root.TryGetProperty(name, out var v) ? v : throw new InvalidOperationException();
    private static string Said(JsonElement v) => v.GetString() ?? throw new InvalidOperationException();
    private static string? Maybe(JsonElement root, string name) => Of(root, name).GetString();
}
