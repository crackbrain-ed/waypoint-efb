using System.Text.Json;
using System.Text.Json.Serialization;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

/// <summary>A finished flight whose report was not seen as sent.</summary>
/// <param name="Callsign">Empty when unknown.</param>
/// <param name="Left">The pilot finished the flight without the report: only the reminder on Fly is left of it.</param>
/// <param name="Elsewhere">It did not end at its planned airport.</param>
/// <param name="At">When it ended; null when unknown, as in a file of a version before 1.0.19.</param>
public sealed record ReportKept(string FlightId, string Callsign, bool Left,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Elsewhere = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? At = null)
{
    /// <summary>Whose report it is: only that tracker's file takes it, and no other tracker answers for it.</summary>
    [JsonIgnore]
    public string Tracker { get; init; } = "";
    /// <summary>It was read for a tracker that is not here in this run.</summary>
    [JsonIgnore]
    public bool Away { get; init; }
    /// <summary>When wayPoint pressed Submit for it: it may be sent. Null: it did not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? SubmitAt { get; init; }
    /// <summary>wayPoint was about to send it, and the pilot flew on before Submit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Stopped { get; init; }
}

/// <summary>No method throws.</summary>
public interface IReportKeeper
{
    /// <summary>A file is there and could not be opened: it may hold reminders, and is not written before it was read.</summary>
    bool Unread { get; }
    /// <summary>What the files hold that were not read yet, the newest first. One that is not valid holds nothing.</summary>
    IReadOnlyList<ReportKept> Load();
    /// <summary>All there is to remember, the newest first. False when a file does not hold its own of them.</summary>
    bool Save(IReadOnlyList<ReportKept> kept);
}

/// <summary>A small file in the data folder, replaced whole. The flight file knows nothing of it.</summary>
/// <param name="name">As the tracker's plugin declared it, and as its manifest was checked.</param>
public sealed class ReportKeeperFile(string folder, string tracker, string name, Action<string> log) : IReportKeeper
{
    /// <summary>
    /// For the trackers there are, each with its own file; one is away when it failed at its start. Without a tracker
    /// that has such a file, as when its plugin was refused, the one file of the shape every such file has; null when there is none, or
    /// more than one.
    /// </summary>
    public static IReportKeeper? For(PluginRegistry plugins, string folder, Action<string> log)
    {
        List<ReportKeeperFile> files = [.. plugins.Filling<IFlightTracker>().Select(t => t.Plugin).Where(p => p.Manifest?.ReportFile is not null).Select(p =>
            new ReportKeeperFile(folder, p.Id, p.Manifest!.ReportFile!, log) { Away = p.Failed is not null })];
        if (files is [var only]) return only;
        if (files.Count > 1) return new ReportKeepers(files);
        try
        {
            if (!Directory.Exists(folder)
                || Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>().Where(ManifestCheck.IsReportFile).ToList() is not [var left]) return null;
            log("A report reminder is kept for a tracker that is not in use.");
            return new ReportKeeperFile(folder, "", left, log) { Away = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The report reminder can't be read: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>The tracker is not here in this run.</summary>
    private bool Away { get; init; }

    private const int MaxId = 64, MaxCallsign = 12;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    /// <summary>A file that can't be read or written is tried again and again, and said once.</summary>
    private string? _logged;
    private bool _read;
    private IReadOnlyList<ReportKept> _holds = [];

    private string Path_ => Path.Combine(folder, name);

    public bool Unread => !_read;

    public IReadOnlyList<ReportKept> Load()
    {
        if (_read) return [];
        try
        {
            if (File.Exists(Path_)) _holds = Valid(File.ReadAllText(Path_));
            _read = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log($"The report reminder can't be read: {e.GetType().Name}"); }
        return _holds;
    }

    private List<ReportKept> Valid(string text)
    {
        List<ReportKept> kept = [];
        try
        {
            var newest = JsonSerializer.Deserialize<JsonElement>(text);
            if (newest.ValueKind == JsonValueKind.Object)
                foreach (var one in newest.TryGetProperty(Older, out var older) && older.ValueKind == JsonValueKind.Array ? older.EnumerateArray().Prepend(newest) : [newest])
                    if (Read(one) is { } its && kept.TrueForAll(k => k.FlightId != its.FlightId)) kept.Add(its);
        }
        catch (JsonException) { }
        if (kept.Count == 0) log("The report reminder is not valid.");
        return kept;
    }

    /// <summary>Beside the newest one's own values: a version before 1.0.19 reads that one alone.</summary>
    private const string Older = "older";

    private ReportKept? Read(JsonElement one)
    {
        try
        {
            if (one.Deserialize<ReportKept>(Json) is not { FlightId.Length: > 0 and <= MaxId } kept) return null;
            var named = kept.Callsign is { Length: <= MaxCallsign } callsign && callsign.All(char.IsAsciiLetterOrDigit);
            return kept with { Callsign = named ? kept.Callsign! : "", Tracker = tracker, Away = Away };
        }
        catch (JsonException) { return null; }
    }

    public bool Save(IReadOnlyList<ReportKept> all)
    {
        if (!_read) return false;
        List<ReportKept> kept = [.. all.Where(k => k.Tracker == tracker)];
        if (kept.SequenceEqual(_holds)) return true;
        try
        {
            if (kept is [var newest, .. var older])
            {
                var text = JsonSerializer.SerializeToNode(newest, Json)!.AsObject();
                if (older.Count > 0) text[Older] = JsonSerializer.SerializeToNode(older, Json);
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path_ + ".tmp", text.ToJsonString(Json));
                File.Move(Path_ + ".tmp", Path_, true);
            }
            else if (File.Exists(Path_)) File.Delete(Path_);
            (_holds, _logged) = (kept, null);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log($"The report reminder can't be written: {e.GetType().Name}");
            return false;
        }
    }

    private void Log(string what)
    {
        if (_logged != what) log(what);
        _logged = what;
    }
}

/// <summary>Every tracker's reminders, each in its own file.</summary>
internal sealed class ReportKeepers(IReadOnlyList<ReportKeeperFile> files) : IReportKeeper
{
    public bool Unread => files.Any(f => f.Unread);
    public IReadOnlyList<ReportKept> Load() => [.. files.SelectMany(f => f.Load()).OrderByDescending(k => k.At)];
    // Not All: each one is written, also after one that can't be.
    public bool Save(IReadOnlyList<ReportKept> kept) => files.Count(f => f.Save(kept)) == files.Count;
}
