using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

/// <summary>A finished flight whose report was not seen as sent.</summary>
/// <param name="Callsign">Empty when unknown.</param>
/// <param name="Left">The pilot finished the flight without the report: only the reminder on Fly is left of it.</param>
public sealed record ReportKept(string FlightId, string Callsign, bool Left);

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
    bool Save(ReportKept? kept);
}

/// <summary>A small file in the data folder, replaced whole. The flight file knows nothing of it.</summary>
/// <param name="name">As the tracker's plugin declared it, and as its manifest was checked.</param>
public sealed class ReportKeeperFile(string folder, string tracker, string name, Action<string> log) : IReportKeeper
{
    /// <summary>
    /// For the tracker there is; away when it failed at its start and left something. Without a tracker that has such a file, as when
    /// its plugin was refused, the one file of the shape every such file has; null when there is none, or more than one.
    /// </summary>
    public static ReportKeeperFile? For(PluginRegistry plugins, string folder, Action<string> log)
    {
        if (plugins.Filler<IFlightTracker>()?.Plugin is { Id: var tracker, Manifest.ReportFile: { } name } its)
            return new(folder, tracker, name, log) { Away = its.Failed is not null && File.Exists(Path.Combine(folder, name)) };
        try
        {
            if (!Directory.Exists(folder)
                || Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>().Where(ManifestCheck.IsReportFile).ToList() is not [var left]) return null;
            log("A report reminder is kept for a tracker that is not in use.");
            return new(folder, "", left, log) { Away = true };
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

    public bool Save(ReportKept? kept)
    {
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
