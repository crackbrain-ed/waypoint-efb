namespace WayPoint.Core.Plans;

/// <summary>One value wayPoint sent to the planning page, by the name the page takes it under.</summary>
public sealed record PlanField(string Name, string Label, string Sent)
{
    /// <summary>Whether what the page shows is what was sent.</summary>
    public bool Matches(string shown) => Name switch
    {
        "deph" or "depm" => Number(shown) is { } a && Number(Sent) == a,
        "static_id" => string.Equals(shown, Sent, StringComparison.Ordinal),
        _ => string.Equals(shown.Trim(), Sent.Trim(), StringComparison.OrdinalIgnoreCase),
    };

    private static long? Number(string text) =>
        text.Length is > 0 and < 10 && text.All(char.IsAsciiDigit) ? long.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : null;
}
