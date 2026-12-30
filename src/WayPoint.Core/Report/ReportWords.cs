using System.Text.RegularExpressions;

namespace WayPoint.Core.Report;

/// <summary>
/// What free text may pass into a report: the words of wayPoint's own sentences (report-words.txt, made by
/// tools/report/words.mjs) with the products' names among them, which come with the plugins, short numbers, and the names of exceptions and of code. Every other word becomes "…".
/// </summary>
/// <param name="names">The products' names, one a line.</param>
public sealed partial class ReportWords(string names)
{
    private const string Gone = "…";
    private static readonly char[] Ends = [.. ".,:;!?()[]'\"|"];
    private readonly HashSet<string> _listed = [.. Lines(Own.Value), .. Lines(names)];

    private enum Kind { Word, Number, Gone, Punctuation }

    private sealed record Token(string Before, string Middle, string After, Kind Kind)
    {
        public override string ToString() => Before + (Kind == Kind.Gone ? ReportWords.Gone : Middle) + After;
    }

    // No Unicode digits or letters: what looks like a listed word must be one.
    [GeneratedRegex(@"^([0-9]{1,3}|0x[0-9A-Fa-f]{8}|([01][0-9]|2[0-3]):[0-5][0-9]Z|[0-9]{1,2}(\.[0-9]{1,2}){2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    [GeneratedRegex(@"^([A-Z][A-Za-z]*(Exception|Error)|Win32Exception)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExceptionName();

    // No name of code has a digit behind a dot or four in a row: an address or an id has. Only the compiler counts a class's members past 999.
    [GeneratedRegex(@"^(?!.*(\.[0-9]|[0-9]{5}|(?<!(DisplayClass|>[bd]__|>g__[A-Za-z0-9_]+\|)(?=1[0-9]{3}(?![0-9A-Za-z])))[0-9]{4}))(WayPoint|System|Microsoft)\.[A-Za-z0-9._+`<>\[\](),$&|]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodeName();

    /// <summary>A part of a name in capitals only, as a callsign or an airport is.</summary>
    [GeneratedRegex("(?<![A-Za-z])[A-Z]{3,}(?![A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex Capitals();

    [GeneratedRegex(@"^[A-Za-z][a-z']*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Plain();

    /// <summary>The text with one space between its words; what may not pass is "…", and neighbours of that kind are one.</summary>
    /// <param name="numbers">False where a sentence names the flight's own numbers and times: then none passes.</param>
    public string Clean(string text, bool numbers = true)
    {
        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Cut).ToList();
        DropRows(tokens, numbers ? 3 : 1);
        // A number beside a "…" may be the rest of what it stands for, as in a callsign written apart.
        DropNumbers(tokens, Enumerable.Range(0, tokens.Count));
        DropNumbers(tokens, Enumerable.Range(0, tokens.Count).Reverse());
        List<Token> kept = [];
        foreach (var token in tokens)
        {
            if (token.Kind == Kind.Gone && kept.Count > 0 && kept[^1].Kind == Kind.Gone) kept[^1] = kept[^1] with { After = token.After };
            else kept.Add(token);
        }
        return string.Join(' ', kept);
    }

    /// <summary>Whether nothing but "…" and punctuation is left of a cleaned text.</summary>
    public static bool SaysNothing(string cleaned) => cleaned.All(c => c == Gone[0] || char.IsWhiteSpace(c) || Ends.Contains(c));

    /// <summary>Stands between two words without parting them: punctuation, and "a", which may be a part of a callsign.</summary>
    private static bool PartsNothing(Token token) => token.Kind == Kind.Punctuation || token.Middle is "a" or "A";

    /// <summary>So many numbers in a row may be an id or an address written apart.</summary>
    private static void DropRows(List<Token> tokens, int length)
    {
        List<int> row = [];
        for (var i = 0; i <= tokens.Count; i++)
        {
            if (i < tokens.Count && PartsNothing(tokens[i])) continue;
            if (i < tokens.Count && tokens[i].Kind == Kind.Number) { row.Add(i); continue; }
            if (row.Count >= length) foreach (var at in row) tokens[at] = tokens[at] with { Kind = Kind.Gone };
            row.Clear();
        }
    }

    private static void DropNumbers(List<Token> tokens, IEnumerable<int> order)
    {
        var beside = false;
        foreach (var i in order)
        {
            if (PartsNothing(tokens[i])) continue;
            if (beside && tokens[i].Kind == Kind.Number) tokens[i] = tokens[i] with { Kind = Kind.Gone };
            beside = tokens[i].Kind == Kind.Gone;
        }
    }

    private Token Cut(string word)
    {
        var middle = word.Trim(Ends);
        if (middle.Length == 0) return new(word, "", "", Kind.Punctuation);
        var at = word.IndexOf(middle, StringComparison.Ordinal);
        var kind = Number().IsMatch(middle) ? Kind.Number : Passes(middle) ? Kind.Word : Kind.Gone;
        return new(word[..at], middle, word[(at + middle.Length)..], kind);
    }

    private bool Passes(string word) =>
        _listed.Contains(word) || (Plain().IsMatch(word) && _listed.Contains(word.ToLowerInvariant())) || ExceptionName().IsMatch(word)
        || (CodeName().IsMatch(word) && Capitals().Matches(word).All(m => _listed.Contains(m.Value)));

    private static IEnumerable<string> Lines(string list) => list.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static readonly Lazy<string> Own = new(() =>
    {
        using var stream = typeof(ReportWords).Assembly.GetManifestResourceStream("WayPoint.Core.Report.report-words.txt")
            ?? throw new InvalidOperationException("The list of a report's words is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });
}
