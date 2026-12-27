using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>
/// The cards for the sim. Nothing is sent: the app in the sim asks for them (<see cref="CardRoute"/>). In memory only.
/// </summary>
/// <param name="loaded">A flight is loaded in the sim now. Without one the app gets an empty list.</param>
/// <param name="locked">A PIN is set and no screen is unlocked.</param>
/// <param name="clock">Only its count that goes forward is read.</param>
public sealed class SimCards(Func<bool> loaded, Func<bool> locked, TimeProvider clock) : ICardSender
{
    private readonly object _gate = new();
    // Not from 1 in each run: the app may still show a card of the run before.
    private readonly CardDeck _deck = new(Random.Shared.NextInt64(1, 1L << 40));
    private readonly long _start = clock.GetTimestamp();

    private TimeSpan Now => clock.GetElapsedTime(_start);

    /// <summary>The app in the sim asked in the last seconds.</summary>
    public bool Alive { get { lock (_gate) return _deck.Alive(Now); } }

    /// <summary>A card would be seen: a flight is loaded and the app has asked for a while without a break.</summary>
    public bool Possible(Snapshot snapshot)
    {
        lock (_gate) return snapshot.AircraftLoaded && _deck.Settled(Now);
    }

    public void Show(SimCard card) { lock (_gate) _deck.Show(card, Now); }
    public void Hide(string tag) { lock (_gate) _deck.Hide(tag); }
    public IReadOnlyList<string> Late() { lock (_gate) return _deck.Late(Now); }
    public void Sent(string tag) { lock (_gate) _deck.Sent(tag); }

    public bool Fetched(string tag, bool orHide = false)
    {
        lock (_gate)
        {
            if (_deck.Fetched(tag)) return true;
            if (orHide) _deck.Hide(tag);
            return false;
        }
    }

    /// <summary>What decides whether a card can be shown: a flight is loaded, the app asks, and has asked for long enough.</summary>
    public (bool Loaded, bool Alive, bool Settled) State
    {
        get
        {
            var some = loaded();
            lock (_gate) return (some, _deck.Alive(Now), _deck.Settled(Now));
        }
    }

    /// <summary>The app's question. The lock may be newer than the last snapshot, so a message's words are held back here too.</summary>
    public IReadOnlyList<CardView> Asked()
    {
        var (some, shut) = (loaded(), locked());
        lock (_gate) return _deck.Asked(Now, c => some && !(shut && ToastRules.HasWords(c.Kind, c.Tag)));
    }
}

/// <summary>For a test run: no card reaches the sim. Kind and tag are written to the log, never the words.</summary>
internal sealed class LoggedCards(Action<string> log) : ICardSender
{
    public void Show(SimCard card) => log($"Card: {card}");
    public void Hide(string tag) => log($"Card taken away: {tag}");
}

/// <summary>
/// The question of the app in the sim, once a second: which cards are to be on the screen. It is open while locked, since the app
/// can't enter a PIN, so it answers the sim's own pages alone. Asking changes nothing but when the app was last heard.
/// </summary>
internal static class CardRoute
{
    /// <summary>The Origin of the sim's own pages. No page of a browser can send it.</summary>
    internal const string TheSim = "coui://html_ui";
    private const string Asks = "?v=1";

    // Characters as they are, so three cards stay small.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Answered(int V, IReadOnlyList<CardView> Cards);

    internal static IResult Answer(HttpContext context, SimCards? cards)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!FromTheSim(context.Request)) return WebServer.Failure(403, "origin-refused", "This page is only served to this PC.");
        context.Response.Headers.AccessControlAllowOrigin = TheSim;
        // An app that asks in another way is not one that shows these cards.
        return Results.Json(new Answered(1, context.Request.QueryString.Value == Asks && cards is not null ? cards.Asked() : []), Json);
    }

    /// <summary>The sim always names its Origin. A browser says when a page of another site asks, whatever else it leaves out.</summary>
    private static bool FromTheSim(HttpRequest request) =>
        request.Headers.Origin is [TheSim] && (request.Headers["Sec-Fetch-Site"] is { Count: 0 } or ["same-origin"] or ["none"]);
}
