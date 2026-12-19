using System.Text.RegularExpressions;

namespace WayPoint.Core.Network;

/// <summary>The runways an ATIS names in a plain form. Empty where it names none, or names them two ways.</summary>
public sealed record AtisRunways(IReadOnlyList<string> Landing, IReadOnlyList<string> Departure);

public static partial class AtisRunway
{
    private const string Number = @"(?:0[1-9]|[12]\d|3[0-6])[LCR]?(?![\dA-Z])";
    private const string Kind = "LANDING|LDG|ARRIVALS?|ARR|DEPARTURES?|DEPARTING|DEP|TAKE ?OFF";

    [GeneratedRegex($@"(?:\b(?<kind>{Kind})(?:\s+(?:AND|&)\s+(?<kind>{Kind}))?\s+)?\b(?:RUNWAYS?|RWYS?)\s+(?<use>IN USE\s+(?:IS\s+|ARE\s+)?)?(?<list>{Number}(?:\s*(?:,|AND|&)\s*(?:(?:RUNWAY|RWY)\s+)?{Number})*)(?<after>\s+IN USE)?")]
    private static partial Regex Mention();
    [GeneratedRegex(Number)]
    private static partial Regex One();
    [GeneratedRegex(@"\b(CLOSED|CLSD|NOT IN USE|UNSERVICEABLE|U/S)(?![A-Z])")]
    private static partial Regex Closed();

    public static AtisRunways Read(string text)
    {
        List<(bool Landing, bool Departure, bool InUse, List<string> Runways)> said = [];
        HashSet<string> named = [];
        foreach (var sentence in text.ToUpperInvariant().Split('.', ';'))
            foreach (Match m in Mention().Matches(sentence))
            {
                var runways = One().Matches(m.Groups["list"].Value).Select(r => r.Value).ToList();
                named.UnionWith(runways);
                if (Closed().IsMatch(sentence[(m.Index + m.Length)..])) continue;
                var kinds = m.Groups["kind"].Captures.Select(c => c.Value).ToList();
                said.Add((kinds.Any(k => k.StartsWith('L') || k.StartsWith("ARR", StringComparison.Ordinal)),
                    kinds.Any(k => k.StartsWith('D') || k.StartsWith('T')),
                    m.Groups["use"].Success || m.Groups["after"].Success, runways));
            }

        var specific = said.Where(s => s.Landing || s.Departure).ToList();
        var inUse = said.Where(s => !s.Landing && !s.Departure && s.InUse).ToList();
        // A bare "RWY 16" counts only when it is the single runway named.
        var bare = specific.Count == 0 && named.Count == 1 ? said.Where(s => !s.InUse).ToList() : [];

        IReadOnlyList<string> For(bool landing)
        {
            var mine = specific.Where(s => landing ? s.Landing : s.Departure).ToList();
            if (mine.Count == 0) mine = inUse.Count > 0 ? inUse : bare;
            var ways = mine.Select(s => s.Runways).DistinctBy(r => string.Join(' ', r.Order(StringComparer.Ordinal))).ToList();
            return ways.Count == 1 ? ways[0] : [];
        }
        return new(For(true), For(false));
    }
}
