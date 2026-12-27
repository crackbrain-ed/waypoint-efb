using System.Text.Json;
using WayPoint.Core.Apps;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Updates;

namespace WayPoint.App;

/// <summary>
/// Tells the pages of newer versions of the pilot's apps, and takes the two answers. It looks anew when the list, a reading, the
/// setup or the day has changed, never on the session's channel, and nothing of a flight's start waits for it or asks it.
/// </summary>
public sealed class AppUpdatesService : IAsyncDisposable
{
    private readonly AppsService _apps;
    private readonly SetupService _setup;
    private readonly SnapshotHub _hub;
    private readonly AppVersions _list;
    private readonly InstalledVersions _installed;
    private readonly AppUpdates _updates;
    private readonly VersionAnswers _answers;
    private readonly AppProjects? _projects;
    private readonly Action<string> _log;
    private readonly ITimer _timer;
    /// <summary>One look or answer at a time, so an older look never replaces a newer one.</summary>
    private readonly Lock _gate = new();
    private DateOnly _day;
    private string? _told;

    /// <summary>Made after the session's worker, which sets what the setup calls after a change.</summary>
    /// <param name="folder">Where the answers are kept.</param>
    /// <param name="projects">Of the apps the pilot added; null where there are none.</param>
    public AppUpdatesService(AppsService apps, SetupService setup, SnapshotHub hub, AppVersions list, InstalledVersions installed, Func<AppVersionWays> ways,
        string folder, TimeProvider time, Action<string> log, AppProjects? projects = null)
    {
        (_apps, _setup, _hub, _list, _installed, _log, _answers, _projects) = (apps, setup, hub, list, installed, log, new(folder, log), projects);
        _updates = new(setup.Programs.Known, ways, () => list.List, () => installed.All, _answers, () => setup.TellsVersions, time, projects is null ? null : projects.Of);
        _day = _updates.Today;
        apps.Updates = this;
        setup.VersionList = () => list.List is { } kept ? (kept.Made, kept.TooOld(_updates.Today)) : null;
        list.Changed += Look;
        installed.Changed += Look;
        setup.Changed += Look;
        if (projects is not null) projects.Changed += Look;
        // The waits are days: a day that begins while wayPoint runs is one to look on. Answers that could not be read are tried again.
        _timer = time.CreateTimer(_ =>
        {
            if (_updates.Today == _day && !_answers.Unread) return;
            _answers.Reload();
            Look();
        }, null, AppVersions.Again, AppVersions.Again);
    }

    /// <summary>The list and its looks: none during a flight, and none while the pilot's switch in Settings is off.</summary>
    /// <param name="folder">Where the list is kept.</param>
    public static AppVersions ListOf(IAppVersionsSource? source, SetupService setup, SnapshotHub hub, string folder, TimeProvider time, Action<string> log) =>
        new(source, Path.Combine(folder, AppVersionsFile.FileName), () => hub.Latest.Flight is not null, () => setup.TellsVersions, time, log);

    /// <summary>The projects of the apps the pilot added, asked for under the same two conditions.</summary>
    /// <param name="folder">Where what was seen is kept.</param>
    public static AppProjects ProjectsOf(IProjectReleases? source, SetupService setup, SnapshotHub hub, InstalledVersions installed, string folder, TimeProvider time, Action<string> log) =>
        new(source, folder, () => setup.Loaded ? setup.Projects : null, () => installed.All, () => hub.Latest.Flight is not null, () => setup.TellsVersions, time, log);

    /// <summary>The versions of this app's project can't be compared with the program's. Said as a verdict is, but also before the program was looked at.</summary>
    public bool Unmatched(string id) => _setup.TellsVersions && _hub.Latest.Flight is null && _projects?.Of(id) is { Unmatched: true };

    /// <summary>Longer than this no save waits for GitHub; the answer comes to the row all the same.</summary>
    private static readonly TimeSpan SaveWaits = TimeSpan.FromSeconds(8);

    /// <summary>What the pilot said to this app's versions goes: the app was forgotten, or is compared with another project now.</summary>
    public void Forget(string id)
    {
        lock (_gate)
        {
            _answers.Drop(id);
            Look();
        }
    }

    /// <summary>The pilot saved the project of this app.</summary>
    /// <param name="another">It is another one than before, or none.</param>
    public async Task ProjectSavedAsync(string id, bool another)
    {
        if (another) Forget(id);
        if (_projects is null) return;
        try { await _projects.SavedAsync(id).WaitAsync(SaveWaits); }
        catch (TimeoutException) { }
    }

    /// <summary>What the row of this app says; null while there is nothing to say.</summary>
    public AppVersionSaid? Of(string id) => _updates.Of(id, quiet: _hub.Latest.Flight is not null);

    private AppUpdatesView? View()
    {
        if (_updates.Newer(_apps.NameOf) is not { Count: > 0 } newer) return null;
        var stored = _apps.Stored;
        var own = stored.Select(a => a.Id).ToHashSet();
        // Without its program an app starts nothing. The readings know which: no file is looked at here.
        var facts = AppsFacts.None with { Apps = stored, Missing = _installed.Gone };
        var ways = _setup.Programs.Scenarios;
        return new(newer, _setup.Flows(facts).ToDictionary(f => f.Key, f => AppUpdates.OfFlow(f.Value, ways.Of(f.Key), own)));
    }

    private void Look()
    {
        lock (_gate)
            try
            {
                _day = _updates.Today;
                // One that was taken away goes from its file with the save.
                _projects?.Tidy();
                var view = View();
                var now = JsonSerializer.Serialize(view, Snapshot.Json);
                if (now == _told) return;
                _hub.AppUpdates = view;
                _told = now;
            }
            // Whoever told of the change goes on.
            catch (Exception e) { _log($"App versions: what is out was not worked out ({e.GetType().Name})."); }
    }

    /// <summary>"Not now": for the newer versions of this flow's apps, and of no other.</summary>
    public void Later(string scenario)
    {
        lock (_gate)
        {
            if (View() is not { } view || !view.Flows.TryGetValue(scenario, out var flow)) return;
            var named = view.Apps.Where(a => !a.Told && flow.Contains(a.Id)).Select(a => KeyValuePair.Create(a.Id, a.Newest)).ToList();
            if (named.Count > 0) _answers.SayLater(named);
            Look();
        }
    }

    /// <summary>"Not this version": the app is not told of until a higher one is out. One without a newer version stays as it is.</summary>
    /// <returns>False: there is no such app.</returns>
    public bool Skip(string id)
    {
        lock (_gate)
        {
            if (_apps.NameOf(id) is null || !_installed.All.ContainsKey(id)) return false;
            if (_updates.Of(id, quiet: false) is { Verdict: AppVerdict.Newer, Newest: { } newest }) _answers.Leave(id, newest);
            Look();
            return true;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _list.Changed -= Look;
        _installed.Changed -= Look;
        if (_projects is not null) _projects.Changed -= Look;
        _setup.Changed = _setup.Changed - Look ?? (() => { });
        await _timer.DisposeAsync();
    }
}
