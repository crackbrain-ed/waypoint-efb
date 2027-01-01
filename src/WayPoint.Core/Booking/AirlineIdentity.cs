using System.Text.Json.Serialization;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

/// <summary>One of the pilot's airlines as Account and Fly offer it. No username: that stays in core memory.</summary>
/// <param name="Current">The site has the pilot at this one: its card carries the header's username.</param>
public sealed record AirlineChoice(string Id, string Name, string Prefix, bool Current);

public enum AirlineSwitchAt { Working, Done, Already, BookingOpen, BookingUnknown, NotListed, Unreadable, NotConfirmed, SignedOut, ChooseInWindow, NoAnswer, NotPressed }

/// <summary>The last switch the pilot asked for, and the airline it was for.</summary>
public sealed record AirlineSwitch(AirlineSwitchAt At, string Name)
{
    /// <summary>Notices the pilot must read stood before the list, so whether a booking is open was not looked at.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool BookingNotLooked { get; init; }
    /// <summary>The airline the pilot was at before it; null when that was not known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Left { get; init; }
}

/// <summary>The airline's name as wayPoint knows it. Null means "can't tell".</summary>
/// <param name="From">"select" (the current card of the choice page) or "operator" (every read row names it).</param>
/// <param name="Choices">How many airlines the choice page lists; null when they can't be told.</param>
public sealed record AirlineIdentity(string? Name, string? From, int? Choices)
{
    public static AirlineIdentity Unknown { get; } = new(null, null, null);

    /// <summary>The pilot's airlines; null: they can't be told, and then <see cref="Why"/> says why when the page was looked at.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<AirlineChoice>? List { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Why { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AirlineSwitch? Switch { get; init; }

    /// <summary>The site showed that the airline was switched elsewhere: it is read again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Changed { get; init; }

    /// <summary>
    /// The current airline is the one card that carries the header's username; its name wins. With none, or several, none is
    /// marked and the operator names the airline when every read row names the same one.
    /// </summary>
    public static AirlineIdentity Judge(IReadOnlyList<AirlineCard>? cards, string? why, string? pilot, IReadOnlyList<FlightRow>? rows)
    {
        var mine = pilot is null || cards is null ? [] : cards.Where(c => string.Equals(c.Pilot, pilot, StringComparison.OrdinalIgnoreCase)).ToList();
        var current = mine is [var only] ? only : null;
        var list = cards?.Select(c => new AirlineChoice(c.Id, c.Name, c.Prefix, c == current)).ToList();
        var said = current is not null ? new AirlineIdentity(current.Name, "select", cards!.Count) : Operator(rows) with { Choices = cards?.Count };
        return said with { List = list, Why = cards is null ? why : null };
    }

    private static AirlineIdentity Operator(IReadOnlyList<FlightRow>? rows)
    {
        var operators = (rows ?? []).Select(r => r.Operator?.Trim()).Where(o => !string.IsNullOrEmpty(o))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var allNamed = rows is { Count: > 0 } && rows.All(r => !string.IsNullOrWhiteSpace(r.Operator));
        return operators.Count == 1 && allNamed ? new(operators[0], "operator", null) : Unknown;
    }

    public bool Equals(AirlineIdentity? other) => other is not null && Name == other.Name && From == other.From && Choices == other.Choices
        && Why == other.Why && Switch == other.Switch && Changed == other.Changed
        && (List is null ? other.List is null : other.List is not null && List.SequenceEqual(other.List));

    public override int GetHashCode() => HashCode.Combine(Name, From, Choices, Why, Switch, Changed, List?.Count);
}
