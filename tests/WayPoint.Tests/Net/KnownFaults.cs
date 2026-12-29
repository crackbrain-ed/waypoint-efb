using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WayPoint.Tests.Net;

/// <param name="Rule">With its part, "6b".</param>
/// <param name="At">The place, as the broken rule names it.</param>
/// <param name="Sentence">A part of what the broken rule says that is the same every time: without its times and numbers.</param>
/// <param name="Mend">What takes it away.</param>
/// <param name="Since">The day it was found, "2026-12-28".</param>
/// <param name="Says">What goes wrong for the pilot.</param>
/// <param name="Runs">How many times each run shows it.</param>
internal sealed record KnownFault(string Rule, string At, string Sentence, string Mend, string Since, string Says, IReadOnlyDictionary<string, int> Runs)
{
    public override string ToString() => $"{Rule}, {At}: {Says}. {Mend}";
}

/// <param name="Known">The faults that showed as they are listed.</param>
/// <param name="Wrong">What makes the run red.</param>
internal sealed record Verdict(IReadOnlyList<KnownFault> Known, IReadOnlyList<string> Wrong);

/// <param name="Runs">Each with its second forms, "run-gate"; "*" for all.</param>
/// <param name="Mend">The pattern that the mend of such an entry must have.</param>
/// <param name="Says">What an entry without it lacks.</param>
internal sealed record Guard(IReadOnlyList<string> Runs, string Mend, string Says)
{
    public bool Holds(KnownFault f) => !Runs.Any(r => r == "*" || f.Runs.Keys.Any(run => run == r || run.StartsWith(r + "-", StringComparison.Ordinal))) || Regex.IsMatch(f.Mend, Mend);
}

/// <summary>A break a run is expected to show, from a folder the run is given. An entry stands for one fault, and names each run that shows it and how often: no more and no fewer.</summary>
internal static partial class KnownFaults
{
    public const string Variable = "WAYPOINT_NET_EXTRA", File = "known-faults.json", GuardFile = "guard.json";

    /// <summary>The folder with the list and its guard; null where none is named, and then every break is red.</summary>
    public static string? Folder => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } folder ? folder : null;

    /// <summary>A folder that is named and lacks one of the two files is refused.</summary>
    /// <param name="runs">Every run there is.</param>
    public static IReadOnlyList<KnownFault> From(string? folder, IReadOnlyCollection<string> runs) =>
        folder is null ? [] : Inside(folder) ? throw new InvalidDataException($"{folder} lies in the repository, and the list belongs outside it") : Read(System.IO.File.ReadAllText(Path.Combine(folder, File)), System.IO.File.ReadAllText(Path.Combine(folder, GuardFile)), runs);

    private static bool Inside(string folder) => Path.GetFullPath(folder + Path.DirectorySeparatorChar).StartsWith(BuildOutputTests.Root().TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<KnownFault> Read(string text, string guard, IReadOnlyCollection<string> runs)
    {
        var (all, guards) = (List<KnownFault>(text, File), List<Guard>(guard, GuardFile));
        if (guards.Count == 0 || guards.Any(g => g.Runs.Count == 0 || g.Mend.Length == 0)) throw new InvalidDataException($"{GuardFile}: it guards nothing");
        var wrong = all.SelectMany(f => Wrong(f, runs).Concat(guards.Where(g => !g.Holds(f)).Select(g => $"not one that {g.Says}")).Select(w => $"{f.Rule}, {f.At}: {w}"))
            .Concat(all.GroupBy(f => (f.Rule, f.At, f.Sentence, f.Mend, f.Says)).Where(g => g.Count() > 1).Select(g => $"{g.First()} stands there twice")).ToList();
        return wrong.Count == 0 ? all : throw new InvalidDataException($"{File}:\n{string.Join("\n", wrong)}");
    }

    private static List<T> List<T>(string text, string file)
    {
        try { return JsonSerializer.Deserialize<List<T>>(text, StateTable.Json) ?? throw new InvalidDataException($"{file}: it holds no list"); }
        catch (JsonException e) { throw new InvalidDataException($"{file}: {e.Message}", e); }
    }

    private static IEnumerable<string> Wrong(KnownFault f, IReadOnlyCollection<string> runs)
    {
        if (f.Runs.Count == 0) yield return "names no run";
        foreach (var (run, times) in f.Runs)
        {
            if (!runs.Contains(run)) yield return $"there is no such run as {run}";
            if (times < 1) yield return $"{run} shows it {times} times";
        }
        if (!Part().IsMatch(f.Rule)) yield return "names no part of a rule";
        if (string.IsNullOrWhiteSpace(f.At) || string.IsNullOrWhiteSpace(f.Sentence) || string.IsNullOrWhiteSpace(f.Says)) yield return "does not say where, or what goes wrong";
        if (string.IsNullOrWhiteSpace(f.Mend)) yield return "names no mend";
        if (!DateOnly.TryParseExact(f.Since, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) yield return "has no day it was found";
    }

    public static Verdict Judge(string run, IEnumerable<Break> breaks, IReadOnlyList<KnownFault> all)
    {
        // The one that says the most is taken first.
        var named = all.Where(f => f.Runs.ContainsKey(run)).OrderByDescending(f => f.Sentence.Length).ToList();
        var left = named.ToDictionary(f => f, f => f.Runs[run], ReferenceEqualityComparer.Instance);
        var (known, wrong) = (new List<KnownFault>(), new List<string>());
        foreach (var b in breaks)
            if (named.FirstOrDefault(f => left[f] > 0 && (f.Rule, f.At) == (b.Rule, b.At) && b.Says.Contains(f.Sentence, StringComparison.Ordinal)) is { } fault)
            {
                left[fault]--;
                known.Add(fault);
            }
            else wrong.Add(b.ToString());
        wrong.AddRange(named.Where(f => left[f] == f.Runs[run]).Select(f => $"run {run} no longer shows it: take it out of the entry ({f.Rule}, {f.At})"));
        wrong.AddRange(named.Where(f => left[f] > 0 && left[f] < f.Runs[run]).Select(f => $"run {run} shows it {f.Runs[run] - left[f]} times, and the entry says {f.Runs[run]} ({f.Rule}, {f.At})"));
        return new(known, wrong);
    }

    [GeneratedRegex(@"^([1-9]|1[01])[a-e]$|^9[fg]$")]
    private static partial Regex Part();
}
