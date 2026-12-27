using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Updates;

namespace WayPoint.Core.Apps;

/// <summary>What is said of an app's version. Nothing at all is said while a flight is open, with the switch off, and before the app was looked at.</summary>
public enum AppVerdict { Newer, LeftOut, Same, CantTell }

/// <param name="Version">The installed version as it is shown; null when it could not be read.</param>
/// <param name="Newest">Only with <see cref="AppVerdict.Newer"/> and <see cref="AppVerdict.LeftOut"/>.</param>
/// <param name="Way">How it is compared; null for an app of no table.</param>
/// <param name="Unread">Only with <see cref="AppVerdict.CantTell"/>: it could be compared, but its installed version was not read or does not fit.</param>
public sealed record AppVersionSaid(string? Version, AppVerdict? Verdict, string? Newest, AppVersionWay? Way, bool Unread = false);

/// <param name="Installed">As it is shown.</param>
/// <param name="Told">The pilot said "Not now" to this version, or to a higher one.</param>
public sealed record AppUpdate(string Id, string Name, string Installed, string Newest, bool Told);

/// <summary>The apps with a newer version, for the line before Dispatch.</summary>
/// <param name="Flows">By scenario, the ids of its flow in the order of the flow, with or without a newer version.</param>
public sealed record AppUpdatesView(IReadOnlyList<AppUpdate> Apps, IReadOnlyDictionary<string, IReadOnlyList<string>> Flows);

/// <summary>
/// Puts the installed versions, the list and the pilot's two answers together. All of it is in memory. The table of the ways is
/// asked for only once an app was looked at, so not on the way to the first page.
/// </summary>
/// <param name="on">The pilot's switch.</param>
/// <param name="project">The project the pilot named for an app that is in no table; null for one without.</param>
/// <param name="time">Real time: the waits are days of the pilot's.</param>
public sealed class AppUpdates(KnownApps known, Func<AppVersionWays> ways, Func<AppVersionList?> list, Func<IReadOnlyDictionary<string, string?>> installed,
    VersionAnswers answers, Func<bool> on, TimeProvider time, Func<string, ProjectKnown?>? project = null)
{
    /// <summary>In UTC, as the days of the list are.</summary>
    public DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    /// <summary>What a row says of this app. Null: it was not looked at yet, or its program carries a number that is not its version.</summary>
    /// <param name="quiet">A flight is open.</param>
    public AppVersionSaid? Of(string id, bool quiet)
    {
        if (!installed().TryGetValue(id, out var text) || known.Find(id) is { NoVersion: true }) return null;
        var (way, listed) = Against(id);
        var shown = VersionText.Of(way is null ? text : VersionCompare.Shown(way, text));
        if (quiet || !on()) return new(shown, null, null, way);
        var said = Judge(way, text, listed);
        return new(shown, said.Verdict, said.Newest, way, way is not null && VersionCompare.Unread(way, text));
    }

    /// <summary>Every app with a newer version that the pilot did not leave out, in the flow or not.</summary>
    /// <param name="name">An app without a name here has no row any more.</param>
    public IReadOnlyList<AppUpdate> Newer(Func<string, string?> name)
    {
        var all = installed();
        if (all.Count == 0 || list() is null && project is null || !on()) return [];
        var found = new List<AppUpdate>();
        foreach (var id in all.Keys)
            if (Of(id, quiet: false) is { Verdict: AppVerdict.Newer, Newest: { } newest, Version: { } version, Way: { } way } && name(id) is { } called)
                found.Add(new(id, called, version, newest, VersionCompare.Covers(way, answers.Later(id), newest)));
        return found;
    }

    /// <summary>How this app is compared, and with what.</summary>
    private (AppVersionWay? Way, AppVersionList? List) Against(string id) =>
        known.Find(id) is null && project?.Invoke(id) is { } own ? (own.Way, own.List) : (ways().Find(id), list());

    private (AppVerdict Verdict, string? Newest) Judge(AppVersionWay? way, string? text, AppVersionList? all)
    {
        var today = Today;
        var said = VersionCompare.Judge(way, text, all, today);
        if (said.Answer != VersionAnswer.Newer) return (said.Answer == VersionAnswer.Same ? AppVerdict.Same : AppVerdict.CantTell, null);
        var leftOut = answers.LeftOut(way!.Id) is { } version && VersionCompare.Judge(way, text, all, today, version).Answer != VersionAnswer.Newer;
        return (leftOut ? AppVerdict.LeftOut : AppVerdict.Newer, said.Newest);
    }

    /// <summary>
    /// The ids of a flow, in its order: the pilot's apps that are on, the programs with a place and a switch that is on, and those
    /// that come with the sim when they are found.
    /// </summary>
    /// <param name="own">The ids of the pilot's apps.</param>
    public static IReadOnlyList<string> OfFlow(IReadOnlyList<FlowLine> lines, FlightPlugins on, IReadOnlySet<string> own) =>
        [.. lines.Where(l => l.Place is null && (l.Id == on.Handling || l.Id == on.Loading) ? l.State == "found"
            : l.Control is { On: true } && (l.Place is not null || own.Contains(l.Id))).Select(l => l.Id).Distinct()];
}
