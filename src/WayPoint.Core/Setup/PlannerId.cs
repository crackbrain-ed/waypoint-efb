namespace WayPoint.Core.Setup;

public enum PlannerIdKind { Username, UserId }

/// <summary>What the pilot's planner knows them by: a name or a number. It is never logged in full, and goes to the planner's own plugin only.</summary>
/// <param name="Kind">Kept as it is saved. The plugin reads the value alone.</param>
public sealed record PlannerId(PlannerIdKind Kind, string Value)
{
    /// <summary>For a planner that does not ask who the pilot is.</summary>
    public static PlannerId None { get; } = new(PlannerIdKind.Username, "");

    public static PlannerId? Parse(string typed)
    {
        var value = (typed ?? "").Trim();
        if (value.Length is 0 or > 64 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return null;
        return value.Length <= 7 && value.All(char.IsAsciiDigit)
            ? new(PlannerIdKind.UserId, value)
            : new(PlannerIdKind.Username, value);
    }

    /// <summary>What may stand in a log line.</summary>
    public string Masked => Value.Length == 0 ? "no ID" : $"{Value[0]}…{Value.Length}";

    public override string ToString() => Masked;
}
