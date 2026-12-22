namespace WayPoint.Core.Plugins;

/// <summary>
/// A secret the pilot typed for one plugin. A class, not a record, so no generated printing can show the value. It never
/// reaches a plugin.
/// </summary>
public sealed class SecretKey
{
    private SecretKey(string value) => Value = value;

    internal string Value { get; }

    public string Last4 => Value[^4..];

    public override string ToString() => "…" + Last4;

    public override bool Equals(object? obj) => obj is SecretKey other && string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    /// <summary>Null for empty, spaced inside, shorter than 16 or longer than 1024.</summary>
    public static SecretKey? Parse(string? typed)
    {
        var t = typed?.Trim();
        if (t is null || t.Length < 16 || t.Length > 1024 || t.Any(char.IsWhiteSpace)) return null;
        return new SecretKey(t);
    }
}
