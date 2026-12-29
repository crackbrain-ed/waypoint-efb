using System.Globalization;

namespace WayPoint.Tests.Net;

/// <summary>What has to be before a line is played. All that are given have to hold; none is the end of the line before.</summary>
/// <param name="At">The step, counted from the start.</param>
/// <param name="After">Steps since the line before was played, or since <paramref name="When"/> or <paramref name="Mark"/> came true.</param>
/// <param name="Mark">A moment of the path, by the state of the sim it brings.</param>
/// <param name="When">What a state shows: "ask=makePlan", "stage=cruise", "flight=completed", "tracker=records", a part of the world, or what a core did since the line before: "act=press:network:file"; or what the pilot can press: "offers=Resume".</param>
internal sealed record Due(int? At = null, int? After = null, string? Mark = null, IReadOnlyList<string>? When = null);

internal enum Deed { Press, World, Core, Fly }

/// <param name="What">The word of a press, the state of the table, or what the core does.</param>
/// <param name="Values">"from=XEXA".</param>
internal sealed record Scene(int Line, Due Due, Deed Deed, string What, IReadOnlyDictionary<string, string> Values);

/// <param name="Kind">done, skipped, question, or gate: dispatched, and all that comes before the first movement is over.</param>
internal sealed record Ends(string Kind, int By, string? Question = null);

/// <summary>One evening as it stands in its file. One that says too little, or a thing the table does not know, is refused whole.</summary>
internal sealed record Script(string Name, IReadOnlyList<string> Cases, IReadOnlyList<string> Start, string Flight, string Pilot, int Limit, IReadOnlyList<Scene> Scenes, IReadOnlyList<(int By, IReadOnlyList<string> Words)> Expects, Ends End)
{
    /// <summary>Of what the core's log is to say that failed, a part each: "Reading the network failed".</summary>
    public IReadOnlyList<string> Fails { get; init; } = [];
    /// <summary>What must be so at its last step, not only once: "1 filings".</summary>
    public IReadOnlyList<IReadOnlyList<string>> Lasts { get; init; } = [];
    public static readonly IReadOnlyList<string> Pilots = ["script", "willing", "absent", "refusing"];
    /// <summary>Of the path as it is flown.</summary>
    public static readonly IReadOnlyDictionary<string, string> Marks = new Dictionary<string, string> { ["airborne"] = "flight", ["parked"] = "parked" };
    private static readonly string[] Cores = ["restart", "crash", "gone", "update", "second", "copy"], Shows = ["ask", "stage", "flight", "tracker", "found", "offers"];

    public static Script Read(string text, string file)
    {
        List<string> wrong = [];
        var (name, flight, pilot) = ("", "", "");
        int? limit = null;
        Ends? end = null;
        List<string> cases = [], start = [], fails = [];
        List<IReadOnlyList<string>> lasts = [];
        List<Scene> scenes = [];
        List<(int, IReadOnlyList<string>)> expects = [];
        List<string>? when = null;
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = i + 1;
            var words = Words(lines[i].Split('#')[0]);
            if (words.Count == 0) continue;
            void Wrong(string why) => wrong.Add($"line {line}: {why}");
            int? Number(int at) => at < words.Count && int.TryParse(words[at].TrimStart('+'), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
            switch (words[0])
            {
                case "run" when words.Count == 2: name = words[1]; break;
                case "cases": cases.AddRange(words[1..]); break;
                case "start":
                    foreach (var w in words[1..])
                        if (State(w) is { } state) start.Add(state); else Wrong($"the table has no {w}");
                    break;
                case "flight" when words.Count == 2: flight = words[1]; break;
                case "pilot" when words.Count == 2 && Pilots.Contains(words[1]): pilot = words[1]; break;
                case "limit" when words.Count == 2 && Number(1) is { } n: limit = n; break;
                case "when" when words.Count > 1:
                    foreach (var w in words[1..].Where(w => !Shows.Contains(w.Split('=')[0]) && State(w) is null && Done(w) is null || w.StartsWith("offers=", StringComparison.Ordinal) && !Net.Words.All.Contains(w[7..]))) Wrong($"no state shows {w}");
                    when = words[1..];
                    break;
                case "expect" when words is ["expect", "by", _, _, ..] && Number(2) is { } by: expects.Add((by, words[3..])); break;
                case "expect" when words is ["expect", "end", _, _, ..]: lasts.Add(words[2..]); break;
                case "expect" when words is ["expect", "line", { Length: > 0 } said]: fails.Add(said); break;
                case "end":
                    if (words is ["end", "done" or "skipped" or "gate", "by", _] && Number(3) is { } last) end = new(words[1], last);
                    else if (words is ["end", "question", _]) end = new("question", int.MaxValue, words[2]);
                    else Wrong("no such end");
                    break;
                case "at" or "pilot" or "world" or "core":
                    var due = new Due(When: when);
                    when = null;
                    if (words[0] == "at")
                    {
                        if (words is ["at", "mark", var mark, ..] && Marks.ContainsKey(mark)) (due, words) = (due with { Mark = mark }, words[3..]);
                        else if (Number(1) is { } n) (due, words) = (words[1][0] == '+' ? due with { After = n } : due with { At = n }, words[2..]);
                        else { Wrong("no such moment"); break; }
                    }
                    if (Act(line, due, words) is { } act) scenes.Add(act); else Wrong($"nothing does \"{string.Join(' ', words)}\"");
                    break;
                default: Wrong($"\"{lines[i].Trim()}\" says nothing"); break;
            }
        }
        if (name.Length == 0) wrong.Add("it has no name");
        if (flight.Length == 0) wrong.Add("it names no flight");
        if (pilot.Length == 0) wrong.Add("it does not say how the pilot is");
        if (limit is null) wrong.Add("it has no limit");
        if (end is null) wrong.Add("it has no end");
        if (end?.By is { } to && to != int.MaxValue && to > limit) wrong.Add("its end is later than its limit");
        if (when is not null) wrong.Add("its last \"when\" holds nothing");
        if (scenes.Any(a => a.Deed == Deed.Fly) != (flight != "none")) wrong.Add("a flight is named and never flown, or flown and not named");
        return wrong.Count == 0 ? new(name, cases, start, flight, pilot, limit!.Value, scenes, expects, end!) { Fails = fails, Lasts = lasts }
            : throw new InvalidDataException($"{file} is no evening:\n{string.Join("\n", wrong)}");
    }

    private static Scene? Act(int line, Due due, List<string> words)
    {
        if (words is ["pilot", "flies", ..]) return new(line, due, Deed.Fly, "flies", Values(words[2..]));
        if (words is ["pilot", "press", var word, ..]) return new(line, due, Deed.Press, word, Values(words[3..]));
        if (words is ["core", var does, ..] && Cores.Contains(does)) return new(line, due, Deed.Core, does, Values(words[2..]));
        if (words is ["world", var key, ..] && State(key) is { } state) return new(line, due, Deed.World, state, Values(words[2..].Select(w => w.Contains('=') ? w : $"for={w}")));
        return null;
    }

    private static Dictionary<string, string> Values(IEnumerable<string> words) => words.ToDictionary(w => w.Split('=')[0], w => w[(w.IndexOf('=') + 1)..]);

    /// <summary>"act=press:network:file", or "act=open:airline" for anything opened there, in a new window or the one it has; null for any other word.</summary>
    public static (Act Act, string On, string? What)? Done(string word) => word.StartsWith("act=", StringComparison.Ordinal) && word[4..].Split(':', 3) is [var act, var on, .. var what]
        && Enum.TryParse<Act>(act, true, out var does) && World.Table.Parts.Any(p => p.Id == on) ? (does, on, what.FirstOrDefault()) : null;

    /// <summary>"part=state" as the table's "part.state"; null for one it lacks.</summary>
    public static string? State(string word) => World.Table.States.FirstOrDefault(s => s.Key == word.Replace('=', '.'))?.Key;

    /// <summary>What stands in quotes is one word, also after a "=".</summary>
    private static List<string> Words(string line) => [.. System.Text.RegularExpressions.Regex.Matches(line, "[^\\s\"=]+=\"[^\"]*\"|\"[^\"]*\"|\\S+").Select(m => m.Value.Replace("\"", ""))];
}
