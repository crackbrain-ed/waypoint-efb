using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Updates;

/// <summary>Where the list of the apps' newest versions is read; null when there was no answer. What it gives is not checked yet.</summary>
public interface IAppVersionsSource
{
    Task<ReadOnlyMemory<byte>?> ReadAsync(CancellationToken ct);
}

/// <summary>
/// Reads app-versions.json of wayPoint's own project on GitHub. Its host answers by itself, so no redirect is followed. Nothing
/// goes along that is about the pilot, the PC or its apps.
/// </summary>
public sealed partial class AppVersionsFile(HttpClient http, string version, Action<string> log) : IAppVersionsSource
{
    public static readonly Uri Address = new("https://raw.githubusercontent.com/crackbrain-ed/waypoint-efb/app-versions/app-versions.json");
    /// <summary>Its own client: no cookie is kept or sent back, and no redirect is followed.</summary>
    public static HttpClient Client(Outside.OutsideCalls calls) => calls.Client(redirects: false, cookies: false);

    /// <summary>The list as it is kept in the data folder.</summary>
    public const string FileName = "app-versions.json";
    public const int MaxBytes = 64 * 1024;
    private const int MostSeen = 10, LongestVersion = 24;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

    [GeneratedRegex(@"^[0-9]+(\.[0-9]+)*\z")]
    private static partial Regex Number();

    [GeneratedRegex(@"^[A-Za-z0-9-]{1,40}\z")]
    private static partial Regex Id();

    public async Task<ReadOnlyMemory<byte>?> ReadAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Address);
            request.Headers.UserAgent.Add(new("wayPoint", version));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                // The gate has said it already when the answer holds it back.
                if (Outside.OutsideCalls.HeldBy(request) is null) log($"App versions: the list could not be read ({(int)response.StatusCode}).");
                return null;
            }
            // At most one byte more than a list may have: Parse refuses that, and the rest is never fetched.
            var bytes = new byte[MaxBytes + 1];
            await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            return bytes.AsMemory(0, await body.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, limit.Token));
        }
        // The gate let nothing out, and has said so.
        catch (Outside.OutsideLimitException e) when (e.Hold is not null) { return null; }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            log($"App versions: the list could not be read ({e.GetType().Name}).");
            return null;
        }
    }

    /// <summary>
    /// The day it was made and the apps, each with its version and the versions seen lately, and nothing else. Anything that does not
    /// fit refuses the whole list. An app this wayPoint does not know is checked like the others, and nobody looks it up.
    /// </summary>
    public static AppVersionList? Parse(ReadOnlyMemory<byte> json)
    {
        if (json.Length > MaxBytes) return null;
        try
        {
            // A name that stands twice is refused here.
            using var document = JsonDocument.Parse(json, new() { AllowDuplicateProperties = false, MaxDepth = 8 });
            if (!Holds(document.RootElement, "made", "apps", out var day, out var apps) || Day(day) is not { } made || apps.ValueKind != JsonValueKind.Object) return null;
            var found = new Dictionary<string, ListedApp>(StringComparer.Ordinal);
            foreach (var app in apps.EnumerateObject())
            {
                if (!Id().IsMatch(app.Name) || App(app.Value, made) is not { } listed) return null;
                found.Add(app.Name, listed);
            }
            return found.Count > 0 ? new(made, found) : null;
        }
        // An escape that is no text throws the second.
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static ListedApp? App(JsonElement app, DateOnly made)
    {
        if (!Holds(app, "version", "seen", out var version, out var entries) || Version(version) is not { } newest
            || entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() is < 1 or > MostSeen) return null;
        var seen = new List<SeenVersion>();
        foreach (var entry in entries.EnumerateArray())
        {
            if (!Holds(entry, "version", "day", out var one, out var first) || Version(one) is not { } text || Day(first) is not { } day
                || day > made || seen.Count > 0 && day < seen[^1].Day) return null;
            seen.Add(new(text, day));
        }
        return seen[^1].Version == newest ? new(newest, seen) : null;
    }

    /// <summary>An object with these two and nothing else.</summary>
    private static bool Holds(JsonElement value, string one, string other, out JsonElement first, out JsonElement second)
    {
        (first, second) = (default, default);
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(one, out first) && value.TryGetProperty(other, out second)
            && value.GetPropertyCount() == 2;
    }

    private static string? Version(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: <= LongestVersion } text && Number().IsMatch(text) ? text : null;

    private static DateOnly? Day(JsonElement value) => value.ValueKind == JsonValueKind.String
        && DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}
