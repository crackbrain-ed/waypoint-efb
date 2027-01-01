using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vamsys;

/// <summary>
/// The booking, the jumpseat and the switch of the airline, as booking.js, jumpseat.js and switch.js do them on the site. Each has one
/// press, which the core hands over. Nothing here cancels or changes a booking: the scripts have no such press.
/// </summary>
public sealed partial class VamsysPlugin : IBookingPage, IJumpseatPage, IBooksFlights, IJumpseats, ISwitchesAirlines
{
    /// <summary>What the page says next to its alternate, which is no refusal.</summary>
    private const string Harmless = "No alternate selected";

    Answer<BookingLook> IBookingPage.Read(string json) => PageJson.Read(json, Form) is { } look
        ? Answer.Of(look) : Answer.CantTell<BookingLook>("the page's answer has another shape");

    Answer<JumpseatLook> IJumpseatPage.Read(string json) => PageJson.Read(json, Box) is { } look
        ? Answer.Of(look) : Answer.CantTell<JumpseatLook>("the page's answer has another shape");

    private static BookingLook Form(JsonElement r) => new(Of(r, "ready").GetBoolean(), Of(r, "origin").GetDouble(), Said(Of(r, "path")), Of(r, "signIn").GetBoolean(),
        Of(r, "additionalBooking").GetBoolean(), Of(r, "listRead").GetBoolean(), Texts(r, "departures", PressLimits.LongestValue), Count(r, "matches"), Of(r, "more").GetBoolean(),
        Value(r, "from"), Value(r, "to"), Value(r, "aircraft"), Count(r, "aircraftOptions"), Value(r, "callsign"), Value(r, "time"), Value(r, "timeKind"),
        Texts(r, "zones", PressLimits.LongestValue), Value(r, "network"), Of(r, "networkOffered").GetBoolean(), Of(r, "readyToDispatch").GetBoolean(), Count(r, "buttons"),
        [.. Texts(r, "messages", PressLimits.LongestMessage).Take(PressLimits.MostMessages).Where(m => m.Length > 0 && m != Harmless)], Of(r, "robot").GetBoolean(),
        Of(r, "pageSizeOffered").GetBoolean(), Value(r, "pageMark") ?? "")
    {
        // They came later: an answer without them says nothing of them.
        Changed = r.Bool("changed") == true, Notices = Notices(r),
    };

    private static JumpseatLook Box(JsonElement r) => new(Of(r, "ready").GetBoolean(), Of(r, "origin").GetDouble(), Said(Of(r, "host")), Said(Of(r, "path")), Of(r, "signIn").GetBoolean(),
        Of(r, "robot").GetBoolean(), Of(r, "booking").GetBoolean(), Count(r, "buttons"), Of(r, "box").GetBoolean(), Of(r, "known").GetBoolean(), Maybe(r, "at"), Maybe(r, "chosen"),
        Of(r, "search").GetBoolean(), Of(r, "loading").GetBoolean(), Count(r, "options"), Count(r, "matches"), Said(Of(r, "mark")),
        [.. Of(r, "messages").EnumerateArray().Select(Said)], Maybe(r, "arrived"), Maybe(r, "menu"), Of(r, "same").GetBoolean())
    {
        Changed = r.Bool("changed") == true, Notices = Notices(r),
    };

    private static int Count(JsonElement of, string name) => of.Whole(name) ?? throw new InvalidOperationException();
    private static string? Value(JsonElement of, string name) => Maybe(of, name) is { } text ? OutsideText.Cut(text, PressLimits.LongestValue) : null;
    private static ImmutableList<string> Texts(JsonElement of, string name, int longest) => [.. Of(of, name).EnumerateArray().Select(t => OutsideText.Cut(Said(t), longest))];

    Task<Answer<ActState>> IBooksFlights.BookAsync(BookingHandOver flight, IOpenForm page, CancellationToken ct) => PressAsync(page, ct);
    Task<Answer<ActState>> IJumpseats.JumpseatAsync(string airport, IOpenForm page, CancellationToken ct) => PressAsync(page, ct);
    Task<Answer<ActState>> ISwitchesAirlines.SwitchAsync(string airline, IOpenForm page, CancellationToken ct) => PressAsync(page, ct);

    private static async Task<Answer<ActState>> PressAsync(IOpenForm page, CancellationToken ct) =>
        (await page.PressAsync(ct)).Is(out var json) && PageJson.Read(json, r => r.Bool("done") == true ? "done" : null) is not null
            ? Answer.Of(ActState.Done) : Answer.CantTell<ActState>("the page did not say that it was pressed");
}
