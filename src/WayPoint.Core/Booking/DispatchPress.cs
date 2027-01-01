using System.Text.Json;
using WayPoint.Core.Session;

namespace WayPoint.Core.Booking;

/// <param name="At">When Dispatch was pressed.</param>
public sealed record DispatchPress(StartRequest Asked, DateTimeOffset At);

/// <summary>The one Dispatch that waits for its look: no flight is saved yet, and a restart would lose the press. Without the file only that is lost.</summary>
public sealed class DispatchPressFile(string folder, Action<string> log)
{
    public const string FileName = "dispatch-press.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string Path_ => Path.Combine(folder, FileName);
    private bool _cleared;

    public void Keep(DispatchPress press)
    {
        _cleared = false;
        Try("written", () =>
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(press, Json));
            File.Move(Path_ + ".tmp", Path_, true);
            return true;
        });
    }

    public DispatchPress? Read() => Try("read", () => File.Exists(Path_) && JsonSerializer.Deserialize<DispatchPress>(File.ReadAllText(Path_), Json) is { Asked: not null } press ? press : null);

    public void Clear() => _cleared = _cleared || Try("removed", () => { if (File.Exists(Path_)) File.Delete(Path_); return true; });

    private T? Try<T>(string what, Func<T> work)
    {
        try { return work(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            log($"The Dispatch that waits could not be {what}: {e.GetType().Name}");
            return default;
        }
    }
}
