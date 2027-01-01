using System.Text.Json;
using System.Text.Json.Serialization;

namespace WayPoint.Core.Notifications;

/// <summary>The pilot's choice of where notifications go. Automatic: where the pilot is looking.</summary>
public enum NotifyWhere { Automatic, Windows, Sim, Both }

/// <summary>Kept as a word. One wayPoint does not know, and anything that is no word, is Automatic: it must not take the settings file down.</summary>
public sealed class NotifyWhereText : JsonConverter<NotifyWhere>
{
    public override NotifyWhere Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return NotifyWhere.Automatic;
        }
        return Of(reader.GetString()) ?? NotifyWhere.Automatic;
    }

    /// <summary>Null for a word wayPoint does not know.</summary>
    public static NotifyWhere? Of(string? word)
    {
        foreach (var where in Enum.GetValues<NotifyWhere>()) if (Word(where).Equals(word, StringComparison.OrdinalIgnoreCase)) return where;
        return null;
    }

    public override void Write(Utf8JsonWriter writer, NotifyWhere value, JsonSerializerOptions options) => writer.WriteStringValue(Word(value));

    private static string Word(NotifyWhere where) => JsonNamingPolicy.CamelCase.ConvertName(where.ToString());
}

/// <param name="OursInFront">wayPoint's own window is in front. Its page in the sim's tablet does not count.</param>
/// <param name="CardPossible">A flight is loaded and the app in the sim is there to show a card.</param>
/// <param name="SteppedAway">The pilot is in another room: a card in the sim alone is not seen.</param>
public readonly record struct PlaceFacts(bool OursInFront, bool SimInFront, bool CardPossible, bool SteppedAway);

/// <summary>Where one notification goes: Windows, a card in the sim, both or neither.</summary>
public readonly record struct Place(bool Windows, bool Card)
{
    public bool Any => Windows || Card;
}

/// <summary>The one place that decides where a notification goes. Whoever sends only carries it out.</summary>
public static class Places
{
    /// <param name="locked">A PIN is set and no screen is unlocked: the page in front tells nothing then, so a flight's alert goes to Windows.</param>
    public static Place Of(ToastKind kind, NotifyWhere where, PlaceFacts facts, bool locked = false)
    {
        var onLockScreen = facts.OursInFront && locked && kind >= ToastKind.AtcMessage;
        if (facts.OursInFront && !onLockScreen) return default;
        if (kind is ToastKind.Update or ToastKind.Tray) return new(true, false);
        var wanted = where is NotifyWhere.Sim or NotifyWhere.Both || where == NotifyWhere.Automatic && facts.SimInFront;
        var card = wanted && facts.CardPossible;
        // Without a card it is always Windows. What needs a press goes there too, since a card can't be pressed, and so does what is told of a time away.
        var windows = !card || where == NotifyWhere.Both || kind is ToastKind.Countdown or ToastKind.NeedsYou or ToastKind.Away
            || facts.SteppedAway || onLockScreen;
        return new(windows, card);
    }

    /// <summary>"Send a test" is pressed with wayPoint in front, where nothing else is told. Automatic shows both places, since nothing says which one is looked at next.</summary>
    public static Place OfTest(NotifyWhere where, bool cardPossible)
    {
        var card = cardPossible && where != NotifyWhere.Windows;
        return new(!card || where != NotifyWhere.Sim, card);
    }
}

/// <summary>Whether the sim can show a card now, and if not, why.</summary>
public enum SimPlace
{
    Ready,
    /// <summary>A flight is loaded and the app asks, but not long enough yet.</summary>
    Settling,
    /// <summary>A flight is loaded and the app does not ask.</summary>
    Silent,
    NoFlight,
    NotRunning,
    /// <summary>What decides it could not be read.</summary>
    CantTell,
    /// <summary>The app is not in the tablet, and "Add to the tablet" puts it there.</summary>
    Add,
    /// <summary>It is not there, and it takes more than that press.</summary>
    Missing,
    /// <summary>It is added, or updated, once the sim is closed.</summary>
    Adds,
    Updates,
}

public static class SimPlaces
{
    /// <param name="tablet">How the app in the tablet stands, in the words of its own card in Settings.</param>
    /// <param name="running">Whether the sim runs; null is "can't tell".</param>
    /// <param name="alive">The app asked in the last seconds.</param>
    /// <param name="settled">It has asked long enough to get a card.</param>
    public static SimPlace Of(string tablet, bool? running, bool loaded, bool alive, bool settled)
    {
        // An app that asks is there, whatever is known of its files.
        if (running != false && alive) return !loaded ? SimPlace.NoFlight : settled ? SimPlace.Ready : SimPlace.Settling;
        return tablet switch
        {
            "off" or "someLeft" => SimPlace.Add,
            "added" or "adds" or "updates" or "failed" when running == false => SimPlace.NotRunning,
            "adds" => SimPlace.Adds,
            "updates" => SimPlace.Updates,
            "added" => running is null ? SimPlace.CantTell : loaded ? SimPlace.Silent : SimPlace.NoFlight,
            "failed" => SimPlace.CantTell,
            _ => SimPlace.Missing,
        };
    }
}

/// <summary>A notification as a card in the sim. The tag is the notification's own.</summary>
public sealed record SimCard(string Tag, ToastKind Kind, string Title, string Text)
{
    /// <summary>Windows tells it too, so it never goes there a second time.</summary>
    public bool InWindows { get; init; }
    /// <summary>On the network again: a card of its own look, and no red one.</summary>
    public bool Connected { get; init; }
    /// <summary>Title and text may hold a controller's words: not even by accident in a log.</summary>
    public override string ToString() => $"{Kind} {Tag}";
}

/// <summary>Shows and takes away the cards in the sim.</summary>
public interface ICardSender
{
    void Show(SimCard card);
    void Hide(string tag);
    /// <summary>The tags of the cards that were not seen in the sim and must go to Windows after all. A red one is named until it is <see cref="Sent"/>.</summary>
    IReadOnlyList<string> Late() => [];
    /// <summary>Windows has it now.</summary>
    void Sent(string tag) { }
    /// <summary>The app in the sim has this card.</summary>
    /// <param name="orHide">One it does not have is taken away, so it does not come later.</param>
    bool Fetched(string tag, bool orHide = false) => false;
}

public static class Cards
{
    private const string OpenIt = "Open wayPoint.";

    /// <summary>The notification's own words. A card has no buttons, so it says where to press.</summary>
    public static SimCard Of(Toast toast) => new(toast.Tag, toast.Kind, toast.CardTitle ?? toast.Title, toast.Kind switch
    {
        ToastKind.Countdown when toast.Buttons.Any(b => ToastPress.Parse(b.Action) is ToastPress.Stay) => Ending(toast.Body, "Press Stay connected in wayPoint."),
        ToastKind.Countdown when toast.Body.Contains(ToastRules.PressStop) => toast.Body.Replace(ToastRules.PressStop, $"{ToastRules.PressStop} in wayPoint"),
        ToastKind.Countdown => Ending(toast.Body, "Stop it in wayPoint."),
        ToastKind.NeedsYou when toast.Body.Contains("Open wayPoint", StringComparison.OrdinalIgnoreCase) => toast.Body,
        ToastKind.NeedsYou => Ending(toast.Body, OpenIt),
        _ => toast.Body,
    }) { Connected = toast.Connected };

    /// <summary>The ending is never cut. A whole sentence is not cut for it either: it then stands alone.</summary>
    private static string Ending(string text, string sentence)
    {
        var whole = text;
        text = ToastRules.Fit(text, ToastRules.BodyLength - sentence.Length - 1);
        if (text.EndsWith('…') && whole.EndsWith('.') && sentence == OpenIt) return whole;
        return text.Length == 0 ? sentence : $"{text}{(char.IsLetterOrDigit(text[^1]) ? "." : "")} {sentence}";
    }
}
