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
        var word = reader.GetString();
        return Array.Find(Enum.GetValues<NotifyWhere>(), w => Word(w).Equals(word, StringComparison.OrdinalIgnoreCase));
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
}

public static class Cards
{
    /// <summary>The notification's own words. A card has no buttons, so it says where to press.</summary>
    public static SimCard Of(Toast toast) => new(toast.Tag, toast.Kind, toast.CardTitle ?? toast.Title, toast.Kind switch
    {
        ToastKind.Countdown => Ending(toast.Body, "Stop it in wayPoint."),
        ToastKind.NeedsYou => Ending(toast.Body, "Open wayPoint."),
        _ => toast.Body,
    }) { Connected = toast.Connected };

    /// <summary>The sentence is never cut; what stands before it is.</summary>
    private static string Ending(string text, string sentence)
    {
        text = ToastRules.Clip(text, ToastRules.BodyLength - sentence.Length - 1);
        return text.Length == 0 ? sentence : $"{text}{(char.IsLetterOrDigit(text[^1]) ? "." : "")} {sentence}";
    }
}
