using System.Text.Json;
using System.Text.Json.Serialization;

namespace WayPoint.Tests.Net;

/// <param name="Version">"no version" for a site, and wherever none is given.</param>
/// <param name="At">The entries under fixtures/net/recorded it rests on, "file#entry"; the first is of this program and version. None for wayPoint itself.</param>
internal sealed record Seen(string Program, string Version, string What, IReadOnlyList<string>? At = null);

internal sealed record PartState
{
    public required string Id { get; init; }
    public string Part { get; set; } = "";
    public string Key => $"{Part}.{Id}";
    /// <summary>An evening may begin in it.</summary>
    public bool Start { get; init; }
    /// <summary>It can come during an evening.</summary>
    public bool During { get; init; }
    public required string Means { get; init; }
    /// <summary>Types and members of the program; empty where the program has no word for the state.</summary>
    public required IReadOnlyList<string> Code { get; init; }
    /// <summary>A member of the stand-ins, a fixture, what the run itself does ("run: ..."), or "missing".</summary>
    public required string StandIn { get; init; }
    /// <summary>With a missing stand-in: what makes the state.</summary>
    public string? Needs { get; init; }
    /// <summary>An observation, or the word "example".</summary>
    public JsonElement Seen { get; init; }

    public bool Example => Seen.ValueKind == JsonValueKind.String && Seen.GetString() == "example";
    public Seen? Observed => Seen.ValueKind == JsonValueKind.Object ? Seen.Deserialize<Seen>(StateTable.Json) : null;
}

internal sealed record Part(string Id, string Default, IReadOnlyList<PartState> States);

/// <summary>Every state of <paramref name="A"/> with every one of <paramref name="B"/>. "part.*" is each of a part, less those of <paramref name="But"/>.</summary>
/// <param name="AtStart">Only as a start: during an evening the two may meet.</param>
internal sealed record Never(IReadOnlyList<string> A, IReadOnlyList<string> B, string Why, IReadOnlyList<string>? But = null, bool AtStart = false);

/// <param name="Seconds">Null: the wait has no limit.</param>
/// <param name="Limit">The limit, or what waits where there is none.</param>
internal sealed record Wait(string On, double? Seconds, string Limit);

/// <param name="Sends">The fields it gives their words.</param>
/// <param name="Besides">Its other words, which go to none of them.</param>
internal sealed record Sender(IReadOnlyList<string> Sends, IReadOnlyList<string> Besides);

/// <summary>What has to stand somewhere in the table, listed outside the repository.</summary>
/// <param name="States">By state, those it stands for.</param>
/// <param name="Without">Those no state stands for, each with its reason.</param>
internal sealed record CaseList(IReadOnlyList<string> Every, IReadOnlyDictionary<string, IReadOnlyList<string>> States, IReadOnlyDictionary<string, string> Without)
{
    public const string File = "cases.json";

    public static CaseList Read(string text) => JsonSerializer.Deserialize<CaseList>(text, StateTable.Json)!;

    public IEnumerable<string> Wrong(StateTable table)
    {
        if (Every.Count == 0) yield return "it lists no case";
        var placed = States.Values.SelectMany(c => c).ToHashSet();
        foreach (var state in States.Keys.Except(table.States.Select(s => s.Key))) yield return $"names {state}, which the table lacks";
        foreach (var c in Every.Except(placed).Except(Without.Keys)) yield return $"{c} stands nowhere";
        foreach (var c in placed.Concat(Without.Keys).Distinct().Except(Every)) yield return $"{c} is no case";
        foreach (var c in placed.Intersect(Without.Keys)) yield return $"{c} has a state and a reason for none";
        foreach (var c in Without.Where(w => string.IsNullOrWhiteSpace(w.Value))) yield return $"{c.Key} has no reason";
    }
}

/// <summary>Every part of an evening with every state it can be in, as data. A file that says too little is refused whole.</summary>
internal sealed record StateTable
{
    public const string File = "states.json", Where = "tests/fixtures/net/states.json", Missing = "missing", Passes = "passes";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, PropertyNameCaseInsensitive = false,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
    };

    /// <summary>What makes the states without a stand-in, by name.</summary>
    public required IReadOnlyDictionary<string, string> Needs { get; init; }
    public required IReadOnlyList<Part> Parts { get; init; }
    /// <summary>By part, its start states once more: one that loses its mark, or gets one, by mistake is then noticed.</summary>
    public required IReadOnlyDictionary<string, string> Starts { get; init; }
    public required IReadOnlyList<Never> Never { get; init; }
    /// <summary>By type, each member: a state of the table, or "passes" for a moment on the way.</summary>
    public required IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Enums { get; init; }
    /// <summary>The program's other enums, each with why it is no state of an evening.</summary>
    public required IReadOnlyDictionary<string, string> NoStates { get; init; }
    /// <summary>By its place in the snapshot, each word a field may hold.</summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Words { get; init; }
    /// <summary>By "Type.Method", the places that give those fields their words.</summary>
    public required IReadOnlyDictionary<string, Sender> Senders { get; init; }
    /// <summary>The fields of that kind that hold no closed list, each with what they hold.</summary>
    public required IReadOnlyDictionary<string, string> OpenWords { get; init; }
    public required IReadOnlyDictionary<string, Wait> Waits { get; init; }

    public static string Text() => System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "net", File));

    public static StateTable Read(string text)
    {
        var table = JsonSerializer.Deserialize<StateTable>(text, Json)!;
        foreach (var part in table.Parts)
            foreach (var state in part.States) state.Part = part.Id;
        var wrong = table.Wrong().ToList();
        return wrong.Count == 0 ? table : throw new InvalidDataException($"In {Where}:\n{string.Join("\n", wrong)}");
    }

    public IEnumerable<PartState> States => Parts.SelectMany(p => p.States);

    /// <summary>Whether the two may stand in one start row.</summary>
    public bool MayStartWith(string a, string b) => !Refused(false).Contains((a, b));

    /// <summary>Whether the two may stand at one moment of an evening.</summary>
    public bool MayMeet(string a, string b) => !Refused(true).Contains((a, b));

    private readonly Dictionary<bool, HashSet<(string, string)>> _refused = [];
    private HashSet<(string, string)> Refused(bool during)
    {
        if (_refused.TryGetValue(during, out var known)) return known;
        var pairs = Never.Where(n => !during || !n.AtStart).SelectMany(n => Members(n.A, n.But).SelectMany(a => Members(n.B, n.But).Select(b => (a, b))));
        return _refused[during] = [.. pairs.SelectMany(p => new[] { p, (p.b, p.a) })];
    }

    private IEnumerable<string> Members(IReadOnlyList<string> of, IReadOnlyList<string>? but) =>
        of.SelectMany(s => s.EndsWith(".*", StringComparison.Ordinal) ? Parts.Single(p => p.Id == s[..^2]).States.Select(x => x.Key) : [s]).Except(but ?? []);

    private IEnumerable<string> Wrong()
    {
        var keys = States.Select(s => s.Key).ToHashSet();
        foreach (var twice in States.GroupBy(s => s.Key).Where(g => g.Count() > 1)) yield return $"{twice.Key} stands twice";
        foreach (var part in Parts)
            if (part.States.FirstOrDefault(s => s.Id == part.Default) is not { Start: true }) yield return $"{part.Id}: its default is no start state";
        foreach (var s in States)
        {
            if (!s.Start && !s.During) yield return $"{s.Key}: neither at the start nor during an evening";
            if (string.IsNullOrWhiteSpace(s.Means)) yield return $"{s.Key}: does not say what it means";
            if (!s.Example && s.Observed is not { Program.Length: > 0, Version.Length: > 0, What.Length: > 0 }) yield return $"{s.Key}: neither seen nor \"example\"";
            if (string.IsNullOrWhiteSpace(s.StandIn)) yield return $"{s.Key}: no stand-in";
            if (s.StandIn == Missing != s.Needs is not null || (s.Needs is { } needs && !Needs.ContainsKey(needs))) yield return $"{s.Key}: a missing stand-in, and not what makes it";
        }

        foreach (var part in Parts)
            if (string.Join(' ', part.States.Where(s => s.Start).Select(s => s.Id)) is var marked && marked != Starts.GetValueOrDefault(part.Id)) yield return $"{part.Id}: its states with \"start\" are not those of \"starts\": {marked}";
        foreach (var part in Starts.Keys.Except(Parts.Select(p => p.Id))) yield return $"\"starts\" names {part}, which the table lacks";

        foreach (var n in Never)
        {
            var named = n.A.Concat(n.B).Concat(n.But ?? []).ToList();
            var unknown = named.Where(k => !(keys.Contains(k) || (k.EndsWith(".*", StringComparison.Ordinal) && Parts.Any(p => p.Id == k[..^2])))).ToList();
            foreach (var k in unknown) yield return $"a pair names {k}, which the table lacks";
            if (string.IsNullOrWhiteSpace(n.Why)) yield return $"{string.Join(", ", named)}: no reason";
        }

        foreach (var (type, members) in Enums)
            foreach (var (member, state) in members)
                if (state != Passes && !keys.Contains(state)) yield return $"{type}.{member} is {state}, which the table lacks";
        foreach (var type in Enums.Keys.Intersect(NoStates.Keys)) yield return $"{type} is mapped and said to hold no state";
        foreach (var field in Words.Keys.Intersect(OpenWords.Keys)) yield return $"{field} has words and is said to be open";
        foreach (var twice in Waits.GroupBy(w => w.Value.Limit).Where(g => g.Count() > 1)) yield return $"{string.Join(" and ", twice.Select(w => w.Key))}: two waits with the limit {twice.Key}";
        foreach (var (name, w) in Waits)
            if (w.Seconds is <= 0 || string.IsNullOrWhiteSpace(w.On)) yield return $"{name}: a wait on nothing, or of no time";
    }
}
