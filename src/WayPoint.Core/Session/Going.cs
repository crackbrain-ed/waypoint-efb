using System.Text.Json.Serialization;

namespace WayPoint.Core.Session;

/// <summary>Kept in the file by its number: a new one goes to the end. Back is to the departure.</summary>
public enum GoingKind { Back, Elsewhere }

/// <summary>What the pilot presses. Undo takes back what was said.</summary>
public enum GoingPress { Yes, No, Other, Undo }

/// <param name="At">When it was seen to go there. It names the question: an answer to another one is refused.</param>
public sealed record GoingAsked(GoingKind Kind, string Airport, DateTimeOffset At);

/// <summary>Kept with the flight. The booked destination stays where it was, in the plan and the start.</summary>
/// <param name="Asked">How often it was asked in this flight.</param>
/// <param name="Open">The question while it has no answer.</param>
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
}

/// <param name="SeenAt">When wayPoint saw it go there; null when the pilot said it first.</param>
/// <param name="Neared">It was seen to come nearer: only then does flying on to the booked destination take it back.</param>
public sealed record GoingTo(GoingKind Kind, string Airport, DateTimeOffset? SeenAt, DateTimeOffset SaidAt, bool Neared);

/// <param name="Name">Null where nobody names it.</param>
/// <param name="Answers">The presses that are offered, in their order.</param>
public sealed record GoingAskView(GoingKind Kind, string Airport, string? Name, DateTimeOffset At, IReadOnlyList<GoingPress> Answers);

/// <summary>Where the pilot said it goes, beside the airport that was booked. The arrival's weather, runway, estimate and ATC of the flight are this airport's.</summary>
/// <param name="Booked">Its code; the booking, the filing and the plan still have it.</param>
public sealed record GoingToView(GoingKind Kind, string Airport, string? Name, string Booked, DateTimeOffset? SeenAt, DateTimeOffset SaidAt);
