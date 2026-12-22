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
    ReportKept? Load();
    /// <summary>Null: there is no report to remember. False when nothing was changed.</summary>
    bool Save(ReportKept? kept);
}

/// <summary>A small file in the data folder, replaced whole. The flight file knows nothing of it.</summary>
/// <param name="name">As the tracker's plugin declared it, and as its manifest was checked.</param>
public sealed class ReportKeeperFile(string folder, string tracker, string name, Action<string> log) : IReportKeeper
{
    /// <summary>For the tracker there is; null without one, or when it declares no such file.</summary>
    public static ReportKeeperFile? For(PluginRegistry plugins, string folder, Action<string> log) =>
        plugins.Filler<IFlightTracker>()?.Plugin is { Id: var tracker, Manifest.ReportFile: { } name } ? new(folder, tracker, name, log) : null;

    public string Tracker => tracker;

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
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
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
