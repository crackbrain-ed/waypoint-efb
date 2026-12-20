using System.Text.Json;
using WayPoint.Core.Aircraft;

namespace WayPoint.Core.Booking;

/// <summary>A jumpseat that was pressed and whose result is not known yet.</summary>
/// <param name="At">By the PC's clock: only a reading begun after it counts.</param>
public sealed record JumpseatPress(string Host, string Icao, DateTimeOffset At, string Step = "pressed");

/// <summary>The one press, written down before the click and dropped once its result is known.</summary>
public sealed class JumpseatPressFile(string folder, Action<string> log)
{
    public const string FileName = "jumpseat.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private string Path_ => Path.Combine(folder, FileName);

    public JumpseatPress? Load()
    {
        try
        {
            return File.Exists(Path_) && JsonSerializer.Deserialize<JumpseatPress>(File.ReadAllText(Path_), Json) is { Host: not null, Icao: { } icao } kept
                && KnownAirports.IsCode(icao) ? kept : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            log($"The last jumpseat could not be read: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>False: it is not written, so nothing may be pressed.</summary>
    public bool Save(JumpseatPress press)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(press, Json));
            File.Move(Path_ + ".tmp", Path_, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The jumpseat could not be written down: {e.GetType().Name}");
            return false;
        }
    }

    public void Clear()
    {
        try { File.Delete(Path_); }
        catch (DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"The last jumpseat was not dropped: {e.GetType().Name}"); }
    }
}
