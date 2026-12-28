using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// R10, the standing check: the core and the app name no product, in no comment and no file name, and no table of the page does.
/// A product's words belong to its plugin in WayPoint.Plugins. What is beside that is in <see cref="Kept"/>, name by name: what
/// 1.0.12 saved, answered with or was started with, and two paths of the build. ProgramNames.cs is looked through as the core is, as
/// the program takes its old names from there. No source and no text built into the program is left out, and there is no pattern.
/// </summary>
/// <remarks>
/// Not covered, on purpose: the sentences on the page's screens ("Connect VATSIM to fly online"). They stay for the design release.
/// Nor a list or a map of the page that has no name of its own, such as one that is returned: it is part of a screen's work.
/// In a table of the page a text counts when it is a name: it has no space, or nothing is left of it without the products' names.
/// </remarks>
public sealed class ProductWordTests
{
    /// <summary>
    /// The products, and the invented services of the tests: a core that knows those has been fitted to its tests. The app's own example
    /// run has Example Air, Example Tool and the type XTWN, so these three can't stand here.
    /// </summary>
    private static readonly Regex Words = new(
        "fenix|a220|gsx|fsdt|couatl|pegasus|vamsys|vpilot|simbrief|navigraph|active[ _-]?sky|as_fs|vatsim|ivao|flightradar|fr24|ads-?b|aviationweather|discord|pmdg"
        + "|" + InventedNames, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Example Air" as it is written is no such name: the example flight that ships with the program flies for it.</summary>
    private const string InventedNames = "example[ _-]?net(?!work)|example[ _-]?planner|exampleair";
    internal static readonly Regex Invented = new(InventedNames, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Saved = "saved by 1.0.12", Read = "read by an older page", Used = "a start option that people use", Address = "an address that is not a plugin's",
        Shown = "shown until the page has read the plugins",
        Fact = "the id of a fact in a report that was kept", Example = "the network of the example run", Build = "a path of the build";
    private const string Core = "src/WayPoint.Core/OldNames.cs", Options = "src/WayPoint.App/appsettings.json", Page = "src/web/src/oldNames.ts", Windows = "src/web/src/onThePc.ts",
        Program = "src/WayPoint.Plugins/ProgramNames.cs", Project = "src/WayPoint.App/WayPoint.App.csproj";

    /// <summary>
    /// The names that can't change any more. The table is closed: 1.0.12 is out, so nothing can be added to what it saved.
    /// Each stands once in its file, as a whole text in quotes, and in no other.
    /// </summary>
    private static readonly (string Name, string File, string Why)[] Kept =
    [
        ("simBrief", Core, Saved), ("simBriefSkipped", Core, Saved), ("vatsim", Core, Saved), ("vatsimSkipped", Core, Saved),
        ("simBriefInBrowser", Core, Saved), ("handlePegasus", Core, Saved), ("fr24Ceiling", Core, Saved), ("offVatsim", Core, Saved),
        ("startActiveSky", Core, Saved), ("startVpilot", Core, Saved), ("startPegasusApp", Core, Saved), ("refreshPegasus", Core, Saved),
        ("startPegasus", Core, Saved), ("completePegasus", Core, Saved), ("pegasusPressed", Core, Saved), ("vPilot", Core, Saved),
        ("simbrief", Core, Read), ("simBriefProfile", Core, Read), ("pegasus", Core, Read), ("pegasusLook", Core, Fact), ("any2Gsx", Core, Read),
        ("any2GsxOther", Core, Read), ("vatsimRequired", Core, Read), ("vatsim-event", Core, Read), ("https://github.com/vatsimnetwork/", Core, Address),
        ("VPilot", Options, Used),
        ("vatsimId", Program, Read), ("fr24Last30Days", Program, Read), ("pegasus-over", Program, Read), ("pegasus", Program, Used), ("vatsim-history", Program, Used),
        ("vpilot-drop", Program, Used), ("VPilot:PassSelcal", Program, Used), ("VATSIM", Program, Example),
        (@"..\WayPoint.VPilotPlugin\VPilot.targets", Project, Build), (@"..\WayPoint.Plugins\Vatsim\sectors.LICENSE.txt", Project, Build),
        ("startActiveSky", Page, Read), ("startVpilot", Page, Read), ("startPegasusApp", Page, Read), ("refreshPegasus", Page, Read), ("startPegasus", Page, Read),
        ("completePegasus", Page, Read), ("vamsysVatsim", Page, Read), ("vamsysOffline", Page, Read), ("simbriefVatsim", Page, Read), ("simbriefOffline", Page, Read),
        ("vamsys", Page, Read), ("simbrief", Page, Read), ("vatsim", Page, Read), ("fr24", Page, Read), ("fr24/usage", Page, Read), ("fr24-ceiling", Page, Read),
        ("offVatsim", Page, Read), ("pegasusCantTell", Page, Read), ("/api/simbrief/profiles", Page, Read), ("/api/flights/{id}/pegasus/open", Windows, Read),
        ("vAMSYS", Page, Shown), ("SimBrief", Page, Shown), ("VATSIM", Page, Shown), ("vPilot", Page, Shown),
    ];
    private const int KeptInAll = 60;

    private static readonly string[] Kinds = [".cs", ".json", ".txt", ".js", ".html", ".resx", ".props", ".targets", ".csproj"];

    /// <summary>What the build makes; for the page also its own tests, which lie beside it.</summary>
    private const string Built = "/(bin|obj)/", Tests = "/(testing|node_modules)/|[.]test[.]";

    private static IEnumerable<(string Path, string Text)> Under(string folder, string[] kinds, string without)
    {
        var root = PluginScanTests.Root();
        return Directory.EnumerateFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Path: Path.GetRelativePath(root, f).Replace('\\', '/')))
            .Where(f => !Regex.IsMatch(f.Path, without))
            .Select(f => (f.Path, kinds.Contains(Path.GetExtension(f.Path)) ? File.ReadAllText(f.Full) : ""));
    }

    private static List<(string Path, string Text)> CoreFiles() => [.. Under("src/WayPoint.Core", Kinds, Built), .. Under("src/WayPoint.App", Kinds, Built),
        .. Under("src/WayPoint.Plugins", Kinds, Built).Where(f => f.Path == Program)];
    private static List<(string Path, string Text)> PageFiles() => [.. Under("src/web/src", [".ts", ".tsx"], Tests), .. Under("src/web/tablet", [".ts", ".tsx"], Tests)];

    private delegate List<string> Check(string path, string text, IReadOnlyList<(string Name, string File, string Why)> kept);

    /// <summary>What a check said of a file. The whole text is in the key, so a file that was changed is read anew.</summary>
    private static readonly ConcurrentDictionary<(Check Check, string Path, string Text, string Kept), IReadOnlyList<string>> Answers = new();

    /// <summary>What is wrong in these files: a product's word, a kept name that is gone, one that is named twice.</summary>
    private static List<string> Wrong(IEnumerable<(string Path, string Text)> core, IEnumerable<(string Path, string Text)> page, IReadOnlyList<(string Name, string File, string Why)> kept)
    {
        IReadOnlyList<string> Answer(Check check, (string Path, string Text) file)
        {
            // Of the kept names only those of the file itself change its answer.
            var own = kept.Where(k => k.File == file.Path).ToList();
            return Answers.GetOrAdd((check, file.Path, file.Text, string.Join('\n', own.Select(k => $"{k.Name}\t{k.Why}"))), _ => check(file.Path, file.Text, own));
        }
        var inPage = page.ToList();
        List<string> wrong = [.. core.Concat(inPage.Where(f => f.Path == Page)).SelectMany(f => Answer(WrongWords, f)), .. inPage.SelectMany(f => Answer(WrongTables, f))];
        foreach (var (name, file, why) in kept.Where(k => k.File != Page && inPage.Any(f => f.Path == k.File)))
            if (Named(inPage.Single(f => f.Path == file).Text).Count(n => n.Name == name) != 1) wrong.Add($"{file}: \"{name}\" ({why}) is not there once");
        return wrong;
    }

    /// <summary>The words of one file, and its kept names that do not stand there once.</summary>
    private static List<string> WrongWords(string path, string text, IReadOnlyList<(string Name, string File, string Why)> kept)
    {
        var wrong = new List<string>();
        if (Words.IsMatch(path)) wrong.Add($"{path}: the name of the file");
        var rest = text;
        foreach (var (name, _, why) in kept)
        {
            var times = Regex.Matches(rest, $"(?<quote>[\"']){Regex.Escape(name)}\\k<quote>");
            if (times.Count != 1)
            {
                wrong.Add($"{path}: \"{name}\" ({why}) stands there {times.Count} times, not once");
                if (times.Count > 1) rest = rest.Replace(times[0].Value, "");
            }
            else if (!InComment(rest, times[0].Index)) rest = rest.Remove(times[0].Index, times[0].Length);
        }
        wrong.AddRange(rest.Split('\n').SelectMany((line, i) => Words.Matches(line).Select(m => $"{path}:{i + 1}: {m.Value}")));
        return wrong;
    }

    /// <summary>The names in the tables of one file of the page that are not kept.</summary>
    private static List<string> WrongTables(string path, string text, IReadOnlyList<(string Name, string File, string Why)> kept) =>
        [.. Named(text).Where(n => kept.All(k => k.Name != n.Name)).Select(n => $"{path}:{n.Line}: {n.Name}, in the table {n.Table}")];

    private static bool InComment(string text, int at)
    {
        var before = text[(text.LastIndexOf('\n', Math.Max(at - 1, 0)) + 1)..at];
        return before.Contains("//") || before.Contains("/*") || before.TrimStart().StartsWith('*');
    }

    /// <summary>The names with a product's word in the tables of one file of the page: the constants that hold a list or a map.</summary>
    private static List<(string Name, int Line, string Table)> Named(string text)
    {
        var found = new List<(string, int, string)>();
        var starts = Regex.Matches(text, @"\b(?:const|let)\s+(\w+)(?:[^;\n]*?|\s*:(?:[^=;{]|\{[^{}=]*\})*?)=\s*(?:(?:new\s+)?[\w.]+(?:<[^\n]*?>)?\()?(?=[\[{])");
        void Add(string name, int at, string table) => found.Add((name, text.AsSpan(0, at).Count('\n') + 1, table));
        foreach (Match start in starts)
        {
            var table = start.Groups[1].Value;
            if (Words.IsMatch(table)) Add(table, start.Index, table);
            var depth = 0;
            var last = '=';   // The last sign before this one that is no space and no comment.
            for (var i = start.Index + start.Length; i < text.Length; i++)
            {
                var c = text[i];
                if (c is '[' or '{' or '(') { depth++; last = c; }
                else if (c is ']' or '}' or ')') { if (--depth <= 0) break; last = c; }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') i = Math.Max(i, text.IndexOf('\n', i) is var end and >= 0 ? end : text.Length);
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*') i = text.IndexOf("*/", i, StringComparison.Ordinal) is var close and >= 0 ? close + 1 : text.Length;
                else if (c is '\'' or '"' or '`' && Quoted(text, i) is { } said)
                {
                    if (Words.IsMatch(said) && (!said.Any(char.IsWhiteSpace) || !Words.Replace(said, "").Any(char.IsLetterOrDigit))) Add(said, i, table);
                    i += said.Length + 1;
                    last = c;
                }
                else if (char.IsLetterOrDigit(c) || c == '_')
                {
                    var word = Regex.Match(text[i..Math.Min(text.Length, i + 80)], @"^\w+").Value;
                    // A key: the name before a colon, not after a question mark, whose colon is the other answer.
                    if (Words.IsMatch(word) && Regex.IsMatch(text[(i + word.Length)..Math.Min(text.Length, i + word.Length + 3)], @"^\??\s?:(?!:)")
                        && (last is '{' or ',')) Add(word, i, table);
                    i += word.Length - 1;
                    last = c;
                }
                else if (!char.IsWhiteSpace(c)) last = c;
            }
        }
        return found.Distinct().ToList();
    }

    /// <summary>The text in quotes that starts here. Null when it does not end on its line: an apostrophe in a sentence.</summary>
    private static string? Quoted(string text, int from)
    {
        for (var i = from + 1; i < text.Length && (text[from] == '`' || text[i] != '\n'); i++)
            if (text[i] == '\\') i++;
            else if (text[i] == text[from]) return text[(from + 1)..i];
        return null;
    }

    [Fact]
    public void Nothing_of_the_core_the_app_or_the_pages_tables_names_a_product()
    {
        var (core, page) = (CoreFiles(), PageFiles());
        Assert.True(core.Count > 350 && page.Count > 100, $"{core.Count} and {page.Count} files were found");
        var wrong = Wrong(core, page, Kept);
        Assert.True(wrong.Count == 0, $"A product's name belongs to its plugin, or go by the role. The table of kept names does not grow:\n{string.Join('\n', wrong)}");
    }

    /// <summary>K24b, risk 6: the invented services are in no file of the product at all, those of the plugins and the screens' sentences among them.</summary>
    [Fact]
    public void No_source_of_the_product_names_an_invented_service()
    {
        // The page's own tests lie beside it and are no part of it: they may use the names.
        var source = Path.Combine(PluginScanTests.Root(), "src");
        var files = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(Path.GetRelativePath(source, f), @"(^|[\\/])(bin|obj|node_modules|dist)[\\/]|\.test\.tsx?$")).ToList();
        Assert.Contains(files, f => f.EndsWith("Scenarios.cs"));
        Assert.Contains(files, f => f.EndsWith("App.tsx"));
        Assert.Empty(files.Where(f => Invented.IsMatch(Path.GetFileName(f)) || ExampleShapeTests.Holds(f)).Select(f => Path.GetRelativePath(source, f)));
    }

    /// <summary>What a change would have to look like to get past the check, on the real files: each is found.</summary>
    [Theory]
    [InlineData("a comment of the core", "src/WayPoint.Core/Example.cs", "// as Active Sky does", ":1: Active Sky")]
    [InlineData("a file name", "src/WayPoint.App/PegasusFile.cs", "", "the name of the file")]
    [InlineData("a page beside the core", "src/WayPoint.Core/testing/example.test.html", "<p>GSX</p>", ":1: GSX")]
    [InlineData("a name in the project file", Project, "<!-- vPilot -->", ": vPilot")]
    [InlineData("a new name in the file of the program's names", Program, "const string A = \"fr24-new\";", ": fr24")]
    [InlineData("an invented service", "src/WayPoint.Core/Example.cs", "if (id == \"examplenet\")", ":1: examplenet")]
    [InlineData("a kept name in another file", "src/WayPoint.Core/Example.cs", "var a = \"offVatsim\";", ":1: Vatsim")]
    [InlineData("a kept name twice", Core, "\"vatsim\"", "stands there 2 times")]
    [InlineData("a kept name in a comment", Core, "// \"IVAO\"", ": IVAO")]
    [InlineData("a key of a page's table", "src/web/src/example.ts", "const icons: Record<string, string> = {\n  a: 'x', // the pilot's\n  gsx: 'truck',\n};", ":3: gsx, in the table icons")]
    [InlineData("a table whose type goes over lines", "src/web/src/example.ts", "const rows: {\n  id: string;\n  a?: number;\n}[] = [\n  { id: 'gsx' },\n];", ":5: gsx, in the table rows")]
    [InlineData("a name in a page's table", "src/web/src/example.ts", "export const called = new Map([['a', 'Active Sky']]);", "Active Sky, in the table called")]
    [InlineData("a key in quotes of a page's table", "src/web/tablet/example.ts", "const helps = {\n  'fr24-ceiling': 1 };", ":2: fr24-ceiling, in the table helps")]
    [InlineData("the name of a page's table", "src/web/src/example.ts", "const gsxHelp = ['a'];", "gsxHelp, in the table gsxHelp")]
    public void A_new_name_is_found(string what, string path, string added, string said)
    {
        var (core, page) = (CoreFiles(), PageFiles());
        var files = path.StartsWith("src/web/", StringComparison.Ordinal) ? page : core;
        var at = files.FindIndex(f => f.Path == path);
        if (at < 0) files.Add((path, added));
        else files[at] = (path, files[at].Text + "\n" + added);
        var wrong = Assert.Single(Wrong(core, page, Kept));
        Assert.True(wrong.StartsWith(path, StringComparison.Ordinal) && wrong.Contains(said), $"{what}: {wrong}");
    }

    [Fact]
    public void A_sentence_of_a_screen_and_the_roles_are_no_names()
    {
        var page = new[] { ("src/web/src/example.ts", "const tips = { network: 'Connect VATSIM to fly online', planner: ok ? 'a' : pegasus };\nconst a = 'vatsim';") };
        Assert.Empty(Wrong([("src/WayPoint.Core/Example.cs", "the airline, the flying network and the plan source")], page, []));
    }

    [Fact]
    public void A_kept_name_that_is_gone_or_new_is_found()
    {
        var (core, page) = (CoreFiles(), PageFiles());
        Assert.Contains("stands there 0 times", Assert.Single(Wrong(core, page, [.. Kept, ("ivao", Core, Saved)])));
        Assert.Contains("is not there once", Assert.Single(Wrong(core, page, [.. Kept, ("/api/ivao", Windows, Read)])));
        Assert.All(Kept, k => Assert.NotEmpty(Wrong(core, page, Kept.Except([k]).ToList())));
    }

    [Fact]
    public void The_table_of_kept_names_is_closed()
    {
        Assert.Equal(KeptInAll, Kept.Length);
        Assert.Equal(Kept.Length, Kept.Select(k => (k.Name, k.File)).Distinct().Count());
        Assert.All(Kept, k =>
        {
            Assert.Contains(k.File, new[] { Core, Options, Page, Windows, Program, Project });
            Assert.Contains(k.Why, new[] { Saved, Read, Used, Address, Shown, Fact, Example, Build });
            Assert.Matches(@"^[\w/\\:.{}-]+$", k.Name);
            Assert.Matches(Words, k.Name);
        });
    }

    [Fact]
    public void Every_built_in_plugin_has_its_name_in_the_words()
    {
        // One goes by what it reads and one is a type of many makers: no product's name.
        var without = WayPoint.Plugins.BuiltIn.All.Select(p => p().Manifest).Where(m => !Words.IsMatch(m.Name) && !Words.IsMatch(m.Id)).Select(m => m.Id);
        Assert.Equal(["forecast", "a320-family"], without);
    }
}
