using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Updates;

/// <summary>A version and its build: the same version may be released again as a newer build.</summary>
public sealed record ProgramBuild(Version Number, int Build) : IComparable<ProgramBuild>
{
    public int CompareTo(ProgramBuild? other) => other is null ? 1 : (Number, Build).CompareTo((other.Number, other.Build));

    /// <summary>This program: its version, and the fourth part of its file version. A build that can't be read is 0.</summary>
    public static ProgramBuild Own(Version? number, string? fileVersion) => new(
        new(number?.Major ?? 0, number?.Minor ?? 0, Math.Max(number?.Build ?? 0, 0)),
        Version.TryParse(fileVersion, out var file) ? Math.Max(file.Revision, 0) : 0);

    /// <summary>By the number of a package (tools/release/pack.ps1): the patch times 100, plus the build. Null for any other.</summary>
    public static ProgramBuild? OfPackage(string package)
    {
        if (!LatestFile.Number().IsMatch(package)) return null;
        var number = Version.Parse(package);
        var (patch, build) = Math.DivRem(number.Build, 100);
        return build == 0 ? null : new(new(number.Major, number.Minor, patch), build);
    }
}

/// <summary>Where the published version is read; null when there was no answer or it was not understood.</summary>
public interface ILatestSource
{
    Task<ProgramBuild?> ReadAsync(CancellationToken ct);
}

/// <summary>
/// Reads latest.json of wayPoint's newest release on GitHub: {"version":"1.0.6","build":2}. GitHub sends the read on to
/// where it keeps the file, so redirects are followed here, one by one and only to GitHub.
/// </summary>
public sealed partial class LatestFile(HttpClient http, string version, Action<string> log) : ILatestSource
{
    public static readonly Uri Address = new("https://github.com/crackbrain-ed/waypoint-efb/releases/latest/download/latest.json");
    /// <summary>Its own client: no cookie GitHub sets is kept or sent back.</summary>
    public static HttpClient Client(Outside.OutsideCalls calls) => calls.Client(cookies: false);

    public const int MaxBytes = 1024;
    private const int Redirects = 4;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

    [GeneratedRegex(@"^[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")]
    internal static partial Regex Number();

    /// <summary>GitHub's own hosts, over https and nothing else.</summary>
    public static bool Allowed(Uri address) => address is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" }
        && (address.Host == "github.com" || address.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal));

    public async Task<ProgramBuild?> ReadAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try { return await Follow(limit.Token); }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            log($"Updates: the published version could not be read ({e.GetType().Name}).");
            return null;
        }
    }

    private async Task<ProgramBuild?> Follow(CancellationToken ct)
    {
        var at = Address;
        for (var i = 0; i <= Redirects; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, at);
            request.Headers.UserAgent.Add(new("wayPoint", version));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                if (response.Headers.Location is not { } to || !Allowed(at = new Uri(at, to)))
                {
                    log("Updates: the published version's address led elsewhere; not followed.");
                    return null;
                }
                continue;
            }
            if (response.StatusCode != HttpStatusCode.OK)
            {
                log($"Updates: the published version was not given ({(int)response.StatusCode}).");
                return null;
            }
            var bytes = new byte[MaxBytes + 1];
            await using var body = await response.Content.ReadAsStreamAsync(ct);
            var read = await body.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, ct);
            var found = read > MaxBytes ? null : Parse(bytes.AsMemory(0, read));
            if (found is null) log("Updates: the published version was not understood.");
            return found;
        }
        log("Updates: the published version's address led on too often.");
        return null;
    }

    /// <summary>An object with "version" and "build" and nothing else; without "build" it is build 1, or from a patch of 100 on
    /// the number of a package (tools/release/pack.ps1): the patch times 100, plus the build.</summary>
    public static ProgramBuild? Parse(ReadOnlyMemory<byte> json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            Version? number = null;
            int? build = null;
            foreach (var part in document.RootElement.EnumerateObject())
            {
                if (part.Name == "version" && number is null && part.Value.ValueKind == JsonValueKind.String
                    && part.Value.GetString() is { } text && Number().IsMatch(text)) number = Version.Parse(text);
                else if (part.Name == "build" && build is null && part.Value.ValueKind == JsonValueKind.Number
                    && part.Value.TryGetInt32(out var n) && n is >= 1 and <= 9999) build = n;
                else return null;
            }
            if (number is null) return null;
            if (build is not null || number.Build < 100) return new(number, build ?? 1);
            var (patch, of) = Math.DivRem(number.Build, 100);
            return of == 0 ? null : new(new(number.Major, number.Minor, patch), of);
        }
        // An escape that is no text makes GetString throw the second.
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }
}
