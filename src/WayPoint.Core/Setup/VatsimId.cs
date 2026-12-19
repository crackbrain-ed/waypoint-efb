namespace WayPoint.Core.Setup;

/// <summary>The pilot's VATSIM ID (CID): digits only. It is never logged in full.</summary>
public sealed record VatsimId(string Value)
{
    public static VatsimId? Parse(string? typed)
    {
        var value = (typed ?? "").Trim();
        return value.Length is > 0 and <= 10 && value.All(char.IsAsciiDigit) ? new(value) : null;
    }

    /// <summary>What may stand in a log line.</summary>
    public string Masked => $"…{Value.Length}";

    public override string ToString() => Masked;
}
