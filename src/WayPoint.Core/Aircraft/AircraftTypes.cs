using System.Text.RegularExpressions;

namespace WayPoint.Core.Aircraft;

/// <summary>
/// Maps an installed aircraft model to the code the planner takes. The codes are the planner's own; no add-on, maker or type
/// is named in the program. A model's own designator is not checked.
/// </summary>
public sealed partial class AircraftTypes(IReadOnlyList<string> codes)
{
    public static AircraftTypes None { get; } = new([]);

    private readonly HashSet<string> _known = [.. codes];

    [GeneratedRegex(@"^[A-Z0-9]{2,4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();

    public IReadOnlyList<string> Codes { get; } = codes;

    /// <summary>The designator, else the one tag that is a type the planner has. Two such tags say nothing.</summary>
    public string? CodeFor(AircraftModel model)
    {
        if (model.Designator?.Trim().ToUpperInvariant() is { } d && Shape().IsMatch(d)) return d;
        var tags = (model.RequiredTags ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.ToUpperInvariant()).Where(_known.Contains).Distinct().Take(2).ToList();
        return tags.Count == 1 ? tags[0] : null;
    }
}
