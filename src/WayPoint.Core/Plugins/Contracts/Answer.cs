using System.Diagnostics.CodeAnalysis;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// What a plugin answers: a value, or "can't tell" with the plain reason. Never both, never neither, and nothing stands in
/// for a value that is not there. A value is finished data: its lists are immutable types, so the plugin can't change what the
/// core has checked, and nothing of the plugin runs when it is read.
/// </summary>
public sealed class Answer<T> where T : notnull
{
    private readonly T? _value;

    internal Answer(T value) => (_value, Known) = (value, true);
    internal Answer(string cantTell, bool given) => (CantTell, Given) = (cantTell, given);

    public bool Known { get; }

    /// <summary>Why there is no value; null when there is one.</summary>
    public string? CantTell { get; }

    /// <summary>False when the plugin does not have this part at all: the page then leaves the line out, or asks.</summary>
    public bool Given { get; } = true;

    public bool Is([MaybeNullWhen(false)] out T value)
    {
        value = _value;
        return Known;
    }

    /// <summary>What the core saw of it, when it came from outside or not in time.</summary>
    internal OutsideMiss? Miss { get; init; }

    /// <summary>This "can't tell" for another value, with all the core knows of it: for a plugin that read no answer and has none to give.</summary>
    public Answer<TOther> As<TOther>() where TOther : notnull =>
        Known ? throw new InvalidOperationException("It is known.") : new(CantTell!, Given) { Miss = Miss };

    public override string ToString() => Known ? "known" : $"can't tell: {CantTell}";
}

/// <summary>Why nothing came from outside.</summary>
/// <param name="Held">With Refused: whose limit it is, and from when the site is asked again.</param>
/// <param name="Asked">The service was asked, and its answer is what brought the limit.</param>
internal sealed record OutsideMiss(NoAnswerReason Why, OutsideHold? Held = null, bool Asked = false);

public static class Answer
{
    public static Answer<T> Of<T>(T value) where T : notnull =>
        value is null ? throw new ArgumentNullException(nameof(value)) : new(value);

    public static Answer<T> CantTell<T>(string reason) where T : notnull =>
        string.IsNullOrWhiteSpace(reason) ? throw new ArgumentException("A reason is needed.", nameof(reason)) : new(reason, given: true);

    /// <summary>Something came, and it is not what the service answers with.</summary>
    public static Answer<T> Unreadable<T>() where T : notnull => Missed<T>("The answer can't be read.", new(NoAnswerReason.BadAnswer));

    internal static Answer<T> Missed<T>(string reason, OutsideMiss miss) where T : notnull => new(reason, given: true) { Miss = miss };

    /// <summary>The answer of a part the plugin does not have.</summary>
    public static Answer<T> NotGiven<T>() where T : notnull => new("The service does not give that.", given: false);

    internal static Task<Answer<T>> NoneAsync<T>() where T : notnull => Task.FromResult(NotGiven<T>());
}
