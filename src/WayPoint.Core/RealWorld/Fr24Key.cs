namespace WayPoint.Core.RealWorld;

/// <summary>
/// The pilot's Flightradar24 token. A class, not a record, so no generated printing can show the value.
/// </summary>
public sealed class Fr24Key
{
    private Fr24Key(string value) => Value = value;

    internal string Value { get; }

    public string Last4 => Value[^4..];

    public override string ToString() => "…" + Last4;

    public override bool Equals(object? obj) => obj is Fr24Key other && string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    /// <summary>Null for empty, spaced inside, shorter than 16 or longer than 1024.</summary>
    public static Fr24Key? Parse(string? typed)
    {
        var t = typed?.Trim();
        if (t is null || t.Length < 16 || t.Length > 1024 || t.Any(char.IsWhiteSpace)) return null;
        return new Fr24Key(t);
    }
}
