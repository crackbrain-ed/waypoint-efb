using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Apps;

public sealed record FoundApp(string Id, string Name, string Path, KnownApp? Known);

/// <param name="SimStarted">The programs the sim starts by itself: the entries of exe.xml that are not disabled.</param>
public sealed record ScanResult(IReadOnlyList<FoundApp> Found, bool SimListReadable, IReadOnlyList<string> SimStarted)
{
    public static ScanResult Empty { get; } = new([], true, []);
}

/// <summary>The raw facts of one look, read before they are joined.</summary>
public sealed record AppFacts(IReadOnlyList<AppShortcut> Shortcuts, IReadOnlyList<AppRecord> Installed, SimStarts SimList);

/// <summary>Turns the facts of a PC into the apps on it. No file is opened here.</summary>
public static partial class AppScan
{
    [GeneratedRegex(@",\s*-?[0-9]+\z")]
    private static partial Regex IconIndex();

    [GeneratedRegex(@"\s+[vV]?[0-9]+(\.[0-9]+)*\s*\z")]
    private static partial Regex Version();

    [GeneratedRegex(@"--processStart[\s=]+""?([^""\\/]+?\.exe)""?(\s|\z)", RegexOptions.IgnoreCase)]
    private static partial Regex ProcessStart();

    /// <summary>Reads the sources. An exe.xml that can't be read says so and gives no entries.</summary>
    public static AppFacts Read(IAppSources sources)
    {
        SimStarts simList;
        try { simList = SimStartList.Parse(sources.SimStartList()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { simList = new(false, []); }
        return new(sources.Shortcuts(), sources.Installed(), simList);
    }

    public static ScanResult Join(AppFacts facts, KnownApps known, IAppSources sources, OwnRules own)
    {
        List<(string Path, List<string> Names)> candidates = [];
        var byPath = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        void Take(string? path, string? name, string? shortcut = null)
        {
            if (path is null || !Takes(path, sources)) return;
            var file = OwnRules.FileName(path);
            if (file.StartsWith("unins", StringComparison.OrdinalIgnoreCase)
                || file.StartsWith("uninstall", StringComparison.OrdinalIgnoreCase)
                || shortcut?.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase) == true
                || own.Covers(path)) return;
            if (!byPath.TryGetValue(path, out var names))
            {
                byPath[path] = names = [];
                candidates.Add((path, names));
            }
            if (!string.IsNullOrWhiteSpace(name)) names.Add(name.Trim());
        }

        foreach (var s in facts.Shortcuts) Take(Target(s, sources), s.Name, s.Name);
        foreach (var r in facts.Installed)
        {
            var exe = r.DisplayName is { } display ? known.Apps.FirstOrDefault(a => a.Exe is not null && Named(a, display))?.Exe : null;
            var folder = r.InstallLocation?.Trim().Trim('"').TrimEnd('\\');
            var path = exe is not null && folder is { Length: > 0 } && sources.Exists($@"{folder}\{exe}")
                ? $@"{folder}\{exe}"
                : r.DisplayIcon is { } icon ? IconIndex().Replace(icon.Trim(), "").Trim().Trim('"') : null;
            Take(path, r.DisplayName);
        }
        foreach (var e in facts.SimList.Entries) Take(e.Path, e.Name);

        List<FoundApp> found = [];
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in known.Apps.Where(a => a.Tool is null))
        {
            var matches = candidates.Where(c => !used.Contains(c.Path) && c.Names.Any(n => Named(app, n))).ToList();
            if (matches.Count == 0) continue;
            found.Add(new(app.Id, app.Name, matches[0].Path, app));
            // A second place for the same app is not another app.
            foreach (var match in matches) used.Add(match.Path);
        }
        // A known tool's name elsewhere is the tool's too: it is never offered as an app of its own.
        foreach (var (path, names) in candidates.Where(c => !used.Contains(c.Path)))
        {
            if (names.Any(n => known.Apps.Any(a => a.Tool is not null && Named(a, n)))) continue;
            found.Add(new(IdOf(path), names.FirstOrDefault() ?? OwnRules.FileName(path)[..^4], path, null));
        }
        return new(found, facts.SimList.Readable, facts.SimList.Entries.Where(e => !e.Disabled).Select(e => e.Path).ToList());
    }

    /// <summary>A full path on a drive letter to a program that is there, outside the Windows folder.</summary>
    public static bool Takes(string path, IAppSources sources) =>
        path.Length >= 8 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/'
        && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && !path.Replace('/', '\\').StartsWith(sources.WindowsFolder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)
        && sources.Exists(path);

    public static string IdOf(string path) =>
        "x-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..16];

    /// <summary>The whole name, without case and without a version number after it. Never "starts with".</summary>
    internal static bool Named(KnownApp app, string name)
    {
        var bare = Version().Replace(name.Trim(), "");
        return app.Names.Any(n => n.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)
            || n.Equals(bare, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The program a shortcut opens, or null for one that passes arguments, since none of its own are ever passed on. The one
    /// exception is an updater told which program to start: the newest copy beside it is the program.
    /// </summary>
    private static string? Target(AppShortcut shortcut, IAppSources sources)
    {
        if (string.IsNullOrWhiteSpace(shortcut.Arguments)) return shortcut.Target;
        if (!OwnRules.FileName(shortcut.Target).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)
            || ProcessStart().Match(shortcut.Arguments) is not { Success: true } match) return null;
        var folder = shortcut.Target[..shortcut.Target.LastIndexOf('\\')];
        return sources.Folders(folder)
            .Select(f => (Folder: f, Version: System.Version.TryParse(
                OwnRules.FileName(f).StartsWith("app-", StringComparison.OrdinalIgnoreCase) ? OwnRules.FileName(f)[4..] : "", out var v) ? v : null))
            .Where(f => f.Version is not null && sources.Exists($@"{f.Folder}\{match.Groups[1].Value}"))
            .OrderByDescending(f => f.Version)
            .Select(f => $@"{f.Folder}\{match.Groups[1].Value}")
            .FirstOrDefault();
    }
}
