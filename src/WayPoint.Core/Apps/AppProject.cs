using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Outside;

namespace WayPoint.Core.Apps;

/// <summary>
/// The project on GitHub of an app the pilot added: an owner and a name, and nothing else of what was typed. wayPoint makes every
/// address of it itself, so the host is never the pilot's to give.
/// </summary>
public sealed partial record AppProject
{
    private AppProject(string owner, string name) => (Owner, Name) = (owner, name);

    public string Owner { get; }
    public string Name { get; }

    /// <summary>Said wherever one is refused. It never quotes it.</summary>
    public const string Refused = "That is not a project on GitHub. Type it as owner/project.";

    /// <summary>The one host a project is asked for at.</summary>
    public const string Host = "api.github.com";
    private const string Api = $"https://{Host}/repos/", Latest = "/releases/latest";

    [GeneratedRegex(@"\A(?<owner>[A-Za-z0-9][A-Za-z0-9-]{0,38})/(?<name>[A-Za-z0-9._-]{1,100})\z")]
    private static partial Regex Plain();

    // What stands behind the name is cut, but only where it is a path of the project.
    [GeneratedRegex(@"\Ahttps://github\.com/(?<project>[^/]+/[^/]+)(?<rest>(?:/[A-Za-z0-9._+-]*)*)\z")]
    private static partial Regex Address_();

    /// <summary>"owner/name", or an address of the project on github.com; null for anything else.</summary>
    public static AppProject? Parse(string? typed)
    {
        var text = (typed ?? "").Trim();
        if (Address_().Match(text) is { Success: true } address)
        {
            if (address.Groups["rest"].Value.Split('/').Any(IsDots)) return null;
            text = address.Groups["project"].Value;
        }
        return Plain().Match(text) is { Success: true } plain && !IsDots(plain.Groups["name"].Value) ? new(plain.Groups["owner"].Value, plain.Groups["name"].Value) : null;
    }

    private static bool IsDots(string part) => part is "." or "..";

    /// <summary>The project of an app, as the settings have it now: that file can be changed by hand. One wayPoint knows has none, whatever it says.</summary>
    public static AppProject? Of(PilotApp app, KnownApps known) => known.Find(app.Id) is null ? Parse(app.Project) : null;

    /// <summary>Where its latest release is asked for.</summary>
    public Uri Address => new($"{Api}{Owner}/{Name}{Latest}");

    /// <summary>The page of its latest release, for the pilot to open.</summary>
    public Uri Page => new($"https://github.com/{Owner}/{Name}{Latest}");

    /// <summary>Whether this is, sign for sign, the address of some project's latest release.</summary>
    public static bool IsAddress(Uri address)
    {
        var text = address.AbsoluteUri;
        return text.StartsWith(Api, StringComparison.Ordinal) && text.EndsWith(Latest, StringComparison.Ordinal) && text.Length > Api.Length + Latest.Length
            && Plain().Match(text[Api.Length..^Latest.Length]) is { Success: true } of && !IsDots(of.Groups["name"].Value);
    }

    /// <summary>One project, whatever its letter case.</summary>
    public string Key => Text.ToLowerInvariant();

    /// <summary>As it is kept and shown in its field.</summary>
    public string Text => $"{Owner}/{Name}";

    /// <summary>Not the project, so that no line of text ever carries it.</summary>
    public override string ToString() => nameof(AppProject);
}

public enum ProjectSaid
{
    /// <summary>Its latest release has a number.</summary>
    Version,
    /// <summary>It has no release, moved, or its release carries no number.</summary>
    NoVersion,
    /// <summary>There was no answer to go by.</summary>
    NotReached,
    /// <summary>Nothing was sent.</summary>
    NotAsked,
}

/// <param name="Version">Only with <see cref="ProjectSaid.Version"/>: the tag without its "v".</param>
/// <param name="Until">Only with <see cref="ProjectSaid.NotAsked"/>: from when it may be asked.</param>
public sealed record ProjectAnswer(ProjectSaid Said, string? Version = null, DateTimeOffset? Until = null);

/// <summary>Where the latest release of a project is asked for.</summary>
public interface IProjectReleases
{
    Task<ProjectAnswer> ReadAsync(AppProject project, CancellationToken ct);
}

/// <summary>
/// Asks GitHub's API for a project's latest release, with no account and no token. No redirect is followed, and of the answer only the
/// tag is used, and whether the release is a finished one. The log names no project.
/// </summary>
public sealed class ProjectReleases(HttpClient http, string version, Action<string> log) : IProjectReleases
{
    /// <summary>Its own client: no cookie is kept or sent back, and no redirect is followed.</summary>
    public static HttpClient Client(OutsideCalls calls) => calls.Client(redirects: false, cookies: false);

    /// <summary>A release lists its files and its notes; a longer answer is not read.</summary>
    public const int MaxBytes = 512 * 1024;

    /// <summary>With the gap between two projects, which is waited out.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);

    public async Task<ProjectAnswer> ReadAsync(AppProject project, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, project.Address);
            request.Headers.UserAgent.Add(new("wayPoint", version));
            request.Headers.Accept.Add(new("application/vnd.github+json"));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                // At most one byte more than an answer may have: that one is refused, and the rest is never fetched.
                var bytes = new byte[MaxBytes + 1];
                await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
                var read = await body.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, limit.Token);
                return Version(bytes.AsMemory(0, read)) is { } tag ? new(ProjectSaid.Version, tag) : new(ProjectSaid.NoVersion);
            }
            // None there, or it moved.
            if ((int)response.StatusCode is 404 or (>= 300 and < 400)) return new(ProjectSaid.NoVersion);
            // The gate has said it already when the answer holds it back.
            if (OutsideCalls.HeldBy(request) is null) log($"App versions: a project could not be read ({(int)response.StatusCode}).");
            return new(ProjectSaid.NotReached);
        }
        // The gate let nothing out, and has said so.
        catch (OutsideLimitException e) when (e.Hold is { } hold) { return new(ProjectSaid.NotAsked, Until: hold.At); }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            log($"App versions: a project could not be read ({e.GetType().Name}).");
            return new(ProjectSaid.NotReached);
        }
    }

    /// <summary>The version of a finished release; null when the answer is none, or its tag is more than a number.</summary>
    internal static string? Version(ReadOnlyMemory<byte> json)
    {
        if (json.Length > MaxBytes) return null;
        try
        {
            using var document = JsonDocument.Parse(json, new() { AllowDuplicateProperties = false, MaxDepth = 16 });
            return document.RootElement is { ValueKind: JsonValueKind.Object } release
                && release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.False
                && release.TryGetProperty("prerelease", out var early) && early.ValueKind == JsonValueKind.False
                && release.TryGetProperty("tag_name", out var tag) && tag.ValueKind == JsonValueKind.String ? AppProjects.VersionOf(tag.GetString()) : null;
        }
        // An escape that is no text throws the second.
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }
}
