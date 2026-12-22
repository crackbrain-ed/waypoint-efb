using System.Text.Json;

namespace WayPoint.Core.Pegasus;

/// <summary>A finished flight whose Pegasus report was not seen as sent.</summary>
/// <param name="Callsign">Empty when unknown.</param>
/// <param name="Left">The pilot finished the flight without the report: only the reminder on Fly is left of it.</param>
public sealed record ReportKept(string FlightId, string Callsign, bool Left);

/// <summary>Neither method throws.</summary>
public interface IReportKeeper
{
    ReportKept? Load();
    /// <summary>Null: there is no report to remember. False when nothing was changed.</summary>
    bool Save(ReportKept? kept);
}

/// <summary>pegasus-report.json in the data folder, replaced whole. The flight file knows nothing of it.</summary>
public sealed class ReportKeeperFile(string folder, Action<string> log) : IReportKeeper
{
    public const string FileName = "pegasus-report.json";
    private const int MaxId = 64, MaxCallsign = 12;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    /// <summary>A file that can't be written is tried again and again, and said once.</summary>
    private bool _logged;

    private string Path_ => Path.Combine(folder, FileName);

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
