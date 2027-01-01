using System.Text.Json.Serialization;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;

namespace WayPoint.App;

/// <summary>The Windows parts of the pilot's apps, or their stand-ins.</summary>
/// <param name="Versions">Where the installed versions are read.</param>
/// <param name="Programs">Whether the sim and the five tools run.</param>
/// <param name="Clock">Real time, never the replay's: the waits are the pilot's.</param>
public sealed record AppsParts(
    IAppSources Sources, IAppFiles Files, IAppWatch Watch, IAppStarter Starter, IAppCloser Closer, IAppPicker Picker, IAppVersions Versions,
    IProgramWatch Programs, TimeProvider Clock);

/// <param name="State">missing, startedBySim, running, notRunning or cantTell.</param>
/// <param name="Moment">withWayPoint, beforeSim or simRuns: with wayPoint, or its side of MSFS in a flight.</param>
/// <param name="Options">The start options, empty for none. Only for an app the pilot added, and only on the PC.</param>
public sealed record AppRowView(string Id, string Name, bool Tool, bool On, AppMoment Moment, bool Close, string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Options = null)
{
    /// <summary>It runs, and is seen to run as administrator. Left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Administrator { get; init; }

    /// <summary>The project on GitHub, empty for none. Only for an app the pilot added, and only on the PC.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Project { get; init; }

    /// <summary>The versions of that project can't be compared with the program's. Only on the PC.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unmatched { get; init; }

    /// <summary>The installed version as it is shown. Left out when it could not be read, or was not looked at yet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Version { get; init; }

    /// <summary>Left out while nothing is said: before the first look, while a flight is open and with the switch off.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AppVerdict? Verdict { get; init; }

    /// <summary>The newest version, only with newer and leftOut.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Newest { get; init; }

    /// <summary>wayPoint can compare this app's version, and has looked for it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Listed { get; init; }

    /// <summary>Its installed version could not be read or is none wayPoint knows, so nothing can be told. Never for an app that can't be compared at all.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unread { get; init; }

    /// <summary>What the app does by itself about a newer version, only where its maker says so.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public AppSaysItself SaysItself { get; init; }

    /// <summary>The maker's page, from wayPoint's own table and only on the PC.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Uri? Page { get; init; }
}

public sealed record AppGroupView(string Id, string Title, IReadOnlyList<AppRowView> Apps);

/// <param name="CanChange">False away from the PC.</param>
public sealed record AppsView(bool Scanned, bool CanChange, bool SimListReadable, IReadOnlyList<AppGroupView> Groups);

public sealed record AppChoice(string Id, string Name);

public sealed record AppChoices(IReadOnlyList<AppChoice> Apps);

public sealed record AppChange(bool? On, AppMoment? Moment, bool? Close, string? Options = null);

public enum AppResult { Ok, UnknownApp, OwnRules, NotAProgram, FileUnreadable, DialogOpen, NoDialog, SetupChanged, Unavailable, NoOptions, BadOptions, NoProject, BadProject, TooManyProjects }

/// <summary>
/// The pilot's apps beside the session: the scan, the lists and the writes. The page names an app by an id this gave
/// out, never by a path.
/// </summary>
public sealed class AppsService(AppsParts parts, SetupService setup, IProgramDetector detector, Action<string>? log = null) : IInstalledApps
{
    private const string Own = "own";
    private readonly KnownApps _known = detector.Programs.Known;
    private readonly object _gate = new();
    private Task? _scanning;
    private volatile ScanResult? _scan;
    /// <summary>A page or a missing app asked for a scan. The one made in the background is not the pilot's first look.</summary>
    private volatile bool _asked;
    private volatile IReadOnlyList<AppRecord> _records = [];
    private IReadOnlyDictionary<string, (string Name, string Path)> _listed = new Dictionary<string, (string, string)>();
    private (string Id, string Name, string Path)? _browsed;
    private int _browsing;

    public AppsParts Parts => parts;

    /// <summary>What there is to say of versions; null where nothing reads them.</summary>
    public AppUpdatesService? Updates { get; set; }

    /// <summary>The name of an app as its row has it; null for one that is neither known nor the pilot's.</summary>
    internal string? NameOf(string id) => _known.Find(id)?.Name ?? Stored.FirstOrDefault(a => a.Id == id)?.Name;

    public ScanResult? LastScan => _scan;

    bool IInstalledApps.Scanned => _scan is not null;

    public IReadOnlyList<AppRecord> Records => _records;

    public event Action? Looked;

    public IReadOnlyList<PilotApp> Stored => setup.Settings.Apps ?? [];

    internal OwnRules Rules() => new(detector.Programs, detector.Programs.All.Select(detector.Executable));

    /// <summary>Joins a scan under way.</summary>
    public Task ScanAsync()
    {
        _asked = true;
        return Scanning();
    }

    Task IInstalledApps.ScanAsync() => Scanning();

    private Task Scanning()
    {
        lock (_gate)
        {
            if (_scanning is { IsCompleted: false } running) return running;
            return _scanning = Task.Run(Scan);
        }
    }

    private void Scan()
    {
        try
        {
            var facts = AppScan.Read(parts.Sources);
            _records = facts.Installed;
            _scan = AppScan.Join(facts, _known, parts.Sources, Rules());
        }
        // A part that can't be read never fails the page.
        catch (Exception e) { log?.Invoke($"Looking for apps failed: {e.GetType().Name}"); _scan ??= ScanResult.Empty with { SimListReadable = false }; }
        Looked?.Invoke();
    }

    public bool IsThere(string program) => parts.Sources.Exists(program);

    /// <summary>The apps that can have a row, each with the path its row goes by.</summary>
    public IReadOnlyList<AppPlace> Places()
    {
        var stored = Stored;
        return
        [
            .. stored.Select(a => new AppPlace(a.Id, a.Path, _known.Find(a.Id))),
            .. (_scan?.Found ?? []).Where(f => f.Known is not null && !stored.Any(a => a.Id == f.Id || SamePath(a.Path, f.Path))).Select(f => new AppPlace(f.Id, f.Path, f.Known)),
            .. _known.Apps.Select(a => a.Tool is { } tool && detector.Executable(tool) is { } path ? new AppPlace(a.Id, path, a) : null).OfType<AppPlace>(),
        ];
    }

    public AppsView View(bool onThisPc)
    {
        var scan = _scan;
        var stored = Stored;
        var found = setup.Found;
        var toolPaths = detector.Programs.All.ToDictionary(t => t, detector.Executable);
        // Only what gets a row: each path is one look through the process list.
        var rows = stored.Select(a => a.Path).Concat(scan?.Found.Where(f => f.Known is not null).Select(f => f.Path) ?? []).ToList();
        var running = parts.Watch.Running(rows);
        var tools = parts.Programs.Running(_known.Apps.Where(a => a.Tool is not null).Select(a => a.Tool!));
        var bySim = scan?.SimStarted ?? [];

        string State(bool? runs, bool startedBySim) => startedBySim ? "startedBySim" : runs switch
        {
            true => "running", false => "notRunning", _ => "cantTell",
        };

        AppRowView? Row(KnownApp app)
        {
            if (app.Tool is { } tool)
            {
                if (!found.GetValueOrDefault(tool)) return null;
                var name = detector.Programs.ProcessName(tool) + ".exe";
                var sim = bySim.Any(p => System.IO.Path.GetFileName(p).Equals(name, StringComparison.OrdinalIgnoreCase)
                    || (toolPaths.GetValueOrDefault(tool) is { } own && SameFolderOrBelow(own, p)));
                return new(app.Id, app.Name, true, false, app.Moment, false, State(tools.GetValueOrDefault(tool), sim))
                {
                    Administrator = tools.GetValueOrDefault(tool) == true && toolPaths.GetValueOrDefault(tool) is { } at && parts.Watch.AsAdministrator(at),
                };
            }
            var kept = stored.FirstOrDefault(a => a.Id == app.Id);
            var here = scan?.Found.FirstOrDefault(f => f.Id == app.Id);
            // Added by hand before wayPoint knew it: that row is the one it has.
            if (kept is null && here is not null && stored.Any(a => SamePath(a.Path, here.Path))) return null;
            return kept is null && here is null ? null : Of(app.Id, app.Name, kept, kept?.Path ?? here!.Path);
        }

        AppMoment MomentOf(string id, PilotApp? kept) =>
            (kept?.Moment ?? _known.Find(id)?.Moment) == AppMoment.WithWayPoint ? AppMoment.WithWayPoint
            : (kept is null ? detector.Programs.Order.SuggestedAfter(id) : detector.Programs.Order.After(setup.Settings, id)) ? AppMoment.SimRuns : AppMoment.BeforeSim;

        AppRowView Of(string id, string name, PilotApp? kept, string path) => new(
            id, name, false, kept?.On == true, MomentOf(id, kept), kept?.Close == true,
            !parts.Sources.Exists(path) ? "missing"
                : State(running.GetValueOrDefault(path), bySim.Any(p => SamePath(p, path))))
        {
            Administrator = running.GetValueOrDefault(path) == true && parts.Watch.AsAdministrator(path),
        };

        AppRowView Versioned(AppRowView row) => Updates?.Of(row.Id) is not { } said ? row : row with
        {
            Version = said.Version, Verdict = said.Verdict, Newest = said.Newest, Listed = said.Way is not null, Unread = said.Unread, SaysItself = said.Way?.SaysItself ?? AppSaysItself.None,
            Page = onThisPc ? said.Way?.Page : null,
        };

        var groups = _known.Groups.Select(g => new AppGroupView(g.Id, g.Title,
            _known.Apps.Where(a => a.Group == g.Id).Select(Row).OfType<AppRowView>().ToList())).ToList();
        groups.Add(new(Own, "Added by you",
            stored.Where(a => _known.Find(a.Id) is null).Select(a => Of(a.Id, a.Name, a, a.Path) with
            {
                Options = onThisPc ? a.Options : null, Project = onThisPc ? AppProject.Of(a, _known)?.Text ?? "" : null, Unmatched = onThisPc && Updates?.Unmatched(a.Id) == true,
            }).ToList()));
        return new(_asked && scan is not null, onThisPc, scan?.SimListReadable ?? true, groups.Where(g => g.Apps.Count > 0).Select(g => g with { Apps = g.Apps.Select(Versioned).ToList() }).ToList());
    }

    internal static bool SamePath(string one, string other) =>
        one.Replace('/', '\\').Equals(other.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);

    private static bool SameFolderOrBelow(string program, string path)
    {
        var folder = program[..(program.LastIndexOf('\\') + 1)];
        return folder.Length > 3 && path.Replace('/', '\\').StartsWith(folder, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The id a path already has, or a new one.</summary>
    private (string Id, string Name) Identify(string path, string name)
    {
        if (Stored.FirstOrDefault(a => SamePath(a.Path, path)) is { } kept) return (kept.Id, kept.Name);
        if (_scan?.Found.FirstOrDefault(f => SamePath(f.Path, path)) is { } found) return (found.Id, found.Name);
        return (AppScan.IdOf(path), name);
    }

    public async Task<AppChoices> ChoicesAsync(string from)
    {
        if (!_asked || _scan is null) await ScanAsync();
        var listed = new Dictionary<string, (string Name, string Path)>();
        if (from == "running")
        {
            var rules = Rules();
            foreach (var process in await Task.Run(parts.Sources.RunningNow))
            {
                if (!AppScan.Takes(process.Path, parts.Sources) || rules.Covers(process.Path)) continue;
                var (id, name) = Identify(process.Path, process.Name);
                listed.TryAdd(id, (name, process.Path));
            }
        }
        else
            foreach (var app in _scan!.Found)
            {
                var (id, name) = Identify(app.Path, app.Name);
                listed.TryAdd(id, (name, app.Path));
            }
        _listed = listed;
        return new(listed.Select(a => new AppChoice(a.Key, a.Value.Name)).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>The core opens the file window on the PC: no path ever comes from the page.</summary>
    public async Task<(AppResult Result, AppChoice? App)> BrowseAsync()
    {
        if (Interlocked.Exchange(ref _browsing, 1) == 1) return (AppResult.DialogOpen, null);
        try
        {
            string? path;
            try { path = await parts.Picker.PickAsync(); }
            catch (Exception e)
            {
                log?.Invoke($"The file window failed: {e.GetType().Name}");
                return (AppResult.NoDialog, null);
            }
            if (path is null) return (AppResult.Ok, null);
            if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !parts.Sources.Exists(path)) return (AppResult.NotAProgram, null);
            if (Rules().Covers(path)) return (AppResult.OwnRules, null);
            var file = System.IO.Path.GetFileNameWithoutExtension(path);
            var (id, name) = Identify(path, parts.Picker.Description(path) is { } said && said.Trim().Length > 0 ? said.Trim() : file);
            _browsed = (id, name, path);
            return (AppResult.Ok, new(id, name));
        }
        finally { Interlocked.Exchange(ref _browsing, 0); }
    }

    private (string Name, string Path)? Resolve(string id)
    {
        if (_scan?.Found.FirstOrDefault(f => f.Id == id) is { } found) return (found.Name, found.Path);
        if (_listed.TryGetValue(id, out var listed)) return listed;
        return _browsed is { } browsed && browsed.Id == id ? (browsed.Name, browsed.Path) : null;
    }

    private static AppResult Told(SetupResult result) => result switch
    {
        SetupResult.Ok => AppResult.Ok,
        SetupResult.SetupChanged => AppResult.SetupChanged,
        _ => AppResult.Unavailable,
    };

    /// <summary>
    /// A first switch-on keeps the path and the file's hash; later changes keep both, so switching off and on never
    /// approves a changed file.
    /// </summary>
    public async Task<AppResult> ChangeAsync(string id, AppChange change, string? shown)
    {
        if (detector.Programs.Has(id)) return AppResult.OwnRules;
        if (change.Options is not null && _known.Find(id) is not null) return AppResult.NoOptions;
        var options = StartOptions.Parse(change.Options);
        if (options is null) return AppResult.BadOptions;
        var kept = Stored.FirstOrDefault(a => a.Id == id);
        PilotApp? added = null;
        if (kept is null)
        {
            if (Resolve(id) is not { } app) return AppResult.UnknownApp;
            if (Rules().Covers(app.Path)) return AppResult.OwnRules;
            if (change.On == true)
            {
                if (!parts.Sources.Exists(app.Path)) return AppResult.NotAProgram;
                var hash = await Task.Run(() =>
                {
                    using var file = parts.Files.Open(app.Path);
                    return file?.Sha256;
                });
                if (hash is null) return AppResult.FileUnreadable;
                added = new(id, app.Name, app.Path, hash, true, KeptMoment(change.Moment ?? _known.Find(id)?.Moment ?? AppMoment.OnStart), false, options);
            }
        }
        var result = Told(await setup.AppsAsync(s =>
        {
            var apps = s.Apps ?? [];
            if (apps.All(a => a.Id != id)) apps = added is null ? apps : [.. apps, added];
            else
                apps = apps.Select(a => a.Id != id ? a : a with
                {
                    On = change.On ?? a.On, Moment = change.Moment is { } m ? KeptMoment(m) : a.Moment, Close = change.Close ?? a.Close,
                    Options = change.Options is null ? a.Options : options,
                }).ToList();
            var next = s with { Apps = apps };
            // The side of MSFS is the order's to say.
            return change.Moment is { } to and not AppMoment.WithWayPoint && apps.Any(a => a.Id == id)
                ? detector.Programs.Order.ToSide(next, id, to == AppMoment.SimRuns) : next;
        }, shown));
        if (result == AppResult.Ok && added is not null) Looked?.Invoke();
        return result;
    }

    /// <summary>
    /// The project on GitHub of an app the pilot added; nothing typed forgets it. The same save asks GitHub about it once, so that the
    /// row can say at once when there is nothing to compare.
    /// </summary>
    /// <param name="typed">"owner/name" or the address of the project. It is never opened.</param>
    public async Task<AppResult> ProjectAsync(string id, string typed, string? shown)
    {
        if (detector.Programs.Has(id)) return AppResult.OwnRules;
        if (_known.Find(id) is not null) return AppResult.NoProject;
        var project = AppProject.Parse(typed);
        if (project is null && !string.IsNullOrWhiteSpace(typed)) return AppResult.BadProject;
        if (Stored.FirstOrDefault(a => a.Id == id) is not { } kept) return AppResult.UnknownApp;
        if (project is not null && !MayAsk(id, project)) return AppResult.TooManyProjects;
        var result = Told(await setup.AppsAsync(s => s with { Apps = (s.Apps ?? []).Select(a => a.Id == id ? a with { Project = project?.Text ?? "" } : a).ToList() }, shown));
        if (result == AppResult.Ok && Updates is { } updates) await updates.ProjectSavedAsync(id, another: AppProject.Parse(kept.Project)?.Key != project?.Key);
        return result;
    }

    /// <summary>Whether this project would be one of those that are asked for. Two apps of one project count once, and one that is asked for already may be saved again.</summary>
    private bool MayAsk(string id, AppProject project)
    {
        var others = setup.Projects.Where(p => p.App != id).Select(p => p.Project.Key).ToHashSet();
        return others.Count < AppProjects.Most || setup.Projects.Select(p => p.Project.Key).Distinct().Take(AppProjects.Most).Contains(project.Key);
    }

    /// <summary>
    /// Everything wayPoint keeps of an app the pilot added goes: its entry, its place in the order, the answers to its versions and what is
    /// remembered of its file here. The app itself is not touched, and nothing is started or closed by it.
    /// </summary>
    public async Task<AppResult> ForgetAsync(string id, string? shown)
    {
        if (detector.Programs.Has(id)) return AppResult.OwnRules;
        if (_known.Find(id) is not null || Stored.FirstOrDefault(a => a.Id == id) is not { } app) return AppResult.UnknownApp;
        var result = Told(await setup.ForgetAppAsync(id, shown));
        if (result != AppResult.Ok) return result;
        // Found again or picked again, it is a new app.
        if (_scan is { } scan) _scan = scan with { Found = scan.Found.Where(f => !SamePath(f.Path, app.Path)).ToList() };
        _listed = _listed.Where(a => !SamePath(a.Value.Path, app.Path)).ToDictionary(a => a.Key, a => a.Value);
        if (_browsed is { } browsed && SamePath(browsed.Path, app.Path)) _browsed = null;
        Updates?.Forget(id);
        Looked?.Invoke();
        log?.Invoke("An app you added was forgotten.");
        return result;
    }

    /// <summary>The pilot approved another file of an app, which may lie elsewhere now.</summary>
    internal async Task<SetupResult> ApproveAsync(string id, string path, string sha256)
    {
        var result = await setup.ApproveAppAsync(id, path, sha256);
        if (result == SetupResult.Ok) Looked?.Invoke();
        return result;
    }

    /// <summary>What is kept with the app: whether it starts with wayPoint or with a flight.</summary>
    private static AppMoment KeptMoment(AppMoment moment) => moment == AppMoment.WithWayPoint ? moment : AppMoment.OnStart;

    /// <summary>One step up or down in the start order, as the page of one scenario shows it.</summary>
    public async Task<AppResult> MoveAsync(string scenario, string id, bool up, string? shown)
    {
        if (detector.Programs.Order.Shown(setup.Settings, scenario).All(e => e.Id != id) || id == ProgramList.Sim) return AppResult.UnknownApp;
        return Told(await setup.AppsAsync(s => detector.Programs.Order.Move(s, scenario, id, up) ?? s, shown));
    }

    /// <summary>"Use the suggested order".</summary>
    public async Task<AppResult> SuggestedOrderAsync(string? shown) => Told(await setup.AppsAsync(s => s with { StartOrder = null }, shown));

    /// <summary>The weather programs of the list of known apps: the one group whose members do the same job.</summary>
    private IEnumerable<KnownApp> Weather => _known.Apps.Where(a => a.Group == "weather");

    /// <summary>What the flow lines need of the pilot's apps and of the weather programs found.</summary>
    public AppsFacts Facts(AppsView view)
    {
        var rows = view.Groups.SelectMany(g => g.Apps).ToList();
        var weather = Weather.Where(a => a.Tool is null).Select(a => a.Id).ToHashSet();
        return new(Stored, rows.Where(r => !r.Tool && r.State == "missing").Select(r => r.Id).ToHashSet(),
            rows.Where(r => weather.Contains(r.Id) && r.State != "missing").Select(r => r.Id).ToHashSet());
    }

    /// <summary>The chosen weather program on, every other off, in one write. "none" switches them all off.</summary>
    public async Task<AppResult> SwapWeatherAsync(string? to, string? shown)
    {
        var chosen = Weather.FirstOrDefault(a => a.Id == to);
        if (chosen is null && to != "none") return AppResult.UnknownApp;
        // One that isn't there takes nothing from those that are.
        if (chosen is { Tool: { } tool } && !(detector.Programs.Weather?.Id == tool && detector.Detect().Any(d => d.Id == tool && d.Found))) return AppResult.UnknownApp;
        if (chosen is { Tool: null } && Stored.FirstOrDefault(a => a.Id == chosen.Id) is { } stored && !parts.Sources.Exists(stored.Path)) return AppResult.UnknownApp;
        PilotApp? added = null;
        if (chosen is { Tool: null } && Stored.All(a => a.Id != chosen.Id))
        {
            if (Resolve(chosen.Id) is not { } app) return AppResult.UnknownApp;
            if (Rules().Covers(app.Path)) return AppResult.OwnRules;
            if (!parts.Sources.Exists(app.Path)) return AppResult.NotAProgram;
            var hash = await Task.Run(() =>
            {
                using var file = parts.Files.Open(app.Path);
                return file?.Sha256;
            });
            if (hash is null) return AppResult.FileUnreadable;
            added = new(chosen.Id, app.Name, app.Path, hash, true, AppMoment.OnStart, false);
        }
        var weather = Weather.Select(a => a.Id).ToHashSet();
        return Told(await setup.AppsAsync(s =>
        {
            var apps = (s.Apps ?? []).Select(a => weather.Contains(a.Id) ? a with { On = a.Id == to } : a).ToList();
            if (added is not null && apps.All(a => a.Id != added.Id)) apps.Add(added);
            var next = detector.Programs.Weather?.Id is not { } sky ? s : to == sky ? setup.StartingOn(s, sky)
                : s with { DontStart = [.. (s.DontStart ?? []).Where(k => k != sky), sky] };
            return next with { Apps = apps };
        }, shown));
    }
}
