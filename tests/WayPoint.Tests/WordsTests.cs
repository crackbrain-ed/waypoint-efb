using System.Text.RegularExpressions;
using WayPoint.Core;

namespace WayPoint.Tests;

/// <summary>No sentence of the core, the app or a plugin says "can't tell": what is not known is said so, or its reason and what to do.
/// And none says how often wayPoint looks, saves or asks, or its limit (1.0.11, N3).</summary>
public sealed partial class WordsTests
{
    [Fact]
    public void An_answer_for_a_press_that_failed_says_that_nothing_was_changed()
    {
        Assert.Equal("wayPoint can't save your setup. Nothing was changed.", Words.SetupNotSaved);
        Assert.Equal("wayPoint can't save your setup: it can't keep your damaged settings file. Nothing was changed. Check for a full disk or a write-protected file, then try again.", Words.DamagedNotCopied);
        Assert.Equal("wayPoint didn't understand that. Nothing was changed.", Words.NotUnderstood);
    }

    [Theory]
    [InlineData("BackupRoutes.cs", "The disk has too little free space to put the backup in place. Nothing was changed.")]
    [InlineData("BackupRoutes.cs", "That backup did not pass its check. Nothing was changed.")]
    [InlineData("BackupRoutes.cs", "The backup did not open. Your flights file is back as it was.")]
    [InlineData("BackupRoutes.cs", "The backup did not open, and your flights file could not be put back. Nothing was deleted: rename it back to waypoint.sqlite while wayPoint is closed.")]
    [InlineData("BackupRoutes.cs", "The backup was not put in place. Nothing was changed. Try again.")]
    [InlineData("WebServer.cs", "Type {} to erase everything. Nothing was changed.")]
    [InlineData("WebServer.cs", "No place was chosen for the copy. Nothing was reset.")]
    [InlineData("WebServer.cs", "The copy was not saved there. Nothing was reset. Choose another place.")]
    [InlineData("WebServer.cs", "That app's file was not read. Nothing was changed.")]
    [InlineData("HistoryService.cs", "Your {} ID is saved, but the imported history couldn't be removed. Remove it in the Logbook, on Flights.")]
    [InlineData("RealWorldService.cs", "{} didn't answer. Nothing was saved. Try again.")]
    [InlineData("RealWorldService.cs", "{} did not accept the key. Nothing was fetched. Paste a new key in Settings, Accounts.")]
    [InlineData("RealWorldService.cs", "The key was not saved on this PC. Try again.")]
    [InlineData("RealWorldService.cs", "This flight's plan was not read. Nothing was fetched. Try again.")]
    [InlineData("SetupAnswers.cs", "wayPoint couldn't set this in Windows. Nothing was changed. Try again.")]
    [InlineData("SetupAnswers.cs", "That file name can't be used. Nothing was saved. Rename the file, then choose it again.")]
    public void An_answer_says_what_was_lost_and_what_stays(string file, string says) =>
        Assert.Contains(says, Files("WayPoint.App").Where(f => Path.GetFileName(f) == file).SelectMany(f => SaidIn(File.ReadAllText(f))).Select(s => s.Text));

    /// <summary>"Can't tell" in every spelling a source may have.</summary>
    [GeneratedRegex("\\bcan( ?not|('|’|&apos;|\\\\u2019|\\\\u0027)t) tell\\b", RegexOptions.IgnoreCase)]
    private static partial Regex CantTell();

    [Theory]
    [InlineData("\"Can't tell\"", true)]
    [InlineData("\"wayPoint can’t tell if it runs.\"", true)]
    [InlineData("\"Landing can&apos;t tell.\"", true)]
    [InlineData("\"why\": \"It can\\u0027t tell: the plan has no type\"", true)]
    [InlineData("\"It cannot tell.\"", true)]
    [InlineData("\"It can not tell.\"", true)]
    [InlineData("\"Not known: the plan has no type\"", false)]
    [InlineData("Answer.CantTell(why)", false)]
    public void The_search_finds_the_words_in_every_spelling(string line, bool found) => Assert.Equal(found, CantTell().IsMatch(line));

    /// <summary>"Every 15 s", "again in 12 s", "within 60 s", "after 15 minutes", "in 8 s", "wait 30 s": the number written, or put in.</summary>
    [GeneratedRegex("\\b(every|in|within|after|wait) (\\d+|\\{[^{}\"]*\\}) ?(s|secs?|seconds?)\\b|\\b(every|again in|within|after) (\\d+|\\{[^{}\"]*\\}) ?(min|minutes?)\\b|\\b(once a|every) (second|minute)\\b", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();

    /// <summary>The countdown with its Stop and the PIN wait are the pilot's to act on, and a log line is not the page.</summary>
    private static readonly (string File, string Words)[] Kept =
        [("Toasts.cs", "{count.Names.Client} in {count.SecondsLeft} s"), ("LockRoutes.cs", "Wait {answer.WaitSeconds} s, then try again."), ("SimLinkSource.cs", "trying again every 5 s.")];

    [Theory]
    [InlineData("\"wayPoint looks again every 15 s.\"", true)]
    [InlineData("$\"wayPoint asks again in {RetryIn} s.\"", true)]
    [InlineData("$\"didn't see it running within {StartingRules.Wait(e.Tool).TotalSeconds:0} s.\"", true)]
    [InlineData("\"Read once a second.\"", true)]
    [InlineData("\"wayPoint keeps looking.\"", false)]
    [InlineData("$\"ATC ahead in about {minutes:0} min\"", false)]
    [InlineData("$\"Wait {answer.WaitSeconds} s, then try again.\"", true)]
    [InlineData("\"MSFS was not ready after 15 minutes.\"", true)]
    [InlineData("$\"not ready within {limit.TotalMinutes:0} min\"", true)]
    [InlineData("$\"after {read.Rows} sessions\"", false)]
    [InlineData("$\"It can ask again at {at}.\"", false)]
    public void The_search_finds_how_often_and_how_long(string line, bool found) => Assert.Equal(found, Noise().IsMatch(line));

    [Fact]
    public void No_sentence_says_how_often_wayPoint_looks_or_its_limit() =>
        Assert.Empty(Lines().Where(l => l.Text.Contains('"') && Noise().IsMatch(l.Text) && !Kept.Any(k => k.File == l.File && l.Text.Contains(k.Words)))
            .Select(l => $"{l.File}: {l.Text}"));

    /// <summary>The words wayPoint wrote before 1.0.8. Kept lines have them, so they are looked for as they were; no line is written with them any more.</summary>
    private const string WrittenBefore108 = "new(\"In the air\", \"nm\", \"yours can't tell\", \"the real flight can't tell\", \"can't tell on either side\"),";

    [Fact]
    public void No_sentence_says_cant_tell() =>
        Assert.Equal([$"RealComparison.cs: {WrittenBefore108}"],
            Lines("WayPoint.Core", "WayPoint.App", "WayPoint.Plugins", "WayPoint.VPilotPlugin").Where(l => CantTell().IsMatch(Regex.Replace(l.Text, "(?<=[;,{}] ?)// .*", ""))).Select(l => $"{l.File}: {l.Text}"));

    /// <summary>The words that went for the one of flying (1.0.15, T1): one thing has one name. An invented page of another site keeps the words of that site.</summary>
    [GeneratedRegex("\"[^\"]*\\b(plan route|sector heights|your arrival|left the blocks|flight time|touchdown rate|at the gate|refuel done|storms in|no storms?|(your|a|the) filing (that|is|on|at)|submit the filing|filings (on|couldn't))\\b", RegexOptions.IgnoreCase)]
    private static partial Regex Retired();

    [Theory]
    [InlineData("$\"No storm or turbulence warnings on the route{until}.\"", true)]
    [InlineData("(\"Submit the filing\", FileYourself)", true)]
    [InlineData("$\"wayPoint files your plan on {network}.\"", false)]
    [InlineData("\"No thunderstorms in the forecast.\"", false)]
    [InlineData("new(\"storms\", Storms(report, Name))", false)]
    public void The_search_finds_a_word_that_was_replaced(string line, bool found) => Assert.Equal(found, Retired().IsMatch(line));

    /// <summary>The start of a line on the airline's own event page: it is looked for there and never shown.</summary>
    private const string ReadFromThePage = "l.StartsWith(\"Flight time\"";

    [Fact]
    public void No_sentence_has_a_word_of_flying_that_was_replaced() =>
        Assert.Empty(Lines("WayPoint.Core", "WayPoint.App", "WayPoint.Plugins").Where(l => !l.File.StartsWith("Fake") && Retired().IsMatch(l.Text) && !l.Text.Contains(ReadFromThePage)).Select(l => $"{l.File}: {l.Text}"));

    private static readonly string Root = FindRoot();

    /// <summary>A text as a source has it, "{}" where something is filled in; texts that are added up are one.</summary>
    private sealed record Said(string Text, int From, int To);

    /// <summary>The string literals of a source, those inside what is filled in too. Raw ones hold scripts and SQL, no sentences.</summary>
    private static List<Said> SaidIn(string source)
    {
        var found = new List<Said>();
        Code(0, false);
        var starts = found.ToDictionary(l => l.From);
        var joined = new HashSet<int>();
        return [.. found.OrderBy(l => l.From).Where(l => !joined.Contains(l.From)).Select(Whole).ToList()];

        Said Whole(Said one)
        {
            while (Plus().Match(source, one.To) is { Success: true } plus && starts.TryGetValue(one.To + plus.Length, out var next))
            {
                joined.Add(next.From);
                one = new(one.Text + string.Concat(Enumerable.Repeat("{}", plus.Groups[1].Captures.Count)) + next.Text, one.From, next.To);
            }
            return one;
        }
        int Code(int i, bool inHole)
        {
            for (var depth = 0; i < source.Length;)
            {
                if (string.CompareOrdinal(source, i, "//", 0, 2) == 0) i = After("\n", i);
                else if (string.CompareOrdinal(source, i, "/*", 0, 2) == 0) i = After("*/", i + 2);
                else if (Opens().Match(source, i) is { Success: true } opens) i = Text(i, i + opens.Length, opens.Groups[2].Value, opens.Groups[1].Value);
                else if (source[i] == '\'') i = After("'", source[i + 1] == '\\' ? i + 3 : i + 1);
                else if (inHole && depth == 0 && source[i] == '}') return i;
                else depth += source[i++] switch { '{' => 1, '}' => -1, _ => 0 };
            }
            return i;
        }
        int After(string mark, int i) => source.IndexOf(mark, i, StringComparison.Ordinal) is >= 0 and var at ? at + mark.Length : source.Length;
        int Text(int from, int i, string quotes, string signs)
        {
            var said = new System.Text.StringBuilder();
            bool raw = quotes.Length > 2, verbatim = signs.Contains('@');
            var hole = new string('{', raw ? signs.Length : 1);
            while (i < source.Length)
            {
                if (verbatim && string.CompareOrdinal(source, i, "\"\"", 0, 2) == 0) { said.Append('"'); i += 2; }
                else if (string.CompareOrdinal(source, i, quotes, 0, quotes.Length) == 0) { i += quotes.Length; break; }
                else if (!raw && !verbatim && source[i] == '\\') { said.Append(source[i + 1] is 'n' or 'r' or 't' ? ' ' : source[i + 1]); i += 2; }
                else if (signs.Contains('$') && !raw && (string.CompareOrdinal(source, i, "{{", 0, 2) == 0 || string.CompareOrdinal(source, i, "}}", 0, 2) == 0)) { said.Append(source[i]); i += 2; }
                else if (signs.Contains('$') && string.CompareOrdinal(source, i, hole, 0, hole.Length) == 0) { said.Append("{}"); i = Code(i + hole.Length, true) + hole.Length; }
                else said.Append(source[i++]);
            }
            if (!raw) found.Add(new(said.ToString(), from, i));
            return i;
        }
    }

    [GeneratedRegex("\\G([$@]*)(\"{3,}|\")")]
    private static partial Regex Opens();

    [GeneratedRegex("\\G\\s*\\+\\s*([\\w.!?]+(?:\\([^()\"]*\\))?\\s*\\+\\s*)*")]
    private static partial Regex Plus();

    /// <summary>What stands before a text of the log, of an exception or of a search on its statement: no pilot reads it.</summary>
    [GeneratedRegex("\\b_?log\\??(\\.\\w+)?\\($|\\b_?log\\??\\.(Invoke|Write)\\(|\\bthrow new \\w+|\\bnew \\w*Exception\\(|Regex(\\.\\w+)?\\(([^()]|\\([^()]*\\))*$|\\.(Contains|StartsWith|EndsWith|IndexOf|Replace|Split|Equals)\\(\\s*[$@]*$", RegexOptions.IgnoreCase)]
    private static partial Regex Unread();

    /// <summary>Queries, addresses and what begins as a line of the log does.</summary>
    [GeneratedRegex("\\bSELECT\\b|\\bUPDATE \\S+ SET\\b|\\bjson_\\w+\\(|\\bINSERT\\b|\\bDELETE FROM\\b|\\bfunction\\b|://|^(App versions|Updates|Reset|Backup|Notifications?|Runways|Start): ")]
    private static partial Regex Technical();

    /// <summary>The table of the guide whose head begins so, cell by cell.</summary>
    private static List<string[]> Table(string head) =>
        [.. File.ReadLines(Path.Combine(Root, "design-system", "line", "wording.md")).SkipWhile(l => !l.StartsWith(head)).Skip(2).TakeWhile(l => l.StartsWith('|'))
            .Select(l => l.Split('|')[1..^1].Select(c => c.Trim().Trim('`')).ToArray())];

    /// <summary>The first table of section 5; each phrase is looked for whole, in every spelling of "can't" and "could not", a button (with a capital) as it is written.</summary>
    private static readonly (string Phrase, Regex Finds)[] Never = [.. Table("| Say | Never |").SelectMany(r => r[1].Split(", ")).Select(p => (p, new Regex(
        $"{(char.IsLetter(p[0]) ? "\\b" : "")}{Regex.Escape(p).Replace("can't", "(can('|’)?t|can ?not)").Replace("could\\ not", "could( not|n('|’)t)")}{(char.IsLetter(p[^1]) ? "\\b" : "")}", char.IsUpper(p[0]) ? RegexOptions.None : RegexOptions.IgnoreCase)))];

    /// <summary>An honest text that has such a phrase in it.</summary>
    private static readonly (string? File, string Text, string Why)[] Honest =
        [(null, "API token", "the source's own name for its key"), (null, "Example Tool", "the name of an invented app"), ("ReportFacts.cs", "can retry", "a fact of a report to the maker"), ("ReportFacts.cs", "^Tools$", "a heading of a report to the maker"),
        ("RealComparison.cs", "^(yours|the real flight) can't tell$|^can't tell on either side$", "looked for in the lines kept before 1.0.8")];

    /// <summary>By the kind of a text: how many sentences, words in one, and characters.</summary>
    private static readonly Dictionary<string, int[]> Limits =
        Table("| Kind | Sentences |").ToDictionary(r => r[0], r => r[1..].Select(c => c.Length == 0 ? int.MaxValue : int.Parse(c)).ToArray());

    private static IEnumerable<string> Faults(string text, string? kind, string? file)
    {
        // A colon ends the count of words, and no sentence.
        var all = Regex.Split(text, "(?<=[.?:])\\s+").Where(s => s.Length > 0).ToArray();
        var most = Limits.Values.Max(l => l[1]);
        int Words(string one) => one.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        foreach (var one in all)
        {
            var rest = Honest.Where(h => h.File is null || h.File == file).Aggregate(one, (t, own) => Regex.Replace(t, own.Text, "…"));
            foreach (var (phrase, _) in Never.Where(n => n.Finds.IsMatch(rest))) yield return $"\"{phrase}\": {one}";
            if (Words(one) > most) yield return $"over {most} words: {one}";
        }
        if (Regex.IsMatch(text, "…|\\.\\.\\.")) yield return $"three dots: {text}";
        if (kind is null) yield break;
        var (sentences, words, characters) = (Limits[kind][0], Limits[kind][1], Limits[kind][2]);
        if (sentences == 0 ? text.EndsWith('.') : Regex.Count(text, "[.?](?=\\s|$)") > sentences) yield return $"{kind} {(sentences == 0 ? "with a full stop" : $"over {sentences} sentences")}: {text}";
        if (all.Any(one => Words(one) > words)) yield return $"{kind} over {words} words: {text}";
        if (text.Replace("{}", "").Length > characters) yield return $"{kind} over {characters} characters: {text}";
    }

    /// <summary>The kind of a text by its place: title and body are the two that follow the kind of a notification, and a press on it has its words before its act.</summary>
    private static Func<Said, string?> KindIn(string source, List<Said> all)
    {
        var places = new List<(int From, int To, string Kind)>();
        foreach (Match before in Regex.Matches(source, @"\bToastKind\.\w+,(?!\s*\w+:)|\bTell\((""\w+""|Station\([^()]*\)),"))
        {
            var title = ArgumentEnd(before.Index + before.Length);
            places.Add((before.Index + before.Length, title, "notification title"));
            if (source[title] == ',') places.Add((title, ArgumentEnd(title + 1), "notification body"));
        }
        return one => Regex.IsMatch(source[one.To..Math.Min(source.Length, one.To + 20)], @"^,\s*ToastPress\.") ? "button" : places.Find(p => one.From >= p.From && one.To <= p.To).Kind;

        int ArgumentEnd(int at)
        {
            for (var depth = 0; ; at++)
            {
                if (all.Find(l => l.From == at) is { } text) at = text.To;
                if (depth == 0 && (source[at] is ',' or ')' or ']' or ';')) return at;
                depth += source[at] switch { '(' or '[' or '{' => 1, ')' or ']' or '}' => -1, _ => 0 };
            }
        }
    }

    private static IEnumerable<string> FaultsIn(string source, string? file = null)
    {
        var all = SaidIn(source);
        var kindOf = KindIn(source, all);
        foreach (var one in all)
        {
            var text = Regex.Replace(one.Text.Trim(), "\\s+", " ");
            var begin = Math.Max(source.LastIndexOfAny([';'], one.From), Math.Max(source.LastIndexOf("\n\n", one.From, StringComparison.Ordinal), one.From - 400));
            // One word without a capital is an id of the code.
            if (!Regex.IsMatch(text, "\\p{L}{2}.*\\s|\\s.*\\p{L}{2}|^\\p{Lu}\\p{Ll}+\\P{L}*$") || Technical().IsMatch(text) || Unread().IsMatch(source[Math.Max(begin, 0)..one.From])) continue;
            foreach (var fault in Faults(text, kindOf(one), file)) yield return fault;
        }
    }

    /// <summary>"Core.Plans" for a source of that folder, "App" for one that stands in none.</summary>
    private static string PartOf(string path)
    {
        var at = Path.GetRelativePath(Path.Combine(Root, "src"), path).Split(Path.DirectorySeparatorChar);
        return string.Join('.', at[..^1].Take(2)).Replace("WayPoint.", "");
    }

    /// <summary>What is still open stands in WordsKept, one file for each part, one entry on a line, sorted. A new one fails, and a mended one has to leave.</summary>
    private static List<string> KeptFaults(Dictionary<string, string[]> now, Dictionary<string, string[]> kept)
    {
        var faults = new List<string>();
        foreach (var part in now.Keys.Union(kept.Keys).Order(StringComparer.Ordinal))
        {
            string[] found = now.GetValueOrDefault(part) ?? [], listed = kept.GetValueOrDefault(part) ?? [];
            faults.AddRange(found.Except(listed).Select(f => $"{part}.txt: new, {f}"));
            faults.AddRange(listed.Except(found).Select(f => $"{part}.txt: mended, take it out: {f}"));
            if (found.Length == 0 && listed.Length == 0) faults.Add($"{part}.txt: empty, delete it");
            else if (found.ToHashSet().SetEquals(listed) && !found.SequenceEqual(listed)) faults.Add($"{part}.txt: sorted, each once");
        }
        return faults;
    }

    /// <summary>A second copy of a hit is one more: "... (2)".</summary>
    private static string[] Numbered(IEnumerable<string> hits) =>
        [.. hits.GroupBy(h => h).SelectMany(g => g.Select((h, i) => i == 0 ? h : $"{h} ({i + 1})")).Order(StringComparer.Ordinal)];

    private static IEnumerable<string> TitlesIn(string json) => Regex.Matches(json, "\"title\": *\"([^\"]*)\"").Select(m => m.Groups[1].Value);

    [Fact]
    public void No_text_has_a_phrase_of_Never_or_goes_over_a_limit_but_those_on_the_lists()
    {
        var now = Files("WayPoint.Core", "WayPoint.App", "WayPoint.Plugins", "WayPoint.VPilotPlugin").Where(f => !Path.GetFileName(f).StartsWith("Fake") && !f.Contains("Replay"))
            .SelectMany(f => FaultsIn(File.ReadAllText(f).ReplaceLineEndings("\n"), Path.GetFileName(f)).Select(hit => (Part: PartOf(f), Hit: $"{Path.GetFileName(f)}: {hit}")))
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, "src", "WayPoint.Plugins", "Apps"), "*.json").SelectMany(f => TitlesIn(File.ReadAllText(f)).SelectMany(t => Faults(t, null, null)).Select(hit => (Part: PartOf(f), Hit: $"{Path.GetFileName(f)}: {hit}"))))
            .GroupBy(h => h.Part).ToDictionary(g => g.Key, g => Numbered(g.Select(h => h.Hit)));
        var kept = Directory.EnumerateFiles(Path.Combine(Root, "tests", "WayPoint.Tests", "WordsKept"), "*.txt").ToDictionary(f => Path.GetFileNameWithoutExtension(f), File.ReadAllLines);
        var faults = KeptFaults(now, kept);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [InlineData("Say(\"Your flights can't be read.\"); // can't be read", "\"can't be read\": Your flights can't be read.")]
    [InlineData("Say(\"wayPoint can’t tell if it runs.\");", "\"can't tell\": wayPoint can’t tell if it runs.")]
    [InlineData("Say(\"It couldn’t be read.\");", "\"could not be read\": It couldn’t be read.")]
    [InlineData("Say($\"{name} is ready. Click {(late ? \"it\" : \"here\")}.\");", "\"click\": Click {}.")]
    [InlineData("Say(\"Nothing was switched: press Read again.\");", "\"Read again\": press Read again.")]
    [InlineData("Say(\"Your airlines were read again.\");", null)]
    [InlineData("Say(\"one two three four five six seven \" + \"eight nine ten eleven twelve thirteen fourteen fifteen.\");", "over 14 words: one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen.")]
    [InlineData("Say(\"one two three four five six seven \" + \"eight nine ten eleven twelve thirteen fourteen.\");", null)]
    [InlineData("Say(\"one two three four five six seven \" + n + \" eight nine ten eleven twelve thirteen fourteen.\");", "over 14 words: one two three four five six seven {} eight nine ten eleven twelve thirteen fourteen.")]
    [InlineData("var a = Regex.IsMatch(b, \"maybe it\") ? \"Maybe later\" : null;", "\"maybe\": Maybe later")]
    [InlineData("Say(\"Tools\", \"It can retry.\");", "\"tools\": Tools", "\"retry\": It can retry.")]
    [InlineData("Say(\"countdown\", \"tool-hidden\", \"/api/setup/tools\");", null)]
    [InlineData("Say(\"Reading your plan...\");", "three dots: Reading your plan...")]
    [InlineData("log?.Invoke($\"The list can't be read: {why}\");", null)]
    [InlineData("Say(\"Press Start Flight.\", \"Flightradar24 API token\", \"The departure airport\", \"The toolbar\");", null)]
    [InlineData("new(id, ToastKind.Landing, \"A title which has thirty-nine characters\", \"A short body.\", now)", null)]
    [InlineData("new(id, ToastKind.Landing, $\"Extraordinarily uncomfortable circumstances {n}\", \"A short body.\", now)", "notification title over 40 characters: Extraordinarily uncomfortable circumstances {}")]
    [InlineData("new(id, ToastKind.Landing, \"Your landing.\", Clip(\"Soft.\", 90), now)", "notification title with a full stop: Your landing.")]
    [InlineData("new(id, ToastKind.Landing, Name(a, b), late ? \"Soft\" : \"One. Two. Three.\", now)", "notification body over 2 sentences: One. Two. Three.")]
    [InlineData("new(id, ToastKind.Landing, \"Your landing\", \"Extraordinarily uncomfortable circumstances notwithstanding, everybody disembarked without injuries.\", now)", "notification body over 90 characters: Extraordinarily uncomfortable circumstances notwithstanding, everybody disembarked without injuries.")]
    [InlineData("new(\"Open it now for me\", ToastPress.OpenAction)", "button over 4 words: Open it now for me")]
    public void The_search_finds_each_phrase_and_each_limit(string source, params string?[]? faults) => Assert.Equal(faults ?? [], FaultsIn(source));

    [Fact]
    public void A_list_is_held_exactly()
    {
        static Dictionary<string, string[]> Of(params string[] entries) => new() { ["App"] = entries };
        Assert.Empty(KeptFaults(Of("a", "b"), Of("a", "b")));
        Assert.Equal(["App.txt: new, b"], KeptFaults(Of("a", "b"), Of("a")));
        Assert.Equal(["App.txt: new, a"], KeptFaults(Of("a"), []));
        Assert.Equal(["App.txt: mended, take it out: b"], KeptFaults(Of("a"), Of("a", "b")));
        Assert.Equal(["App.txt: sorted, each once"], KeptFaults(Of("a", "b"), Of("b", "a")));
        Assert.Equal(["a", "a (2)", "b"], Numbered(["a", "b", "a"]));
        Assert.Equal("\"tool\": A tool", Assert.Single(TitlesIn("{ \"id\": \"tool\", \"title\": \"A tool\" }").SelectMany(t => Faults(t, null, null))));
        Assert.Equal(["App.txt: empty, delete it"], KeptFaults([], Of()));
    }

    private static string FindRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    private static string[] Files(params string[] projects)
    {
        var files = projects.SelectMany(p => Directory.EnumerateFiles(Path.Combine(Root, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToArray();
        Assert.NotEmpty(files);
        return files;
    }

    /// <summary>Every line of these projects that is not a comment: the core and the app when none is named.</summary>
    private static IEnumerable<(string File, string Text)> Lines(params string[] projects) =>
        Files(projects.Length > 0 ? projects : ["WayPoint.Core", "WayPoint.App"])
            .SelectMany(f => File.ReadLines(f).Select(l => l.Trim()).Where(l => !l.StartsWith("//")).Select(l => (Path.GetFileName(f), l)));
}
