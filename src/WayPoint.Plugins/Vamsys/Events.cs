using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vamsys;

/// <summary>The airline's events and focus airports, as events.js reads them: it presses only the list's next page.</summary>
public sealed partial class VamsysPlugin
{
    private const string EventsPage = "/phoenix/events";
    private const int MostLinesOfACard = 40, MostLines = 400;

    Answer<AirlineEventsLook> IAirlinePages.ReadEvents(string address, string json) => PageJson.Read(json, EventsLook) is { } look
        ? Answer.Of(look) : Answer.CantTell<AirlineEventsLook>("the page's answer has another shape");

    private static AirlineEventsLook EventsLook(JsonElement r)
    {
        // A page still on its way says that alone.
        if (!Of(r, "ready").GetBoolean()) return new(false, "", false, false, [], false, "", 0, null);
        var lines = Lines(Of(r, "lines"), MostLines);
        return new(true, Said(Of(r, "path")), Of(r, "signIn").GetBoolean(), Of(r, "robot").GetBoolean(),
            [.. Of(r, "cards").EnumerateArray().Take(AirlineLimits.MostCards).Select(c =>
                EventText.Card(Said(Of(c, "id")), Said(Of(c, "href")), Maybe(c, "name"), Lines(Of(c, "lines"), MostLinesOfACard)))],
            Of(r, "more").GetBoolean(), Maybe(r, "mark") ?? "", lines.Count, lines.Count == 0 ? null : EventText.Page(lines)) { Notices = Notices(r) };
    }

    private static List<string> Lines(JsonElement of, int most) =>
        of.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Take(most).Select(Said).ToList();
}
