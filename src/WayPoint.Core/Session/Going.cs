using System.Text.Json.Serialization;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>Kept in the file by its number: a new one goes to the end. Back is to the departure.</summary>
public enum GoingKind { Back, Elsewhere }

public enum GoingPress { Yes, No, Other, Undo }

/// <param name="At">When it was seen to go there. It names the question: an answer to another one is refused.</param>
/// <param name="Airport">What it was seen to go to. Elsewhere it is only one of those offered.</param>
public sealed record GoingAsked(GoingKind Kind, string Airport, DateTimeOffset At)
{
    /// <summary>The airports offered now, the likeliest first. Null: only <see cref="Airport"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Ahead { get; init; }

    /// <summary>Offered earlier in this question: a screen that holds them still may answer with one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Before { get; init; }

    /// <summary>It still flew towards the booked destination, only too low.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnTheWay { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string> Offered => Ahead ?? [Airport];
}

/// <summary>Kept with the flight. The booked destination stays where it was, in the plan and the start.</summary>
/// <param name="Again">The last one was answered with no: it may be asked once more.</param>
/// <param name="To">Where the pilot says it goes. Null: to the booked destination, as far as anybody said.</param>
/// <param name="Refused">The airport the pilot said no to. Until the aircraft has flown away from it nothing is asked.</param>
public sealed record GoingRecord(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Asked = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GoingAsked? Open = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Again = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Refused = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GoingTo? To { get; init; }

    /// <summary>Elsewhere: the airports that were offered at the no.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? RefusedToo { get; init; }
}

/// <param name="SeenAt">When wayPoint saw it go there; null when the pilot said it first.</param>
/// <param name="Neared">It was seen to come nearer: only then does flying on to the booked destination take it back.</param>
public sealed record GoingTo(GoingKind Kind, string Airport, DateTimeOffset? SeenAt, DateTimeOffset SaidAt, bool Neared)
{
    /// <summary>The leg it was in then; the cruise or the descent also while it climbs again in or after it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FlightStage? Stage { get; init; }
}

/// <param name="Name">Null where nobody names it.</param>
/// <param name="Airports">Elsewhere: those a yes can name, the likeliest first, three at most.</param>
public sealed record GoingAskView(GoingKind Kind, string Airport, string? Name, DateTimeOffset At, IReadOnlyList<GoingPress> Answers,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<GoingAirport>? Airports = null)
{
    /// <summary>None of them lies to the side.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllAhead { get; init; }
}

public sealed record GoingAirport(string Icao, string? Name);

/// <summary>Where the pilot said it goes: the arrival's weather, runway, estimate and ATC of the flight are this airport's, not the booked one's.</summary>
public sealed record GoingToView(GoingKind Kind, string Airport, string? Name, string Booked, DateTimeOffset? SeenAt, DateTimeOffset SaidAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FlightStage? Stage = null);
