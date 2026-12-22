namespace WayPoint.Core.Setup;

/// <summary>
/// The pilot's id on a flying network, in the form that network's plugin declares. It goes to that plugin alone, and is never
/// logged in full.
/// </summary>
public sealed record MemberId(string Value)
{
    /// <summary>No network's is longer.</summary>
    public const int Longest = 64;

    /// <summary>One word of plain characters. Whether it has the network's own form is checked against what the plugin declares.</summary>
    public static MemberId? Parse(string? typed)
    {
        var value = (typed ?? "").Trim();
        return value.Length is > 0 and <= Longest && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? new(value) : null;
    }

    /// <summary>What may stand in a log line.</summary>
    public string Masked => $"…{Value.Length}";

    public override string ToString() => Masked;
}
