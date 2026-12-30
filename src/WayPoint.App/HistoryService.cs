using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.Core;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

public enum HistoryResult { Ok, NotInUse, NoId, Running, Wait, Changed, StoreUnavailable, Question, BadChoice, NotRemoved }

/// <param name="State">idle, reading, preview or failed.</param>
/// <param name="Read">Rows received so far, while reading.</param>
/// <param name="Problem">For failed: a whole sentence.</param>
/// <param name="Added">Only in the answer to a bring-in.</param>
public sealed record HistoryStateView(
    bool HasId, string State, int? Read, int? Total, string? Problem, HistoryPreview? Preview, HistoryKept? Kept, int? Added);

/// <param name="Stamp">Names this preview for the bring-in; never the pilot's ID.</param>
/// <param name="Incomplete">Whole sentences saying what the read lacks, or null.</param>
public sealed record HistoryPreview(
    string Stamp, DateTimeOffset ReadAt, int Sessions, int New, double OnlineMinutes, DateTimeOffset? First, DateTimeOffset? Last,
    int WithRoute, int GainRoute, double? PilotHours, bool FilingsTold, int Controllers, int Unfinished, int Unreadable,
    int Rows, int? Total, string? Incomplete);

public sealed record HistoryKept(int Sessions, double OnlineMinutes, DateTimeOffset At);

/// <summary>
/// The pilot's history on their network: read when the pilot presses, held in memory, stored on a second press. It runs beside
/// the session, so a read of minutes never holds the recording back.
/// </summary>
/// <param name="network">Whose history it is. The saved ID is asked about there and nowhere else.</param>
public sealed class HistoryService(
    INetworkHistorySource source, FlownNetwork network, SessionWorker worker, SetupService setup, TimeProvider clock, Action<string> log,
    HistoryLimits? limits = null) : IAsyncDisposable
{
    private sealed record Held(MemberId Id, HistoryRead Read, string Stamp, DateTimeOffset ReadAt);

    private sealed class Reading(MemberId id)
    {
        public readonly MemberId Id = id;
        public readonly CancellationTokenSource Stop = new();
        public Task Task = Task.CompletedTask;
        public int Rows;
        public int? Total;
    }

    /// <summary>Held by the writes, never during a read.</summary>
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly object _gate = new();
    private readonly HistoryLimits _limits = limits ?? new();
    private Reading? _reading;
    private bool _starting, _disposed;
    private Held? _preview;
    private (MemberId Id, string Sentence)? _problem;

    /// <summary>The network whose history it is.</summary>
    public string Network => network.Id;

    /// <summary>What the pilot calls it.</summary>
    public string NetworkName => network.Name;
    private Core.Plugins.Contracts.PluginManifest? Declared => setup.Programs.Declared(network.Id);
    private MemberId? Saved => setup.Of(network.Id).Member;

    public async Task<(HistoryResult, HistoryStateView)> ViewAsync()
    {
        var (result, stored) = await worker.Command((s, _) => s.Imported());
        var view = State(stored);
        return (result == CommandResult.Ok ? HistoryResult.Ok : HistoryResult.StoreUnavailable, view);
    }

    private HistoryStateView State(IReadOnlyList<ImportedSession> stored, int? added = null)
    {
        var id = Saved;
        Forget(of: held => held != id);
        lock (_gate)
        {
            var kept = stored.Count == 0 ? null : new HistoryKept(stored.Count,
                stored.Sum(s => (s.Session.End - s.Session.Start).TotalMinutes), stored.Max(s => s.ImportedAt));
            var state = _reading is not null ? "reading" : _preview is not null ? "preview" : _problem is not null ? "failed" : "idle";
            return new(id is not null, state, _reading?.Rows, _reading?.Total, _problem?.Sentence,
                _preview is { } held ? Preview(held, stored, network.Name) : null, kept, added);
        }
    }

    private static HistoryPreview Preview(Held held, IReadOnlyList<ImportedSession> stored, string network)
    {
        var read = held.Read;
        var keys = stored.Select(s => s.Session.Key).ToHashSet();
        var unrouted = stored.Where(s => s.Session is { From: null, To: null }).Select(s => s.Session.Key).ToHashSet();
        var sessions = read.Sessions;
        var routed = sessions.Where(s => s.From is not null || s.To is not null).ToList();
        return new(held.Stamp, held.ReadAt, sessions.Count, sessions.Count(s => !keys.Contains(s.Key)),
            sessions.Sum(s => (s.End - s.Start).TotalMinutes),
            sessions.Count == 0 ? null : sessions.Min(s => s.Start), sessions.Count == 0 ? null : sessions.Max(s => s.End),
            routed.Count, routed.Count(s => unrouted.Contains(s.Key)), read.PilotHours, read.FilingsTold, read.Controllers,
            read.Unfinished, read.Unreadable, read.Rows, read.Total, Incomplete(read, network));
    }

    private static string? Incomplete(HistoryRead read, string network)
    {
        var sofar = read.Total is { } total ? $"with {read.Rows} of {total} sessions read" : read.Rows == 1 ? "with 1 session read" : $"with {read.Rows} sessions read";
        var why = read.Stop switch
        {
            null => null,
            HistoryStop.Refused when read.Held is { Why: not OutsideWhy.Refused } => $"wayPoint stopped at its own limit for {network}, {sofar}",
            HistoryStop.Refused => $"{network} refused, {sofar}",
            HistoryStop.NoAnswer => $"{network} stopped answering, {sofar}",
            HistoryStop.Unreadable => $"{network}'s answer was not read, {sofar}",
            HistoryStop.Unreachable => $"no connection to {network}, {sofar}",
            HistoryStop.Pages => $"wayPoint stopped at its limit of pages, {sofar}",
            HistoryStop.Size => $"wayPoint stopped at its limit of data, {sofar}",
            _ => $"wayPoint stopped at its limit of time, {sofar}",
        };
        var sentences = new[]
        {
            why is null ? null : $"This is not all of it: {why}. Bringing in again later adds the rest.",
            read.FilingsTold ? null : $"{ClientNames.First(network)}'s flight plans were not read, so no session has a route yet.",
        }.OfType<string>().ToList();
        return sentences.Count == 0 ? null : string.Join(' ', sentences);
    }

    private static string Failed(HistoryStop stop, OutsideHold? held, string network) => stop switch
    {
        HistoryStop.Refused when held is not null => held.Words,
        HistoryStop.Refused => $"{ClientNames.First(network)} refused the reading. Try again later.",
        HistoryStop.NoAnswer => $"{ClientNames.First(network)} didn't answer. Try again later.",
        HistoryStop.Unreadable => $"{ClientNames.First(network)}'s answer was not read. Look at your {network} ID in Settings, Accounts.",
        HistoryStop.NotGiven => $"{ClientNames.First(network)} doesn't give your history to read.",
        HistoryStop.Unreachable => $"No connection to {network}. Look at your internet connection, then try again.",
        _ => "wayPoint stopped at its limit before it found a session. Try again later.",
    };

    /// <summary>Starts a read and answers at once.</summary>
    public async Task<(HistoryResult, HistoryStateView?)> ReadAsync()
    {
        if (setup.Programs.KeptOut(network.Id)) return (HistoryResult.NotInUse, null);
        if (Saved is not { } id) return (HistoryResult.NoId, null);
        lock (_gate)
        {
            if (_starting || _reading is not null) return (HistoryResult.Running, null);
            _starting = true;
        }
        try
        {
            if (!await worker.StartHistoryAsync(network.Id)) return (HistoryResult.Wait, null);
            lock (_gate)
            {
                if (_disposed) return (HistoryResult.Running, null);
                var reading = new Reading(id);
                (_reading, _preview, _problem) = (reading, null, null);
                reading.Task = Task.Run(() => Run(reading));
            }
        }
        finally { lock (_gate) _starting = false; }
        return await Answer();
    }

    private async Task Run(Reading reading)
    {
        bool? refused = null;
        try
        {
            var ct = reading.Stop.Token;
            var (_, stored) = await worker.Command((s, _) => s.Imported());
            log($"Reading the {network.Name} history.");
            var read = await new HistoryReader(source, clock, _limits).ReadAsync(reading.Id, stored.Select(s => s.Session.Key).ToHashSet(),
                (rows, total) => { lock (_gate) (reading.Rows, reading.Total) = (rows, total); }, ct);
            refused = read.Stop == HistoryStop.Refused;
            if (read.Stop is { } stop) log($"Reading the {network.Name} history stopped: {stop}.");
            // The session's clock: the day a page shows is the flight's.
            var at = await worker.Command((_, now) => now);
            lock (_gate)
            {
                if (_reading != reading) return;
                if (read.Stop is { } why && read.Sessions.Count == 0) _problem = (reading.Id, Failed(why, read.Held, network.Name));
                else _preview = new(reading.Id, read, RandomNumberGenerator.GetHexString(16), at);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            log($"Reading the {network.Name} history failed: {e.GetType().Name}");
            lock (_gate) if (_reading == reading) _problem = (reading.Id, $"Your {network.Name} history was not read. Try again later.");
        }
        finally
        {
            // Told whatever happened, or the pace would wait for this read for ever.
            try { await worker.HistoryOverAsync(network.Id, refused); }
            catch (OperationCanceledException) { }
            lock (_gate) if (_reading == reading) _reading = null;
        }
    }

    /// <summary>Stops a running read and forgets what is held, when it is of an ID that <paramref name="of"/> picks.</summary>
    private Task Forget(Func<MemberId, bool> of)
    {
        Reading? stopped = null;
        lock (_gate)
        {
            if (_reading is { } reading && of(reading.Id)) (stopped, _reading) = (reading, null);
            if (_preview is { } held && of(held.Id)) _preview = null;
            if (_problem is { } problem && of(problem.Id)) _problem = null;
        }
        if (stopped is null) return Task.CompletedTask;
        stopped.Stop.Cancel();
        return stopped.Task;
    }

    private async Task<(HistoryResult, HistoryStateView?)> Answer(int? added = null)
    {
        var (_, stored) = await worker.Command((s, _) => s.Imported());
        return (HistoryResult.Ok, State(stored, added));
    }

    public async Task<(HistoryResult, HistoryStateView?)> BringInAsync(string? preview)
    {
        await _writing.WaitAsync();
        try
        {
            var id = Saved;
            await Forget(of: held => held != id);
            Held? held;
            lock (_gate) held = _preview;
            if (held is null || held.Stamp != preview) return (HistoryResult.Changed, null);
            var (result, added) = await worker.Command((s, now) => s.BringIn(network.Name, held.Read.Sessions, now));
            if (result != CommandResult.Ok) return (HistoryResult.StoreUnavailable, null);
            lock (_gate) if (_preview == held) _preview = null;
            log($"{network.Name} history: {added} sessions brought in.");
            return await Answer(added);
        }
        finally { _writing.Release(); }
    }

    public async Task<(HistoryResult, HistoryStateView?)> DropAsync()
    {
        await Forget(of: _ => true);
        return await Answer();
    }

    public async Task<(HistoryResult, HistoryStateView?)> RemoveAsync()
    {
        await _writing.WaitAsync();
        try
        {
            return await Remove() ? await Answer() : (HistoryResult.StoreUnavailable, null);
        }
        finally { _writing.Release(); }
    }

    private async Task<bool> Remove()
    {
        var (result, removed) = await worker.Command((s, _) => s.RemoveImported());
        if (result != CommandResult.Ok) return false;
        log($"{network.Name} history: {removed} sessions removed.");
        return true;
    }

    /// <summary>
    /// Saves or skips the ID. While imported sessions of an earlier one exist, the pilot says first what becomes
    /// of them.
    /// </summary>
    /// <param name="typed">Null for Skip.</param>
    /// <param name="declared">What the network declares, as the page had it.</param>
    /// <param name="history">keep, remove, or null while the pilot has not been asked.</param>
    public async Task<(HistoryResult, SetupResult)> ChangeIdAsync(string? typed, string? shown, string? history, PluginManifest? declared = null)
    {
        declared ??= Declared;
        if (history is not (null or "keep" or "remove")) return (HistoryResult.BadChoice, default);
        var next = MemberId.Parse(typed);
        // Refused before the pilot is asked anything.
        if (typed is not null && (next is null || (declared is not null && !SettingCheck.IsMember(declared, next)))) return (HistoryResult.Ok, SetupResult.BadMemberId);
        await _writing.WaitAsync();
        try
        {
            var current = Saved;
            if (history is null && current is not null && current != next)
            {
                var (read, stored) = await worker.Command((s, _) => s.Imported());
                // A file that can't be read keeps its rows, so nothing is lost by saving without asking.
                if (read == CommandResult.Ok && stored.Count > 0) return (HistoryResult.Question, default);
            }
            var saved = typed is null ? await setup.SkipAsync(declared, shown) : await setup.AccountAsync(declared, typed, shown, SetupResult.BadMemberId);
            if (saved != SetupResult.Ok) return (HistoryResult.Ok, saved);
            await Forget(of: id => id != next);
            return history == "remove" && !await Remove() ? (HistoryResult.NotRemoved, saved) : (HistoryResult.Ok, saved);
        }
        finally { _writing.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        lock (_gate) _disposed = true;
        await Forget(of: _ => true);
    }
}

/// <summary>The pilot's history on their network. Nothing is read there but on the read route.</summary>
internal static class HistoryRoutes
{
    private sealed record BringInBody(string? Preview);

    /// <param name="network">Its name.</param>
    internal static IResult Refusal(HistoryResult result, string network) => result switch
    {
        HistoryResult.NotInUse => Failure(409, "not-in-use", $"{ClientNames.First(network)} is switched off."),
        HistoryResult.NoId => Failure(409, "history-no-id", $"Save your {network} ID in Settings, Accounts first."),
        HistoryResult.Running => Failure(409, "history-running", $"wayPoint is already reading your {network} history."),
        HistoryResult.Wait => Failure(409, "history-wait", $"wayPoint waits between two reads of {network}. Try again in a few minutes."),
        HistoryResult.Changed => Failure(409, "history-changed", "That preview is no longer current. Nothing was brought in: look again."),
        HistoryResult.Question => Failure(409, "history-question", $"Your imported {network} history is still here. Choose what happens to it."),
        HistoryResult.BadChoice => BadRequest(),
        HistoryResult.NotRemoved => Failure(503, "history-not-removed",
            $"Your {network} ID is saved, but the imported history couldn't be removed. Remove it in the Logbook, on Flights."),
        _ => Failure(503, "store-unavailable", "wayPoint can't save that. Nothing was changed."),
    };

    public static void Map(WebApplication app, HistoryService history)
    {
        IResult Told((HistoryResult Result, HistoryStateView? View) answer, int status = 200) =>
            answer.Result == HistoryResult.Ok ? Results.Json(answer.View, Snapshot.Json, statusCode: status) : Refusal(answer.Result, history.NetworkName);
        app.MapGet("/api/history", async () =>
        {
            var (result, view) = await history.ViewAsync();
            return result == HistoryResult.Ok ? Results.Json(view, Snapshot.Json)
                : Failure(503, "store-unavailable", Words.FlightFileUnread);
        });
        app.MapPost("/api/history/read", async () => Told(await history.ReadAsync(), 202));
        app.MapPost("/api/history/bring-in", async (HttpRequest request) =>
            await Body<BringInBody>(request) is { } body ? Told(await history.BringInAsync(body.Preview)) : BadRequest());
        app.MapPost("/api/history/drop", async () => Told(await history.DropAsync()));
        app.MapPost("/api/history/remove", async () => Told(await history.RemoveAsync()));
    }
}

/// <summary>Behind the paths the network's plugin declares.</summary>
internal static class NetworkRoutes
{
    private sealed record IdBody(string? Value, string? Version, string? History);
    private sealed record SkipBody(string? Version, string? History);

    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        foreach (var network in parts.Plugins?.Filling<Core.Plugins.Contracts.IFlyingNetwork>() ?? [])
            foreach (var route in Of(parts, network.Plugin.Manifest!)) yield return route;
    }

    private static IEnumerable<CoreRoute> Of(WebServer.WebParts parts, Core.Plugins.Contracts.PluginManifest network)
    {
        if (parts.Setup is not { } setup) yield break;
        var id = network.Id;
        IResult Told(SetupResult result) => SetupAnswers.Told(setup, parts.Apps, result, network);
        // The imported history belongs to an ID: its service asks what becomes of it before the ID changes.
        async Task<IResult> Member(string? typed, string? shown, string? choice)
        {
            if (parts.History is not { } history || history.Network != id)
                return await SetupAnswers.Applied(parts, setup, typed is null ? await setup.SkipAsync(network, shown) : await setup.AccountAsync(network, typed, shown, SetupResult.BadMemberId), network);
            var (result, saved) = await history.ChangeIdAsync(typed, shown, choice, network);
            // Also when the history could not be removed: the ID is saved by then.
            if (saved == SetupResult.Ok) await parts.Worker.SettingAppliedAsync();
            return result == HistoryResult.Ok ? Told(saved) : HistoryRoutes.Refusal(result, network.Name);
        }
        yield return new(id, "id", RouteMethod.Post, async (HttpRequest request) =>
            await Body<IdBody>(request) is { Value: { } value } body ? await Member(value, body.Version, body.History) : Told(SetupResult.BadMemberId)) { Field = "value" };
        yield return new(id, "skip", RouteMethod.Post, async (HttpRequest request) =>
        {
            var body = await Body<SkipBody>(request);
            return await Member(null, body?.Version, body?.History);
        }) { Saves = true };
        // The switch turned on is looked into at once; the answer does not wait for it. Not from the service's Changed:
        // a settings file read late fires that too. Turned off, it is answered once what it takes back has ended.
        yield return new(id, "fileForMe", RouteMethod.Post, SetupAnswers.Switch(parts, setup, async (on, shown) =>
        {
            var result = await setup.SwitchAsync(network, Core.Plugins.Contracts.SettingUse.File, on, shown);
            if (result == SetupResult.Ok && on) parts.Worker.CheckSessions(id);
            return result;
        })) { Field = "on" };
    }
}
