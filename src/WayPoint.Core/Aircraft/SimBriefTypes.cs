using System.Text.RegularExpressions;

namespace WayPoint.Core.Aircraft;

/// <summary>
/// Maps an installed aircraft model to the code SimBrief takes. The codes are data, taken from SimBrief's own public list
/// (simbrief-types.txt); no add-on, maker or type is named in the program. A model's own designator is not checked.
/// </summary>
public interface ISimBriefTypes
{
    string? CodeFor(AircraftModel model);
    IReadOnlyList<string> Codes { get; }
}

public sealed partial class SimBriefTypes : ISimBriefTypes
{
    private static readonly string[] Shipped = Read();
    private readonly HashSet<string> _known;

    public SimBriefTypes() : this(Shipped) { }

    public SimBriefTypes(IReadOnlyList<string> codes) => (Codes, _known) = (codes, [.. codes]);

    [GeneratedRegex(@"^[A-Z0-9]{2,4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();

    public IReadOnlyList<string> Codes { get; }

    /// <summary>The designator, else the one tag that is a type SimBrief has. Two such tags say nothing.</summary>
    public string? CodeFor(AircraftModel model)
    {
        if (model.Designator?.Trim().ToUpperInvariant() is { } d && Shape().IsMatch(d)) return d;
        var tags = (model.RequiredTags ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.ToUpperInvariant()).Where(_known.Contains).Distinct().Take(2).ToList();
        return tags.Count == 1 ? tags[0] : null;
    }

    private static string[] Read()
    {
        using var stream = typeof(SimBriefTypes).Assembly.GetManifestResourceStream("WayPoint.Core.Aircraft.simbrief-types.txt")
            ?? throw new InvalidOperationException("The list of SimBrief's types is missing.");
        using var reader = new StreamReader(stream);
        return [.. reader.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(c => Shape().IsMatch(c))];
    }
}
