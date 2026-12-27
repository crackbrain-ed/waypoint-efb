using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Updates;

namespace WayPoint.Core.Apps;

/// <summary>What is known of the project of an app, in the form the list of the known apps has.</summary>
/// <param name="List">Null while the project has said no version.</param>
/// <param name="Unmatched">Its versions can't be compared with the program's: the one or the other is no plain number.</param>
public sealed record ProjectKnown(AppVersionWay Way, AppVersionList? List, bool Unmatched);

/// <summary>
/// Asks once a day for the latest release of each project the pilot named, never during a flight, and keeps the versions it saw with
/// the day it first saw each. When each was asked last is kept too, so a restart asks nothing again. The projects are read from the
/// settings before every request. The log names neither an app nor a project.
/// </summary>
public sealed class AppProjects : IAsyncDisposable
{
    public const string FileName = "app-projects.json";
    /// <summary>One request for each project in this time.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromHours(24);
    /// <summary>The projects that are asked for; the pilot's first ones.</summary>
    public const int Most = 10;
    private const int MostSeen = 10, MaxBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly VersionPattern Numbers = new(@"[0-9]{1,9}(\.[0-9]{1,9}){1,3}", [1, 2, 3, 4]);

    /// <param name="Asked">The last request, whatever came of it.</param>
    /// <param name="Made">The day the project last said a version, in UTC; null when its last answer held none.</param>
    /// <param name="Misfit">Its last answer held no version.</param>
    private sealed record Kept(DateTimeOffset Asked, DateOnly? Made, bool Misfit, ImmutableList<SeenVersion> Seen);
    private sealed record Held(Dictionary<string, Kept> Projects);

    private readonly IProjectReleases? _source;
    private readonly string _folder;
    private readonly Func<IReadOnlyList<(string App, AppProject Project)>?> _named;
    private readonly Func<IReadOnlyDictionary<string, string?>> _installed;
    private readonly Func<bool> _flightOpen, _on;
    private readonly TimeProvider _time;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new();
    /// <summary>One request at a time.</summary>
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly object _gate = new();
    private Task _loop = Task.CompletedTask;
    /// <summary>Null until the file was read. One the pilot took away stays here for its day, and is in no file.</summary>
    private Dictionary<string, Kept>? _all;
    private HashSet<string> _written = [];
    private bool _unread;
    private DateTimeOffset _notBefore;

    /// <param name="source">Null: nothing is asked and nothing is written, as on the fake sim.</param>
    /// <param name="named">The projects of the pilot's apps, by the app's id, as the settings have them now; null while those can't be read.</param>
    /// <param name="installed">The installed versions; an app is missing until it was looked at.</param>
    /// <param name="on">The pilot's switch. Off: nothing is asked.</param>
    /// <param name="time">Real time: the waits are the pilot's.</param>
    public AppProjects(IProjectReleases? source, string folder, Func<IReadOnlyList<(string App, AppProject Project)>?> named, Func<IReadOnlyDictionary<string, string?>> installed,
        Func<bool> flightOpen, Func<bool> on, TimeProvider time, Action<string> log) =>
        (_source, _folder, _named, _installed, _flightOpen, _on, _time, _log) = (source, folder, named, installed, flightOpen, on, time, log);

    private string Path_ => Path.Combine(_folder, FileName);

    /// <summary>What is known of a project is another thing than before.</summary>
    public event Action? Changed;

    /// <summary>The version a tag says: its numbers without a "v" before them. Null for a tag with anything more.</summary>
    internal static string? VersionOf(string? tag)
    {
        var text = tag is ['v', .. var rest] ? rest : tag;
        return Numbers.Numbers(text) is null ? null : text;
    }

    private static AppVersionWay WayOf(string app, AppProject project) => new(app, AppVersionRead.FileVersion, Numbers, Numbers, project.Page, Prefix: "v");

    /// <summary>What is known for this app; null when it has no project.</summary>
    public ProjectKnown? Of(string app)
    {
        if (_named()?.FirstOrDefault(n => n.App == app) is not { Project: { } project }) return null;
        var way = WayOf(app, project);
        Kept? kept;
        lock (_gate) kept = _all?.GetValueOrDefault(project.Key);
        return new(way, kept is { Made: { } made, Seen: { Count: > 0 } seen } ? new(made, new Dictionary<string, ListedApp> { [app] = new(seen[^1].Version, seen) }) : null,
            kept?.Misfit == true || _installed().TryGetValue(app, out var text) && VersionCompare.Unread(way, text));
    }

    public void Start()
    {
        if (_source is null) return;
        _loop = Task.Run(async () =>
        {
            try
            {
                Tidy();
                Changed?.Invoke();
                for (var wait = AppVersions.First; ; wait = AppVersions.Again)
                {
                    await Task.Delay(wait, _time, _stop.Token);
                    await LookAsync(_stop.Token);
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    /// <summary>Asks for every project whose day is over.</summary>
    public async Task LookAsync(CancellationToken ct)
    {
        if (_source is null) return;
        try
        {
            Tidy();
            foreach (var key in Asked().Select(n => n.Project.Key).Distinct().ToList()) await AskAsync(key, saved: false, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException) { _log($"App versions: the look for your projects failed ({e.GetType().Name})."); }
    }

    /// <summary>The pilot saved the project of this app: it is asked for now, when it was not asked for today.</summary>
    public async Task SavedAsync(string app)
    {
        try
        {
            Tidy();
            if (Asked().FirstOrDefault(n => n.App == app) is { Project: { } project }) await AskAsync(project.Key, saved: true, _stop.Token);
        }
        // wayPoint ends. What the pilot saved is saved, whatever comes of this.
        catch (OperationCanceledException) { }
        catch (Exception e) { _log($"App versions: the look for your projects failed ({e.GetType().Name})."); }
    }

    /// <summary>The apps whose project is asked for.</summary>
    private List<(string App, AppProject Project)> Asked()
    {
        var named = _named() ?? [];
        var first = named.Select(n => n.Project.Key).Distinct().Take(Most).ToHashSet();
        return named.Where(n => first.Contains(n.Project.Key)).ToList();
    }

    /// <param name="saved">The program need not have been looked at yet.</param>
    private async Task AskAsync(string key, bool saved, CancellationToken ct)
    {
        if (_source is null) return;
        await _one.WaitAsync(ct);
        try
        {
            if (!_on() || _flightOpen() || _notBefore - _time.GetUtcNow() is { Ticks: > 0 } wait && wait <= Every) return;
            // Read again here: it may have been taken away while others were asked.
            var apps = Asked().Where(n => n.Project.Key == key).ToList();
            var installed = _installed();
            // With no number of the program there is nothing to compare.
            if (!apps.Any(a => installed.TryGetValue(a.App, out var text) ? !VersionCompare.Unread(WayOf(a.App, a.Project), text) : saved)) return;
            Kept? before;
            lock (_gate)
            {
                if (!Load()) return;
                before = _all!.GetValueOrDefault(key);
                var now = _time.GetUtcNow();
                if (before is not null && now - before.Asked < Every) return;
                // Kept before it goes out, so that one that is broken off counts too.
                _all![key] = before is null ? new(now, null, false, []) : before with { Asked = now };
                Write();
            }
            ProjectAnswer answer;
            try { answer = await _source.ReadAsync(apps[0].Project, ct); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                _log($"App versions: a project could not be read ({e.GetType().Name}).");
                return;
            }
            if (answer.Said == ProjectSaid.NotReached) return;
            lock (_gate)
            {
                var kept = _all![key];
                if (answer.Said == ProjectSaid.NotAsked)
                {
                    _notBefore = answer.Until ?? _time.GetUtcNow() + AppVersions.Again;
                    if (before is null) _all.Remove(key);
                    else _all[key] = before;
                }
                else
                {
                    var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
                    _all[key] = answer is { Said: ProjectSaid.Version, Version: { } version }
                        ? kept with { Made = today, Misfit = false, Seen = With(kept.Seen, version, today) } : kept with { Made = null, Misfit = true };
                }
                Write();
            }
            Changed?.Invoke();
        }
        finally { _one.Release(); }
    }

    /// <summary>Higher ones were withdrawn and go. One that was there keeps the day it was first seen.</summary>
    private static ImmutableList<SeenVersion> With(ImmutableList<SeenVersion> seen, string version, DateOnly today)
    {
        var left = seen.RemoveAll(s => VersionCompare.Order(Numbers, s.Version, version) > 0);
        if (left.IsEmpty || VersionCompare.Order(Numbers, left[^1].Version, version) < 0) left = left.Add(new(version, today));
        return left.RemoveRange(0, Math.Max(0, left.Count - MostSeen));
    }

    /// <summary>What the pilot took away goes from the file at once, and from the memory when its day is over. A clock that was set back holds nothing for longer than a day.</summary>
    public void Tidy()
    {
        if (_source is null || _named() is not { } named) return;
        lock (_gate)
        {
            if (!Load()) return;
            var used = named.Select(n => n.Project.Key).ToHashSet();
            var now = _time.GetUtcNow();
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var mended = false;
            foreach (var (key, kept) in _all!.ToList())
                if (!used.Contains(key) && now - kept.Asked >= Every) _all!.Remove(key);
                else if (kept.Asked > now || kept.Seen.Any(s => s.Day > today))
                {
                    mended = true;
                    _all![key] = kept with { Asked = kept.Asked > now ? now : kept.Asked, Seen = [.. kept.Seen.Select(s => s.Day > today ? s with { Day = today } : s)] };
                }
            if (mended || !_written.SetEquals(_all!.Keys.Where(used.Contains))) Write();
        }
    }

    /// <summary>False while the file can't be read: until then nothing is asked, as nobody knows what was. Callers hold the gate.</summary>
    private bool Load()
    {
        if (_all is not null) return true;
        Dictionary<string, Kept> read = [];
        try
        {
            var file = new FileInfo(Path_);
            if (file.Exists)
            {
                if (file.Length <= MaxBytes && JsonSerializer.Deserialize<Held>(File.ReadAllText(Path_), Json) is { Projects: { } projects } && projects.All(p => Fits(p.Key, p.Value))) read = projects;
                else _log("App versions: what was seen of your projects was not understood and begins anew.");
            }
        }
        catch (JsonException) { _log("App versions: what was seen of your projects was not understood and begins anew."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_unread) _log($"App versions: what was seen of your projects could not be read ({e.GetType().Name}).");
            _unread = true;
            return false;
        }
        (_all, _written) = (read, [.. read.Keys]);
        return true;
    }

    private static bool Fits(string key, Kept? kept) => AppProject.Parse(key)?.Key == key && kept is { Seen: { Count: <= MostSeen } seen }
        && (kept.Made is null || seen.Count > 0) && seen.All(s => s is not null && Numbers.Numbers(s.Version) is not null)
        && seen.Zip(seen.Skip(1)).All(p => VersionCompare.Order(Numbers, p.First.Version, p.Second.Version) < 0);

    /// <summary>Only what the pilot has in the settings. Callers hold the gate.</summary>
    private void Write()
    {
        var used = (_named() ?? []).Select(n => n.Project.Key).ToHashSet();
        var kept = _all!.Where(p => used.Contains(p.Key)).ToDictionary();
        // Not written, it holds for this run.
        try
        {
            if (kept.Count == 0) File.Delete(Path_);
            else
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(new Held(kept), Json));
                File.Move(Path_ + ".tmp", Path_, true);
            }
            _written = [.. kept.Keys];
        }
        catch (DirectoryNotFoundException) { _written = []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log($"App versions: what was seen of your projects was not kept ({e.GetType().Name})."); }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }
}
