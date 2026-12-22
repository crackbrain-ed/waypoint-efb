using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WayPoint.Core.Recording;

namespace WayPoint.Core.RealWorld;

/// <summary>
/// The raw answers as the flight file keeps them, under the names an older wayPoint gave them: a flight's id stands as the
/// source's key with a capital and "Id".
/// </summary>
public static class RealRows
{
    /// <summary>The kinds of the source with a key: the flight that was found, its whole summary, its track.</summary>
    public const string Flight = "light", Summary = "full", Track = "track";
    /// <summary>What the free source answers, for <see cref="Free"/>.</summary>
    public const string Route = "route", Live = "live", Trace = "trace";

    public static string Free(string source, string what) => $"{source}-{what}";

    private static JsonSerializerOptions Names(string source) => new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                type =>
                {
                    if (source.Length > 0 && type.Properties.FirstOrDefault(p => p.Name == "Id") is { } id) id.Name = $"{char.ToUpperInvariant(source[0])}{source[1..]}Id";
                },
            },
        },
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, JsonSerializerOptions> Kept = new(StringComparer.Ordinal);

    public static string Text<T>(string source, T answer) => JsonSerializer.Serialize(answer, Kept.GetOrAdd(source, Names));

    /// <summary>Null for no row and for one that can't be read.</summary>
    public static T? Read<T>(RealRow? row) where T : class
    {
        if (row is null) return null;
        try { return JsonSerializer.Deserialize<T>(row.Body, Kept.GetOrAdd(row.Provider, Names)); }
        catch (JsonException) { return null; }
    }

    /// <summary>The flight's row of this kind, if it is of this source: another one may have answered for it before.</summary>
    public static RealRow? Of(IFlightStore store, string flightId, string source, string kind) =>
        store.LoadReal(flightId, kind) is { } row && row.Provider == source ? row : null;
}
