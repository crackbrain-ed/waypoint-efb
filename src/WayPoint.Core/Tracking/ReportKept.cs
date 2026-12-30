using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

/// <summary>A finished flight whose report was not seen as sent.</summary>
/// <param name="Callsign">Empty when unknown.</param>
/// <param name="Left">The pilot finished the flight without the report: only the reminder on Fly is left of it.</param>
/// <param name="Elsewhere">It did not end at its planned airport.</param>
public sealed record ReportKept(string FlightId, string Callsign, bool Left,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Elsewhere = false);

/// <summary>Neither method throws.</summary>
public interface IReportKeeper
{
    /// <summary>The tracker whose reports these are. No other answers for one.</summary>
    string Tracker { get; }
    /// <summary>
    /// What is kept is of a tracker that is not here in this run: it is told and stays as it is. Over once <see cref="Save"/> was
    /// given null, as it is by the pilot's own word that the report was sent, or when <see cref="Load"/> read a file that is not valid:
    /// that is nobody's reminder, and the next report takes its place. One that can't be opened may well be one.
    /// </summary>
    bool Away { get; }
    ReportKept? Load();
    /// <summary>Null: there is no report to remember. False when nothing was changed.</summary>
    /// <param name="tracker">Whose report it is: only its own file takes it.</param>
    bool Save(ReportKept? kept, string? tracker = null);
}

/// <summary>A small file in the data folder, replaced whole. The flight file knows nothing of it.</summary>
/// <param name="name">As the tracker's plugin declared it, and as its manifest was checked.</param>
public sealed class ReportKeeperFile(string folder, string tracker, string name, Action<string> log) : IReportKeeper
{
    /// <summary>
    /// For the trackers there are, each with its own file; one is away when it failed at its start and left something. Without a tracker
    /// that has such a file, as when its plugin was refused, the one file of the shape every such file has; null when there is none, or
    /// more than one.
    /// </summary>
    public static IReportKeeper? For(PluginRegistry plugins, string folder, Action<string> log)
    {
        List<ReportKeeperFile> files = [.. plugins.Filling<IFlightTracker>().Select(t => t.Plugin).Where(p => p.Manifest?.ReportFile is not null).Select(p =>
            new ReportKeeperFile(folder, p.Id, p.Manifest!.ReportFile!, log) { Away = p.Failed is not null && File.Exists(Path.Combine(folder, p.Manifest.ReportFile!)) })];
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

    public string Tracker => tracker;
    public bool Away { get; private set; }

    private const int MaxId = 64, MaxCallsign = 12;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    /// <summary>A file that can't be written is tried again and again, and said once.</summary>
    private bool _logged;

    private string Path_ => Path.Combine(folder, name);

    public ReportKept? Load()
    {
        try
        {
            if (!File.Exists(Path_)) return null;
            if (JsonSerializer.Deserialize<ReportKept>(File.ReadAllText(Path_), Json) is { FlightId.Length: > 0 and <= MaxId } kept)
                return kept.Callsign is { Length: <= MaxCallsign } callsign && callsign.All(char.IsAsciiLetterOrDigit) ? kept : kept with { Callsign = "" };
            log("The report reminder is not valid.");
            Away = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            if (e is JsonException) Away = false;
            log($"The report reminder can't be read: {e.GetType().Name}");
        }
        return null;
    }

    public bool Save(ReportKept? kept, string? of = null)
    {
        if (kept is not null && of is not null && of != tracker) return false;
        try
        {
            if (kept is null)
            {
                Away = false;
                if (File.Exists(Path_)) File.Delete(Path_);
            }
            else
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(kept, Json));
                File.Move(Path_ + ".tmp", Path_, true);
            }
            _logged = false;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_logged) log($"The report reminder can't be written: {e.GetType().Name}");
            _logged = true;
            return false;
        }
    }
}

/// <summary>One reminder at a time, in the file of its own tracker.</summary>
internal sealed class ReportKeepers(IReadOnlyList<ReportKeeperFile> files) : IReportKeeper
{
    /// <summary>The one that holds the reminder; the first while none does.</summary>
    private ReportKeeperFile _of = files[0];

    public string Tracker => _of.Tracker;
    public bool Away => _of.Away;

    public ReportKept? Load()
    {
        foreach (var file in files)
            if (file.Load() is { } kept)
            {
                _of = file;
                return kept;
            }
        // One that was left and can't be read now may still be a reminder.
        _of = files.FirstOrDefault(f => f.Away) ?? files[0];
        return null;
    }

    public bool Save(ReportKept? kept, string? tracker = null)
    {
        if (kept is null) return _of.Save(null);
        if (files.FirstOrDefault(f => f.Tracker == tracker) is not { } file || !file.Save(kept, tracker)) return false;
        // The next report takes the place of the last one.
        if (file != _of) _of.Save(null);
        _of = file;
        return true;
    }
}
