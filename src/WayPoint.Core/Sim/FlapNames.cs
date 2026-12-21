namespace WayPoint.Core.Sim;

/// <summary>
/// The flap lever's names by ICAO type, index 0 first. A fixed table: a type without a row gets no name, and an index
/// past the end of its row gets none either.
/// </summary>
public static class FlapNames
{
    // Seen live on an aircraft of this family: the index runs 0 to 5, with 1 and 1+F apart (integrations.md, flap lever index).
    private static readonly string[] A320Family = ["0", "1", "1+F", "2", "3", "FULL"];

    private static readonly Dictionary<string, string[]> Table = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A318"] = A320Family, ["A319"] = A320Family, ["A320"] = A320Family, ["A321"] = A320Family,
        ["A19N"] = A320Family, ["A20N"] = A320Family, ["A21N"] = A320Family,
    };

    public static bool Knows(string? icaoType) => icaoType is not null && Table.ContainsKey(icaoType);

    public static string? Name(string? icaoType, int? index) =>
        icaoType is not null && index is >= 0 && Table.TryGetValue(icaoType, out var names) && index < names.Length
            ? names[index.Value] : null;
}
