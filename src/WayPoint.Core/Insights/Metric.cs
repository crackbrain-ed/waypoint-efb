namespace WayPoint.Core.Insights;

public enum Confidence { Measured, Planned, Computed, CantTell }

/// <summary>One figure of a flight with how sure it is, or why it can't be told. Never a value and a reason both.</summary>
/// <param name="Value">Null exactly when <paramref name="Confidence"/> is <see cref="Confidence.CantTell"/>.</param>
/// <param name="Reason">One of <see cref="Reasons"/>, set exactly when there is no value.</param>
public sealed record Metric(string Key, double? Value, string? Unit, Confidence Confidence, string? Reason, string Method, string Sources)
{
    public double? Value { get; init; } =
        (Value is null) == (Confidence == Confidence.CantTell) && (Value is null) == (Reason is not null)
        && (Value is not { } v || double.IsFinite(v))
            ? Value
            : throw new ArgumentException($"The metric '{Key}' must have a value or a reason it can't be told.");
}
