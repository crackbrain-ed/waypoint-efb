using System.Text.Json;
using WayPoint.Core.Updates;

namespace WayPoint.Core.Apps;

/// <summary>
/// The versions of the example mode, from a file beside the example flight: what is installed on the invented PC and what is out,
/// by the app's id. The list is made each time it is read, as of today, so it never grows old. Nothing is fetched.
/// </summary>
public sealed class ExampleVersions(string folder, TimeProvider time) : IAppVersionsSource
{
    private sealed record File_(Dictionary<string, string> Installed, Dictionary<string, string> Newest);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Longer ago than a newer version waits before it is told.</summary>
    private const int SeenDaysAgo = 10;

    private readonly Lazy<File_?> _file = new(() =>
    {
        var path = Path.Combine(folder, "app-versions", "example.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<File_>(File.ReadAllText(path), Json) : null;
    });

    public string? Installed(string id) => _file.Value?.Installed.GetValueOrDefault(id);

    public Task<ReadOnlyMemory<byte>?> ReadAsync(CancellationToken ct)
    {
        if (_file.Value is not { } file) return Task.FromResult<ReadOnlyMemory<byte>?>(null);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        return Task.FromResult<ReadOnlyMemory<byte>?>(JsonSerializer.SerializeToUtf8Bytes(new
        {
            made = Day(today),
            apps = file.Newest.ToDictionary(a => a.Key, a => new { version = a.Value, seen = new[] { new { version = a.Value, day = Day(today.AddDays(-SeenDaysAgo)) } } }),
        }));
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
