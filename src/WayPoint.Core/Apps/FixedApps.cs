using System.Security.Cryptography;
using System.Text;
using WayPoint.Core.Closing;

namespace WayPoint.Core.Apps;

/// <summary>
/// Stands in for every Windows part of the pilot's apps, for the replay and the tests: invented programs held in
/// memory. A started one then runs, a closed one is gone. Nothing real is looked at.
/// </summary>
public sealed class FixedApps : IAppSources, IAppFiles, IAppWatch, IAppStarter, IAppCloser, IAppPicker, IAppVersions
{
    private readonly object _lock = new();
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AppRun> _running = new(StringComparer.OrdinalIgnoreCase);
    private int _processes = 1000;

    /// <param name="known">Those of them that are marked as examples are on this PC, and one that nobody knows.</param>
    public FixedApps(KnownApps known)
    {
        foreach (var name in known.Apps.Where(a => a.Example).Select(a => a.Name))
        {
            var path = PathOf(name);
            _files[path] = name;
            Listed.Add(new(name, path, ""));
        }
        var extra = @"C:\ExampleApps\Example Tool\ExampleTool.exe";
        _files[extra] = "Example Tool";
        Listed.Add(new("Example Tool", extra, ""));
    }

    private static string PathOf(string name) => $@"C:\ExampleApps\{name}\{name.Replace(" ", "")}.exe";

    /// <summary>Gives the invented programs a version.</summary>
    /// <param name="tool">Where the program of a plugin is.</param>
    /// <param name="version">By the app's id; null for one that says nothing.</param>
    public void Say(KnownApps known, Func<string, string?> tool, Func<string, string?> version)
    {
        foreach (var app in known.Apps)
            if (version(app.Id) is { } text && (app.Tool is { } its ? tool(its) : PathOf(app.Name)) is { } path) Versions[path] = text;
    }

    public List<AppShortcut> Listed { get; } = [];
    public List<AppRecord> Records { get; } = [];
    /// <summary>What a program says of its version, by its path. One without an entry says nothing.</summary>
    public Dictionary<string, string> Versions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? SimList { get; set; }
    public bool SimListUnreadable { get; set; }
    /// <summary>What the file window answers.</summary>
    public string? Picked { get; set; }
    /// <summary>The answer of the next starts, and whether a running state can be told.</summary>
    public AppStartResult Answer { get; set; } = AppStartResult.Started;
    public bool CantTell { get; set; }
    public bool KeepsOpen { get; set; }
    /// <summary>Called before a program's file is looked at: a test may step in there.</summary>
    public Action BeforeOpen { get; set; } = () => { };
    /// <summary>The programs that run as administrator, by their path.</summary>
    public HashSet<string> Administrators { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Started { get; } = [];
    /// <summary>Those of them that were to leave the front to the sim.</summary>
    public List<string> Behind { get; } = [];
    /// <summary>The start options each of them got.</summary>
    public List<string> Options { get; } = [];
    public List<AppRun> Asked { get; } = [];

    /// <summary>Puts an invented program on the PC, or changes its file.</summary>
    public void Put(string path, string content)
    {
        lock (_lock) _files[path] = content;
    }

    public void Remove(string path)
    {
        lock (_lock) _files.Remove(path);
    }

    /// <summary>The pilot starts it: a run wayPoint did not start.</summary>
    /// <param name="number">Windows gives the number of a program that ended to another one.</param>
    public AppRun Run(string path, int? number = null)
    {
        lock (_lock) return _running[path] = new(number ?? _processes + 1, ++_processes, path);
    }

    public void End(string path)
    {
        lock (_lock) _running.Remove(path);
    }

    public string WindowsFolder => @"C:\Windows";
    public IReadOnlyList<AppShortcut> Shortcuts() => Listed.ToList();
    public IReadOnlyList<AppRecord> Installed() => Records.ToList();
    public string? SimStartList() => SimListUnreadable ? throw new IOException("unreadable") : SimList;

    public IReadOnlyList<AppProcess> RunningNow()
    {
        lock (_lock)
            return _running.Keys.Select(p => new AppProcess(_files.GetValueOrDefault(p) ?? OwnRules.FileName(p), p)).ToList();
    }

    public bool Exists(string path)
    {
        lock (_lock) return _files.ContainsKey(path);
    }

    public IReadOnlyList<string> Folders(string folder)
    {
        lock (_lock)
            return _files.Keys.Where(p => p.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase))
                .Select(p => p.IndexOf('\\', folder.Length + 1) is var end && end > 0 ? p[..end] : null)
                .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private sealed record Held(string Sha256) : IAppFile
    {
        public void Dispose() { }
    }

    public IAppFile? Open(string path)
    {
        BeforeOpen();
        lock (_lock)
            return _files.TryGetValue(path, out var content)
                ? new Held(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))) : null;
    }

    public bool AsAdministrator(string path) => Administrators.Contains(path);

    public IReadOnlyDictionary<string, bool?> Running(IReadOnlyList<string> paths)
    {
        lock (_lock)
            return paths.Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(p => p, p => CantTell ? (bool?)null : _running.ContainsKey(p), StringComparer.OrdinalIgnoreCase);
    }

    public bool? Alive(AppRun run)
    {
        lock (_lock) return CantTell ? null : _running.GetValueOrDefault(run.Path) == run;
    }

    public Task<AppStarted> StartBehindAsync(string path, string options, CancellationToken ct)
    {
        lock (_lock) Behind.Add(path);
        return StartAsync(path, options, ct);
    }

    public Task<AppStarted> StartAsync(string path, string options, CancellationToken ct)
    {
        lock (_lock)
        {
            Started.Add(path);
            Options.Add(options);
        }
        return Task.FromResult(Answer == AppStartResult.Started ? new AppStarted(Answer, Run(path)) : new AppStarted(Answer));
    }

    public Task<ToolClosed> CloseAsync(AppRun run, CancellationToken ct)
    {
        lock (_lock)
        {
            Asked.Add(run);
            if (_running.GetValueOrDefault(run.Path) != run) return Task.FromResult(new ToolClosed(CloseResult.NotRunning));
            if (KeepsOpen) return Task.FromResult(new ToolClosed(CloseResult.LeftOpen, LeftOpen.StillOpen));
            _running.Remove(run.Path);
            return Task.FromResult(new ToolClosed(CloseResult.Closed));
        }
    }

    /// <summary>The program stands for whatever file the version is in.</summary>
    public AppVersionFile? Find(AppVersionWay? way, string program)
    {
        lock (_lock) return _files.TryGetValue(program, out var content) ? new(program, content.Length, default) : Versions.ContainsKey(program) ? new(program, 0, default) : null;
    }

    public string? Read(AppVersionWay? way, AppVersionFile file) => Versions.GetValueOrDefault(file.Path);

    public Task<string?> PickAsync() => Task.FromResult(Picked);
}
