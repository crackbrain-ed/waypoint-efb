using System.Text.Json;

namespace WayPoint.Core.Notifications;

/// <summary>One card as the app in the sim gets it. The number never stands for other words: a card told anew has a new one.</summary>
/// <param name="Look">One word per kind. The app holds the colour and the icon for it.</param>
public sealed record CardView(long Id, string Look, string Title, string Text)
{
    /// <summary>Title and text may hold a controller's words: not even by accident in a log.</summary>
    public override string ToString() => $"{Look} {Id}";
}

/// <summary>
/// The cards that are to be on the sim's screen now, the oldest first. The app in the sim asks for the whole list again and again;
/// wayPoint keeps the clock and drops a card when its time is over. Times are of a clock that only goes forward.
/// </summary>
/// <param name="first">The first card's number.</param>
public sealed class CardDeck(long first = 1)
{
    public const int Most = 3;
    /// <summary>The app in the sim is there while its last question is no older. A card has as long to be fetched.</summary>
    public static readonly TimeSpan Waits = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long the app must have asked without a break before it gets a card. It begins while the flight still loads, and about
    /// 3 seconds later the sim clears its whole screen of cards: one shown before that would be gone unseen.
    /// </summary>
    public static readonly TimeSpan Settles = TimeSpan.FromSeconds(10);

    private sealed record Held(SimCard Card, long Id, TimeSpan At)
    {
        public bool Fetched { get; set; }
        public bool InWindows { get; set; } = Card.InWindows;
    }

    private readonly List<Held> _held = [];
    /// <summary>Gone before the app ever got them, and not in Windows.</summary>
    private readonly List<string> _missed = [];
    private long _next = first;
    private TimeSpan? _asked, _since;

    /// <summary>What is wrong or lost: it goes last.</summary>
    public static bool Red(SimCard card) => card is { Kind: ToastKind.OffNetwork, Connected: false } or { Kind: ToastKind.WrongAltimeter };

    /// <summary>How long a card of the kind stays. Null: until what it tells no longer holds.</summary>
    public static TimeSpan? Stays(ToastKind kind) => kind switch
    {
        ToastKind.WrongAltimeter or ToastKind.Countdown => null,
        ToastKind.OffNetwork => TimeSpan.FromSeconds(60),
        ToastKind.AtcMessage or ToastKind.Away => TimeSpan.FromSeconds(30),
        ToastKind.NeedsYou or ToastKind.FlightDone or ToastKind.Landing or ToastKind.ArrivalChanged => TimeSpan.FromSeconds(20),
        ToastKind.AtcAhead or ToastKind.TopOfDescent or ToastKind.StandReady => TimeSpan.FromSeconds(15),
        _ => TimeSpan.FromSeconds(10),
    };

    public static string Look(SimCard card) => card.Connected ? "connected" : JsonNamingPolicy.CamelCase.ConvertName(card.Kind.ToString());

    /// <summary>A tag the deck holds is one card with the new words, and its time starts anew.</summary>
    public void Show(SimCard card, TimeSpan now)
    {
        Sweep(now);
        Hide(card.Tag);
        _held.Add(new(card with { Title = ToastRules.Clip(card.Title, ToastRules.TitleLength), Text = ToastRules.Clip(card.Text, ToastRules.BodyLength) }, _next++, now));
        if (_held.Count > Most) Drop(_held.Find(h => !Red(h.Card)) ?? _held[0]);
    }

    public void Hide(string tag)
    {
        _held.RemoveAll(h => h.Card.Tag == tag);
        _missed.Remove(tag);
    }

    /// <summary>The app in the sim asked and is answered: what is to be on the screen now, and nothing until it has settled. Asking twice changes nothing.</summary>
    /// <param name="shown">Which cards may be given out now. The others stay, and are not fetched.</param>
    public IReadOnlyList<CardView> Asked(TimeSpan now, Func<SimCard, bool> shown)
    {
        if (!Alive(now)) _since = now;
        _asked = now;
        Sweep(now);
        var list = Settled(now) ? _held.Where(h => shown(h.Card)).ToList() : [];
        foreach (var held in list) held.Fetched = true;
        return [.. list.Select(h => new CardView(h.Id, Look(h.Card), h.Card.Title, h.Card.Text))];
    }

    public bool Alive(TimeSpan now) => now - _asked <= Waits;

    /// <summary>A card given out now stays on the screen. After a break the app may be a new one, so the time counts anew.</summary>
    public bool Settled(TimeSpan now) => Alive(now) && now - _since >= Settles;

    /// <summary>
    /// The tags that must go to Windows after all, each once and never one that is there: a card the app did not fetch in time,
    /// and a red one that holds while the app has fallen silent.
    /// </summary>
    public IReadOnlyList<string> Late(TimeSpan now)
    {
        Sweep(now);
        var there = Settled(now);
        var late = _held.Where(h => !h.InWindows && (h.Fetched ? Red(h.Card) && !there : now - h.At > Waits)).ToList();
        foreach (var held in late) held.InWindows = true;
        List<string> tags = [.. _missed, .. late.Select(h => h.Card.Tag)];
        _missed.Clear();
        return tags;
    }

    private void Sweep(TimeSpan now)
    {
        foreach (var over in _held.FindAll(h => now - h.At >= Stays(h.Card.Kind))) Drop(over);
    }

    private void Drop(Held held)
    {
        _held.Remove(held);
        if (held is { Fetched: false, InWindows: false }) _missed.Add(held.Card.Tag);
    }
}
